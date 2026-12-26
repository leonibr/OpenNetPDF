namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool renderingOptionalEnabled;
    private object? renderingOptionalIdentity;
    private PdfOptionalContentState? renderingOptionalInput;
    private int renderingValidationDepth;
    private TextGraphics renderingTextInvocation;
    private Reference? renderingLayerMaskRoot;
    private TextMatrix renderingLayerMaskMatrix;
    private sealed record RenderingDeferredPattern(Value?[] Operands,int Count,Dictionary? Resources,
        PdfRenderColorSpace Space,PdfRenderSource Source,TextMatrix Initial,SourceTransparency Transparency,PdfRenderStrokeStyle Line);
    private sealed class RenderingDeferredMask(SourceTransparency value,RenderingState graphics,TextGraphics text,
        Dictionary? resources,RenderingDeferredMask? next)
    {
        internal readonly SourceTransparency Value=value;
        internal readonly RenderingState Graphics=graphics;
        internal readonly TextGraphics Text=text;
        internal readonly Dictionary? Resources=resources;
        internal readonly RenderingDeferredMask? Next=next;
        internal bool Ready,Active;
    }
    private RenderingDeferredMask? renderingDeferredMasks;
    internal void SelectRenderingOptionalContent(object identity,PdfOptionalContentState? state)
    {renderingOptionalEnabled=true;renderingOptionalIdentity=identity;renderingOptionalInput=state;}
    private void ClearRenderingOptionalContent()
    {renderingOptionalEnabled=false;renderingOptionalIdentity=null;renderingOptionalInput=null;renderingValidationDepth=0;
        renderingDeferredMasks=null;renderingTextInvocation=default;renderingLayerMaskRoot=null;renderingLayerMaskMatrix=TextMatrix.Identity;}
    private static bool RenderingPaintOperator(string name)=>name is "f" or "F" or "f*" or "S" or "s" or "B" or "B*" or "b" or "b*" or "sh"
        or "Tj" or "TJ" or "'" or "\"" or "Do" or "BI";
    private RenderingDeferredPattern DeferRenderingPattern(Value?[] operands,int count,Dictionary? resources,
        PdfRenderColorSpace space,PdfRenderSource source)
    {
        RenderingColorStorage(512L+8L*count);budget.Work(count);
        var copy=new Value?[count];for(int i=0;i<count;i++)copy[i]=operands[i];
        renderingColorBuffers=new(copy,renderingColorBuffers);
        return new(copy,count,resources,space,source,renderingInitialMatrix,renderingInitialTransparency,renderingInitialLine);
    }
    private RenderingDeferredMask? FindRenderingMask(PdfRenderSoftMask? mask)
    {
        if(mask is null)return null;
        for(var item=renderingDeferredMasks;item is not null;item=item.Next)
        {budget.Work(1);if(item.Value.RenderMask?.Identity==mask.Identity)return item;}
        return null;
    }
    private async ValueTask MaterializeRenderingPaint(SourceTransparency transparency,PdfRenderSource source,bool asynchronous,bool fillPaint=true,bool strokePaint=true)
    {
        if(fillPaint)await Pattern(false).ConfigureAwait(false);if(strokePaint)await Pattern(true).ConfigureAwait(false);
        await Mask(transparency).ConfigureAwait(false);
        if(fillPaint&&renderingState.FillPattern is { } fill)await Mask(fill.Inner).ConfigureAwait(false);
        if(strokePaint&&renderingState.StrokePattern is { } stroke)await Mask(stroke.Inner).ConfigureAwait(false);
        async ValueTask Pattern(bool stroke)
        {
            var pending=stroke?renderingState.DeferredStroke:renderingState.DeferredFill;if(pending is null)return;
            var initial=renderingInitialMatrix;var gs=renderingInitialTransparency;var line=renderingInitialLine;
            try
            {
                renderingInitialMatrix=pending.Initial;renderingInitialTransparency=pending.Transparency;renderingInitialLine=pending.Line;
                var paint=await AcquireRenderingPattern(pending.Operands,pending.Count,pending.Resources,pending.Space,pending.Source,asynchronous).ConfigureAwait(false);
                RenderingColorStorage(128);
                renderingState=stroke?renderingState with{StrokePattern=paint,StrokeSelection=paint.Selection,DeferredStroke=null}
                    :renderingState with{FillPattern=paint,FillSelection=paint.Selection,DeferredFill=null};
            }
            finally{renderingInitialMatrix=initial;renderingInitialTransparency=gs;renderingInitialLine=line;}
        }
        async ValueTask Mask(SourceTransparency value)
        {
            var pending=FindRenderingMask(value.RenderMask);if(pending is null||pending.Ready)return;
            if(pending.Active)throw budget.Malformed(source.Offset);
            pending.Active=true;
            try{await MaterializeRenderingMask(pending,source.Offset??0,asynchronous).ConfigureAwait(false);pending.Ready=true;}
            finally{pending.Active=false;}
        }
    }
    private bool RenderingLayerVisible(long origin)
    {
        if(!renderingOptionalEnabled)return true;
        _=ExtractOptionalMembership(null,origin);
        if(renderingValidationDepth!=0)return false;
        var state=textProgram;if(state is null)return true;
        bool visible=state.OptionalObjectVisible;
        for(int i=0;i<state.MarkerDepth;i++){budget.Work(1,origin);visible&=state.Markers[i].Visible;}
        return visible;
    }
    private async ValueTask<bool> RenderingObjectVisible(Dictionary dictionary,long origin,bool asynchronous)
    {
        bool visible=RenderingLayerVisible(origin);
        if(!renderingOptionalEnabled||!TryGet(dictionary,"OC",out var raw))return visible;
        var resolved=asynchronous?await ResolveOptionalValueAsync(raw,origin).ConfigureAwait(false):ResolveOptionalValue(raw,origin);
        if(resolved is Null)return visible;
        string? membership=asynchronous?await ReadSourceOptionalMembershipAsync(raw,origin).ConfigureAwait(false):ReadSourceOptionalMembership(raw,origin);
        return visible&ExtractOptionalMembership(membership,origin);
    }
}
