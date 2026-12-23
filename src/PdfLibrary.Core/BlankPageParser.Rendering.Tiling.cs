namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record TilingCapture(SourcePatternDefinition Node,TilingCapture? Parent);
    private TilingCapture? renderingTilingCapture;
    private Reference? renderingTilingCaptureRoot;
    private IPdfPageExecutionSink? renderingTilingCaptureTarget;

    private async ValueTask<RenderingPatternPaint> AcquireRenderingTiling(SourcePatternDefinition node,
        PdfRenderColorSpace space,Value?[] operands,int count,PdfRenderSource source,bool asynchronous)
    {
        long origin=node.Origin;
        if(node.Stream is null||(node.PaintType==2)!=(space.Base is not null))throw budget.Malformed(origin);
        int depth=0;
        for(var active=renderingTilingCapture;active is not null;active=active.Parent)
        {
            budget.Work(1,origin);if(SamePatternIdentity(active.Node.Identity,node.Identity))throw budget.Malformed(origin);
            if(++depth>=budget.Limits.MaxPatternDepth)throw budget.Limit("MaxPatternDepth",origin);
        }
        PdfRenderColorSelection? basis=null;
        if(space.Base is { } baseSpace)basis=RenderingSelection(baseSpace,operands,count,source);
        var header=asynchronous?await ReadPatternTilingHeaderAsync(node.Dictionary,origin).ConfigureAwait(false):ReadPatternTilingHeader(node.Dictionary,origin);
        var box=await Numbers("BBox",4).ConfigureAwait(false);
        var x=await Scalar("XStep").ConfigureAwait(false);var y=await Scalar("YStep").ConfigureAwait(false);
        int type=asynchronous?await PatternIntegerAsync(node.Dictionary,"TilingType",origin).ConfigureAwait(false):PatternInteger(node.Dictionary,"TilingType",origin);
        var matrix=header.Matrix.Then(renderingInitialMatrix);
        var inner=renderingInitialTransparency.EnterGroup();
        budget.Storage(256,origin);
        RenderingTilingRecording? recording=null;
        try
        {
            recording=new(this,renderingTilingCaptureTarget??renderingSink!,origin);
            RenderingColorStorage(128);renderingTilingOwners=new(recording,renderingTilingOwners);
            await CaptureRenderingTiling(node,header.Resources,basis,inner,recording,asynchronous).ConfigureAwait(false);
            RenderingColorStorage(512);
            var program=new PdfRenderTilingProgram(new(box[0],box[1],box[2],box[3]),
                new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F),x,y,type,RenderingComposite(inner),inner.Intent,source,
                recording.Replay,recording.Preflight);
            return new(new(space,basis?.Components??ReadOnlyMemory<double>.Empty,source){Tiling=program},inner);
        }
        catch {if(recording is null)budget.ReleaseStorage(256);else recording.Dispose();throw;}

        async ValueTask<double[]> Numbers(string key,int length)
        {
            var raw=Required(node.Dictionary,key);
            var value=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
            if(value is not Array array||array.Items.Count!=length)throw budget.Malformed(origin);
            var numbers=RenderingColorNumbers(length);
            for(int i=0;i<length;i++)numbers[i]=asynchronous?await PatternNumberAsync(array.Items[i],origin).ConfigureAwait(false):PatternNumber(array.Items[i],origin);
            return numbers;
        }
        ValueTask<double> Scalar(string key)=>asynchronous?PatternNumberAsync(Required(node.Dictionary,key),origin):ValueTask.FromResult(PatternNumber(Required(node.Dictionary,key),origin));
    }

    private async ValueTask CaptureRenderingTiling(SourcePatternDefinition node,Dictionary resources,
        PdfRenderColorSelection? supplied,SourceTransparency inner,RenderingTilingRecording recording,bool asynchronous)
    {
        long origin=node.Origin;budget.Storage(2048,origin);
        var oldProgram=textProgram;var oldResources=textResources;var oldRoot=rootTextResources;
        var oldResource=currentTransparencyResource;var oldExtract=extractCurrentPage;var oldMask=maskTextDepth;
        var oldCursor=objectCursor;var oldDecoder=liveTextDecoder;long oldEnd=asynchronous?0:lexer.End,oldPosition=asynchronous?0:lexer.Position;
        var oldSink=renderingSink;var oldState=renderingState;var oldPoint=renderingCurrentPoint;var oldStart=renderingSubpathStart;
        var oldInitial=renderingInitialMatrix;var oldTransparency=renderingInitialTransparency;var oldForms=renderingForms;
        var oldInitialLine=renderingInitialLine;
        var oldTextInvocation=renderingTextInvocation;
        bool oldImagePending=renderingImagePending;var oldImageMatrix=renderingImageMatrix;
        var oldImageTransparency=renderingImageTransparency;var oldImageSource=renderingImageSource;var oldImageResources=sourceImageColorResources;
        bool oldColors=renderingInitialColors;int oldGraphics=renderingGraphics.Count;
        var oldCapture=renderingTilingCapture;var oldCaptureRoot=renderingTilingCaptureRoot;var oldTarget=renderingTilingCaptureTarget;
        int oldNonordinary=structureNonordinaryResourceDepth;
        ContentLease? lease=null;Exception? primary=null;
        try
        {
            DebitLiveTextDecoders();currentTransparencyResource=null;objectCursor=null;
            sourceImageColorResources=null;
            renderingTilingCapture=new(node,oldCapture);renderingTilingCaptureRoot=node.Stream;renderingTilingCaptureTarget=oldTarget??oldSink;
            renderingSink=recording;renderingForms=null;renderingInitialMatrix=TextMatrix.Identity;renderingInitialTransparency=inner;
            renderingInitialColors=false;renderingCurrentPoint=renderingSubpathStart=default;
            textResources=rootTextResources=resources;extractCurrentPage=false;maskTextDepth=0;structureNonordinaryResourceDepth++;
            int capacity=Math.Max(17,budget.Limits.MaxCompatibilityOperands);
            budget.Storage(8192L+96L*capacity,origin);
            textProgram=new(capacity){Compatibility=new CompatibilityTracking(budget),CTM=TextMatrix.Identity,
                Transparency=inner,UncoloredPattern=node.PaintType==2};
            var initial=supplied;
            if(initial is null)
            {
                var gray=await RenderingNamedColor(new Name("DeviceGray"u8.ToArray()),resources,origin,asynchronous).ConfigureAwait(false);
                initial=RenderingSelection(gray,null,0,new(Offset:origin));
            }
            renderingState=new(renderingInitialLine,initial.Value.Space,initial.Value.Space,FillSelection:initial,StrokeSelection:initial);
            recording.Matrix(PdfRenderMatrix.Identity,new(Offset:origin));recording.LineStyle(renderingState.Line,new(Offset:origin));
            recording.RenderingIntent(inner.Intent);recording.Transparency(RenderingComposite(inner));
            if(asynchronous)
                await ReadAsyncTextProgram(node.Stream!,resources,resources,formRoot:true).ConfigureAwait(false);
            else
            {
                lease=new ContentLease(this,node.Stream!,form:true);lease.ContinueForm();
                var cursor=new TextFormCursor(this,lease);
                objectCursor=new ForwardObjectCursor(budget,lexer,lease.Start,0,cursor,untilDecodedEnd:true);
                liveTextDecoder=new(cursor,lease.Start,oldDecoder);
                ReadRawTextContent(node.Stream!,formRoot:true);FinishTextProgram();lease.Close(null,seal:true);lease=null;
            }
            if(renderingGraphics.Count!=oldGraphics)throw budget.Malformed(origin);
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try {lease?.Close(primary,seal:false);}
            finally
            {
                ClearSourceMarkerState(textProgram);textProgram=oldProgram;textResources=oldResources;rootTextResources=oldRoot;
                currentTransparencyResource=oldResource;extractCurrentPage=oldExtract;maskTextDepth=oldMask;
                objectCursor=oldCursor;liveTextDecoder=oldDecoder;if(!asynchronous){lexer.End=oldEnd;lexer.Position=oldPosition;}
                renderingSink=oldSink;renderingState=oldState;renderingCurrentPoint=oldPoint;renderingSubpathStart=oldStart;
                renderingInitialMatrix=oldInitial;renderingInitialTransparency=oldTransparency;renderingForms=oldForms;renderingInitialColors=oldColors;
                renderingInitialLine=oldInitialLine;
                renderingTextInvocation=oldTextInvocation;
                renderingImagePending=oldImagePending;renderingImageMatrix=oldImageMatrix;
                renderingImageTransparency=oldImageTransparency;renderingImageSource=oldImageSource;sourceImageColorResources=oldImageResources;
                if(renderingGraphics.Count>oldGraphics)renderingGraphics.RemoveRange(oldGraphics,renderingGraphics.Count-oldGraphics);
                renderingTilingCapture=oldCapture;renderingTilingCaptureRoot=oldCaptureRoot;renderingTilingCaptureTarget=oldTarget;
                structureNonordinaryResourceDepth=oldNonordinary;budget.ReleaseStorage(2048);RefreshLiveTextAllowances();
            }
        }
    }
}
