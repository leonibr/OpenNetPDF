namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingFormState(RenderingState State,PdfRenderPoint Current,PdfRenderPoint Start,TextMatrix Initial,
        SourceTransparency InitialTransparency,PdfRenderStrokeStyle InitialLine,RenderingFormState? Parent,
        bool Validation=false,RenderingDeferredMask? Mask=null);
    private RenderingFormState? renderingForms;
    private long renderingMaskIdentity;
    private Value? renderingRootGroup;
    private PdfRenderRectangle renderingRootBox;
    private bool renderingRootEntered;

    private PdfRenderCompositeState RenderingComposite(SourceTransparency value)=>new(value.Stroke,value.Fill,
        value.Blend,value.Shape,value.TextKnockout,value.RenderMask);

    private async ValueTask<SourceTransparency> PrepareRenderingMask(SourceTransparency state,long origin,bool asynchronous)
    {
        if(!RenderingObserving||!state.EstablishesMask||state.MaskGroup is null)return state;
        if(state.MaskDefinition is not Dictionary dictionary)throw budget.Malformed(origin);
        var subtype=await Resolve(Required(dictionary,"S")).ConfigureAwait(false);
        if(subtype is not Name kind)throw budget.Malformed(origin);
        double[] backdrop=[];PdfRenderFunctionProgram? function=null;
        if(TryGet(dictionary,"BC",out var bc))
        {
            if(await Resolve(bc).ConfigureAwait(false) is not Array array)throw budget.Malformed(origin);
            backdrop=RenderingColorNumbers(array.Items.Count);
            for(int i=0;i<backdrop.Length;i++)
            {budget.Work(1,origin);if(await Resolve(array.Items[i]).ConfigureAwait(false) is not Number n)throw budget.Malformed(origin);backdrop[i]=n.Real;}
        }
        if(TryGet(dictionary,"TR",out var transfer))
        {
            var value=await Resolve(transfer).ConfigureAwait(false);
            if(value is not Name)
            {
                var node=asynchronous?await ReadSourceFunctionAsync(transfer,origin).ConfigureAwait(false):ReadSourceFunction(transfer,origin);
                if(node.Shape.Inputs!=1||node.Shape.Outputs!=1)throw budget.Malformed(origin);
                function=await AcquireRenderingFunction(node,1,asynchronous).ConfigureAwait(false);
            }
        }
        if(renderingMaskIdentity==long.MaxValue)throw renderingBudget!.Limit("MaxResourceInvocations");
        RenderingColorStorage(256);
        var prepared=state with{RenderMask=new(++renderingMaskIdentity,Matches(kind.Bytes,"Luminosity"),backdrop,function,new(Offset:origin))};
        RenderingColorStorage(768);renderingDeferredMasks=new(prepared,renderingState,renderingTextInvocation,textResources,renderingDeferredMasks);
        return prepared;
        ValueTask<Value> Resolve(Value v)=>asynchronous?ResolveAsyncResourceValue(v):ValueTask.FromResult(ResolveTextValue(v));
    }

    private async ValueTask<PdfRenderGroup> AcquireRenderingGroup(Value? raw,PdfRenderRectangle box,
        TextMatrix matrix,Reference? identity,long origin,bool asynchronous)
    {
        bool isolated=false,knockout=false;PdfRenderColorSpace? space=null;
        if(raw is not null)
        {
            if(await Resolve(raw).ConfigureAwait(false) is not Dictionary group)throw budget.Malformed(origin);
            if(TryGet(group,"I",out var i))isolated=TransparencyBoolean(await Resolve(i).ConfigureAwait(false),origin);
            if(TryGet(group,"K",out var k))knockout=TransparencyBoolean(await Resolve(k).ConfigureAwait(false),origin);
            if(TryGet(group,"CS",out var cs))space=await AcquireRenderingColor(cs,null,false,origin,asynchronous).ConfigureAwait(false);
        }
        RenderingColorStorage(256);
        return new(raw is not null,isolated,knockout,space,box,
            new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F),RenderingSource(identity,origin));
        ValueTask<Value> Resolve(Value v)=>asynchronous?ResolveAsyncResourceValue(v):ValueTask.FromResult(ResolveTextValue(v));
    }

    private async ValueTask RenderingEnterForm(TextFormDefinition definition,Reference identity,
        SourceTransparency invocation,TextMatrix invocationCtm,bool mask,long origin,bool asynchronous)
    {
        if(!RenderingObserving)return;
        if(definition.Pattern||definition.Uncolored)throw renderingBudget!.Unsupported("I47-paint-resource",RenderingSource(identity,origin));
        var matrix=definition.Matrix.Then(invocationCtm);
        var descriptor=await AcquireRenderingGroup(definition.GroupDefinition,
            new(definition.Left,definition.Bottom,definition.Right,definition.Top),matrix,identity,origin,asynchronous).ConfigureAwait(false);
        bool visible=RenderingLayerVisible(origin);bool validation=mask&&!visible;
        if(visible&&!mask)await MaterializeRenderingPaint(invocation,RenderingSource(identity,origin),asynchronous,false,false).ConfigureAwait(false);
        var pending=mask?FindRenderingMask(invocation.RenderMask):null;
        RenderingColorStorage(384);renderingForms=new(renderingState,renderingCurrentPoint,renderingSubpathStart,renderingInitialMatrix,renderingInitialTransparency,renderingInitialLine,renderingForms,validation,pending);
        if(validation)renderingValidationDepth++;
        renderingInitialMatrix=matrix;renderingInitialTransparency=invocation;renderingInitialLine=renderingState.Line;
        renderingSink!.RenderingIntent(invocation.Intent);
        bool materializedMask=mask&&(visible||pending?.Active==true);
        if(!visible&&!materializedMask)descriptor=descriptor with{Transparency=false};
        renderingSink.BeginForm(descriptor,materializedMask?invocation.RenderMask:null,visible?RenderingComposite(invocation):PdfRenderCompositeState.Initial);
        renderingSink.Matrix(descriptor.FormToPage,descriptor.Source);
        renderingImagePending=false;
    }
    private void RenderingExitForm()
    {
        if(!RenderingObserving)return;
        var state=renderingForms??throw new InvalidOperationException("No live rendering Form exists.");
        renderingSink!.EndForm();renderingForms=state.Parent;renderingState=state.State;
        renderingCurrentPoint=state.Current;renderingSubpathStart=state.Start;
        renderingInitialMatrix=state.Initial;
        renderingInitialTransparency=state.InitialTransparency;
        renderingInitialLine=state.InitialLine;
        if(state.Validation)renderingValidationDepth--;
        else if(state.Mask is { } mask)mask.Ready=true;
    }
    private async ValueTask RenderingEnterRoot(bool asynchronous,long origin)
    {
        if(renderingRootGroup is null||renderingRootEntered)return;
        var group=await AcquireRenderingGroup(renderingRootGroup,renderingRootBox,TextMatrix.Identity,null,origin,asynchronous).ConfigureAwait(false);
        renderingSink!.BeginForm(group,null,PdfRenderCompositeState.Initial);renderingRootEntered=true;renderingRootGroup=null;
    }
    internal void FinishRenderingExecution()
    {
        if(renderingRootEntered){renderingSink!.EndForm();renderingRootEntered=false;}
        if(renderingPageFrameSaved){renderingSink!.Restore(new());renderingPageFrameSaved=false;}
        renderingRootGroup=null;
    }
}
