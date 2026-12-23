namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingShadingCache(SourcePatternDefinition Native,Dictionary? Resources,
        PdfRenderShadingProgram Program,RenderingShadingCache? Next);
    private sealed record RenderingPatternPaint(PdfRenderColorSelection Selection,SourceTransparency Inner);
    private RenderingShadingCache? renderingShadings;
    private int renderingShadingCount;
    private TextMatrix renderingInitialMatrix=TextMatrix.Identity;
    private SourceTransparency renderingInitialTransparency=SourceTransparency.Initial;

    private async ValueTask<PdfRenderShadingProgram> AcquireRenderingShading(SourcePatternDefinition node,Dictionary? resources,bool asynchronous)
    {
        long origin=node.Origin;budget.Work(1,origin);
        if(node.Kind!=2||node.Type is <1 or >7)throw renderingBudget!.Unsupported("I48-shading-type",new(Offset:origin));
        for(var old=renderingShadings;old is not null;old=old.Next)
        {budget.Work(1,origin);if(ReferenceEquals(old.Native,node)&&ReferenceEquals(old.Resources,resources))return old.Program;}
        if(renderingShadingCount>=budget.Limits.MaxShadings)throw budget.Limit("MaxShadings",origin);
        RenderingColorStorage(2048);renderingShadingCount++;
        var dictionary=node.Dictionary;
        var space=await AcquireRenderingColor(Required(dictionary,"ColorSpace"),resources,true,origin,asynchronous).ConfigureAwait(false);
        int count=0;
        for(var edge=node.Children;edge is not null;edge=edge.Next){budget.Work(1,origin);count++;}
        RenderingColorStorage(128L+IntPtr.Size*(long)count);budget.Work(count);
        var functions=new PdfRenderFunctionProgram[count];renderingColorBuffers=new(functions,renderingColorBuffers);
        int index=0;
        for(var edge=node.Children;edge is not null;edge=edge.Next)
        {budget.Work(1,origin);functions[index++]=await AcquireRenderingFunction(edge.Node,1,asynchronous).ConfigureAwait(false);}
        var domain=await Numbers("Domain").ConfigureAwait(false);
        if(domain.Length==0&&node.Type<=3)
        {domain=RenderingColorNumbers(node.Type==1?4:2);for(int i=1;i<domain.Length;i+=2)domain[i]=1;}
        var coordinates=await Numbers("Coords").ConfigureAwait(false);
        var matrix=await Matrix().ConfigureAwait(false);
        var background=await Numbers("Background").ConfigureAwait(false);
        var box=await Numbers("BBox").ConfigureAwait(false);
        bool start=false,end=false;
        if(TryGet(dictionary,"Extend",out var extendRaw))
        {
            if(await Resolve(extendRaw).ConfigureAwait(false) is not Array{Items.Count:2} values)throw budget.Malformed(origin);
            if(await Resolve(values.Items[0]).ConfigureAwait(false) is not Boolean a||await Resolve(values.Items[1]).ConfigureAwait(false) is not Boolean b)
                throw budget.Malformed(origin);
            start=a.IsTrue;end=b.IsTrue;
        }
        var source=node.Identity is Reference reference?RenderingSource(reference,origin):new PdfRenderSource(Offset:origin);
        PdfRenderMeshProgram? mesh=null;
        if(node.Type>=4)
        {
            var decode=await Numbers("Decode").ConfigureAwait(false);
            if(node.MeshPayload is null)
            {
                byte[]? payload=null;
                try
                {
                    payload=asynchronous?await ReadPatternPayloadAsync(node.Stream!,origin).ConfigureAwait(false):ReadPatternPayload(node.Stream!,origin);
                    PatternFunctionShape? function=null;
                    if(functions.Length>0){var shape=node.Children!.Node.Shape;function=new(1,node.Components,shape.DomainStart,shape.DomainEnd);}
                    var facts=PatternMeshData.Validate(node.Type,node.MeshCoordinateBits,node.MeshComponentBits,node.MeshFlagBits,node.MeshColumns,
                        decode,node.Components,function,payload,budget.Limits.MaxMeshRecords,SourcePatternBudget(origin));
                    node.MeshRecordCount=facts.Records;node.PayloadLength=payload.LongLength;
                    long retained=checked(patternDefinitionStorage+PatternPayloadStorage(payload.Length));node.MeshPayload=payload;patternDefinitionStorage=retained;payload=null;
                }
                finally{if(payload is not null){int size=payload.Length;RetireSecurityPayload(payload);budget.ReleaseStorage(PatternPayloadStorage(size));}}
            }
            RenderingColorStorage(128);
            mesh=new(node.Type,node.MeshCoordinateBits,node.MeshComponentBits,node.MeshFlagBits,node.MeshColumns,
                functions.Length==0?space.Components:1,node.MeshRecordCount,decode,node.MeshPayload,source);
        }
        var result=new PdfRenderShadingProgram(node.Type,space,functions,node.FunctionArray,domain,coordinates,
            new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F),start,end,background,
            box.Length==0?null:new PdfRenderRectangle(box[0],box[1],box[2],box[3]),source){Mesh=mesh};
        renderingShadings=new(node,resources,result,renderingShadings);return result;

        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<double[]> Numbers(string key)
        {
            if(!TryGet(dictionary,key,out var raw))return [];
            if(await Resolve(raw).ConfigureAwait(false) is not Array array)throw budget.Malformed(origin);
            var numbers=RenderingColorNumbers(array.Items.Count);
            for(int i=0;i<numbers.Length;i++)
            {budget.Work(1,origin);if(await Resolve(array.Items[i]).ConfigureAwait(false) is not Number n||!double.IsFinite(n.Real))throw budget.Malformed(origin);numbers[i]=n.Real;}
            return numbers;
        }
        async ValueTask<TextMatrix> Matrix()
        {
            var values=await Numbers("Matrix").ConfigureAwait(false);
            return values.Length==0?TextMatrix.Identity:new(values[0],values[1],values[2],values[3],values[4],values[5]);
        }
    }

    private PdfRenderColorSpace RenderingPatternSpace(long origin,PdfRenderColorSpace? basis=null)
    {
        RenderingColorStorage(384);
        return new(PdfRenderColorSpaceKind.Pattern,basis?.Components??0,basis?.Domains??ReadOnlyMemory<double>.Empty,ReadOnlyMemory<double>.Empty,
            ReadOnlyMemory<double>.Empty,ReadOnlyMemory<double>.Empty,ReadOnlyMemory<double>.Empty,ReadOnlyMemory<double>.Empty,
            basis,0,ReadOnlyMemory<byte>.Empty,new(Offset:origin));
    }

    private async ValueTask<RenderingPatternPaint> AcquireRenderingPattern(Value?[] operands,int count,Dictionary? resources,
        PdfRenderColorSpace space,PdfRenderSource source,bool asynchronous)
    {
        long origin=source.Offset??0;
        RenderingColorStorage(1536);
        if(count!=space.Components+1||operands[count-1] is not Name name)throw budget.Malformed(origin);
        var raw=asynchronous?await FindPatternNamedResourceAsync(name,resources,"Pattern",origin).ConfigureAwait(false)
            :FindPatternNamedResource(name,resources,"Pattern",origin);
        var node=asynchronous?await ReadSourcePatternAsync(raw,origin).ConfigureAwait(false):ReadSourcePattern(raw,origin);
        if(node.Type==1)return await AcquireRenderingTiling(node,space,operands,count-1,source,asynchronous).ConfigureAwait(false);
        if(node.Type!=2||space.Base is not null)throw budget.Malformed(origin);
        var shading=node.Children?.Node??throw budget.Malformed(origin);
        var program=await AcquireRenderingShading(shading,resources,asynchronous).ConfigureAwait(false);
        var matrix=TextMatrix.Identity;
        if(TryGet(node.Dictionary,"Matrix",out var matrixRaw))
        {
            if(await Resolve(matrixRaw).ConfigureAwait(false) is not Array{Items.Count:6} values)throw budget.Malformed(origin);
            var numbers=RenderingColorNumbers(6);
            for(int i=0;i<6;i++){budget.Work(1,origin);if(await Resolve(values.Items[i]).ConfigureAwait(false) is not Number number)throw budget.Malformed(origin);numbers[i]=number.Real;}
            matrix=new(numbers[0],numbers[1],numbers[2],numbers[3],numbers[4],numbers[5]);
        }
        matrix=matrix.Then(renderingInitialMatrix);
        // ISO11.6.7: the pattern's implicit nonisolated knockout group starts
        // alpha/blend/soft-mask at defaults. Its remaining parameters inherit
        // the defining content stream's initial graphics state, not scn/paint.
        SourceTransparency inner=renderingInitialTransparency.EnterGroup();
        if(TryGet(node.Dictionary,"ExtGState",out var stateRaw))
        {
            patternTransparencyExtraDepth++;
            try
            {
                inner=asynchronous?await ReadTransparencyStateAsync(stateRaw,inner,matrix,origin).ConfigureAwait(false)
                    :ReadTransparencyState(stateRaw,inner,matrix,origin);
            }
            finally{patternTransparencyExtraDepth--;}
        }
        inner=await PrepareRenderingMask(inner,origin,asynchronous).ConfigureAwait(false);
        RenderingColorStorage(512);
        var paint=new PdfRenderShadingPaint(program,new(matrix.A,matrix.B,matrix.C,matrix.D,matrix.E,matrix.F),true,
            RenderingComposite(inner),inner.Intent);
        return new(new(space,ReadOnlyMemory<double>.Empty,source){Shading=paint},inner);
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
    }

    private void BindRenderingPattern(RenderingPatternPaint pattern,bool stroke,PdfRenderSource source)
    {
        // The inner operation is sh even when the outer object is a stroke.
        if(pattern.Inner.FillOverprint)throw renderingBudget!.Unsupported("I47-overprint",source);
        if(stroke)renderingSink!.StrokeColor(pattern.Selection);else renderingSink!.FillColor(pattern.Selection);
    }

    private SourceTransparency? RenderingSelectedPatternMask(bool stroke)
    {
        if(!RenderingObserving)return null;
        var pattern=stroke?renderingState.StrokePattern:renderingState.FillPattern;
        return pattern?.Inner is {MaskGroup:not null,RenderMask:not null} inner?inner:null;
    }
}
