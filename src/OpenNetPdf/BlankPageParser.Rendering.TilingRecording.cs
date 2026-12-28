namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingTilingOwner(RenderingTilingRecording Recording,RenderingTilingOwner? Next);
    private RenderingTilingOwner? renderingTilingOwners;
    private int renderingTilingReplayDepth;
    private void DebitRenderingCommand(long origin)
    {
        if(renderingCommandCount>=budget.Limits.MaxContentOperatorsPerPage)throw budget.Limit("MaxContentOperatorsPerPage",origin);
        renderingCommandCount++;renderingBudget!.Command();
    }
    private void ClearRenderingTilings()
    {
        while(renderingTilingOwners is { } owner)
        {renderingTilingOwners=owner.Next;owner.Recording.Dispose();}
    }

    private readonly record struct TilingReplay(BlankPageParser Owner,IPdfPageExecutionSink Sink,PdfRenderMatrix Matrix)
    {
        internal PdfRenderColorSelection Color(PdfRenderColorSelection value)
        {
            if(value.Shading is { } shading)
            {Owner.RenderingColorStorage(512);return value with{Shading=shading with{ToPage=shading.ToPage.Then(Matrix)}};}
            if(value.Tiling is { } tiling)
            {Owner.RenderingColorStorage(512);return value with{Tiling=tiling with{ToPage=tiling.ToPage.Then(Matrix)}};}
            return value;
        }
    }
    private sealed class RenderingTilingRecording : IPdfPageExecutionSink,IDisposable
    {
        private sealed class Command(Action<TilingReplay> action)
        {internal Action<TilingReplay>? Action=action;internal Command? Next;}
        private sealed record Buffer(System.Array Value,Buffer? Next);
        private readonly BlankPageParser owner;
        private readonly IPdfPageExecutionSink target;
        private readonly long origin;
        private Command? first,last;
        private Buffer? buffers;
        private long storage=256;
        private bool disposed;
        internal RenderingTilingRecording(BlankPageParser owner,IPdfPageExecutionSink target,long origin)
        {this.owner=owner;this.target=target;this.origin=origin;}
        private void Hold(long bytes)
        {owner.budget.Storage(bytes,origin);storage=checked(storage+bytes);}
        private void BeforeCommand()
        {Hold(512);owner.budget.Work(8,origin);}
        private void Add(Action<TilingReplay> action)
        {var command=new Command(action);if(last is null)first=command;else last.Next=command;last=command;}
        internal void Replay(PdfRenderMatrix matrix)
        {
            ObjectDisposedException.ThrowIf(disposed,this);
            if(owner.renderingTilingReplayDepth>=owner.budget.Limits.MaxPatternDepth)throw owner.budget.Limit("MaxPatternDepth",origin);
            owner.PatternInvocation(origin);owner.renderingTilingReplayDepth++;
            try
            {
                owner.renderingBudget!.ResourceInvocation(owner.renderingTilingReplayDepth);
                var context=new TilingReplay(owner,target,matrix);
                for(var command=first;command is not null;command=command.Next)
                {owner.budget.Work(1,origin);owner.DebitRenderingCommand(origin);command.Action!(context);}
            }
            finally {owner.renderingTilingReplayDepth--;}
        }
        internal void Preflight(long count)
        {
            owner.budget.Check(origin);
            if(count<0||count>owner.budget.Limits.MaxPatternInvocations-owner.sourcePatternInvocations)
                throw owner.budget.Limit("MaxPatternInvocations",origin);
            // Prepay finite range/replay setup before entering either lattice.
            owner.budget.Work(count,origin);
        }
        public void Save(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.Save(source));}
        public void Restore(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.Restore(source));}
        public void Matrix(PdfRenderMatrix matrix,PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.Matrix(matrix.Then(c.Matrix),source));}
        public void LineStyle(PdfRenderStrokeStyle style,PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.LineStyle(style,source));}
        public void FillColor(PdfRenderColorSelection color){BeforeCommand();Add(c=>c.Sink.FillColor(c.Color(color)));}
        public void StrokeColor(PdfRenderColorSelection color){BeforeCommand();Add(c=>c.Sink.StrokeColor(c.Color(color)));}
        public void RenderingIntent(PdfRenderingIntent intent){BeforeCommand();Add(c=>c.Sink.RenderingIntent(intent));}
        public void Transparency(PdfRenderCompositeState state){BeforeCommand();Add(c=>c.Sink.Transparency(state));}
        public void Shading(PdfRenderShadingPaint paint,PdfRenderSource source)
        {BeforeCommand();Add(c=>{c.Owner.RenderingColorStorage(256);c.Sink.Shading(paint with{ToPage=paint.ToPage.Then(c.Matrix)},source);});}
        public void BeginForm(PdfRenderGroup group,PdfRenderSoftMask? mask,PdfRenderCompositeState invocation)
        {
            BeforeCommand();Add(c=>
            {
                if(c.Owner.textFormInvocations>=c.Owner.extractionLimits.MaxFormInvocations)throw c.Owner.budget.Limit("MaxFormInvocations",origin);
                c.Owner.textFormInvocations++;
                if(group.Transparency)
                {
                    if(c.Owner.transparencyInvocations>=c.Owner.budget.Limits.MaxTransparencyInvocations)throw c.Owner.budget.Limit("MaxTransparencyInvocations",origin);
                    c.Owner.transparencyInvocations++;
                }
                c.Owner.RenderingColorStorage(256);c.Sink.BeginForm(group with{FormToPage=group.FormToPage.Then(c.Matrix)},mask,invocation);
            });
        }
        public void EndForm(){BeforeCommand();Add(c=>c.Sink.EndForm());}
        public void Path(PdfRenderPathSegment segment,PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.Path(segment,source));}
        public void Clip(bool evenOdd,PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.Clip(evenOdd,source));}
        public void Paint(bool fill,bool stroke,bool evenOdd,bool close,PdfRenderSource source)
        {BeforeCommand();Add(c=>c.Sink.Paint(fill,stroke,evenOdd,close,source));}
        public void BeginText(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.BeginText(source));}
        public void EndText(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.EndText(source));}
        public void Glyph(PdfRenderTrueTypeProgram program,PdfRenderGlyph glyph,PdfRenderSource source)
        {BeforeCommand();Add(c=>{c.Owner.renderingBudget!.Glyphs(1);c.Sink.Glyph(program,glyph with{GlyphToPage=glyph.GlyphToPage.Then(c.Matrix)},source);});}
        public void FontMetricFallback(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.FontMetricFallback(source));}
        public void FontSubstitution(PdfRenderSource source){BeforeCommand();Add(c=>c.Sink.FontSubstitution(source));}
        public void Image(PdfRenderImagePlane image,PdfRenderMatrix matrix,PdfRenderSource source)
        {
            if(owner.renderingTilingCapture?.Node.PaintType==2&&!image.IsStencil)throw owner.budget.Malformed(origin);
            BeforeCommand();var copy=Copy(image,0);Add(c=>{c.Owner.renderingBudget!.ResourceInvocation(c.Owner.renderingTilingReplayDepth);c.Sink.Image(copy,matrix.Then(c.Matrix),source);});
        }
        private T[] Copy<T>(ReadOnlyMemory<T> input,int elementBytes) where T:struct
        {
            if(input.IsEmpty)return [];
            Hold(96L+(long)input.Length*elementBytes);owner.budget.Work(3L*input.Length,origin);
            var output=new T[input.Length];buffers=new(output,buffers);
            for(int at=0;at<input.Length;at+=256)
            {int count=Math.Min(256,input.Length-at);owner.budget.Work(count,origin);input.Span.Slice(at,count).CopyTo(output.AsSpan(at,count));}
            return output;
        }
        private PdfRenderImagePlane Copy(PdfRenderImagePlane input,int depth)
        {
            if(depth>1)throw owner.budget.Malformed(origin);
            Hold(256);var samples=Copy(input.Samples,1);var decode=Copy(input.Decode,8);
            var key=Copy(input.ColorKey,4);var matte=Copy(input.Matte,8);
            var mask=input.Mask is null?null:Copy(input.Mask,depth+1);
            return input with{Samples=samples,Decode=decode,ColorKey=key,Matte=matte,Mask=mask};
        }
        public void BeginPage(PdfPageInfo page)=>throw new InvalidOperationException("A tiling cell cannot start a page.");
        public void CompletePage()=>throw new InvalidOperationException("A tiling cell cannot finish a page.");
        public void Dispose()
        {
            if(disposed)return;disposed=true;
            while(first is { } command){first=command.Next;command.Next=null;command.Action=null;}last=null;
            while(buffers is { } buffer){buffers=buffer.Next;System.Array.Clear(buffer.Value);}
            long held=storage;storage=0;owner.budget.ReleaseStorage(held);
        }
    }
}
