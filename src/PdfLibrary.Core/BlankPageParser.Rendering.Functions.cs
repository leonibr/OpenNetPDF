namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingFunctionCache(SourcePatternDefinition Native,PdfRenderFunctionProgram Program,RenderingFunctionCache? Next);
    private RenderingFunctionCache? renderingFunctions;
    private int renderingFunctionCount;
    private sealed class RenderingFunctionFrame(SourcePatternDefinition node,int depth,RenderingFunctionFrame? parent)
    {
        internal readonly SourcePatternDefinition Node=node;
        internal readonly int Depth=depth;
        internal readonly RenderingFunctionFrame? Parent=parent;
        internal SourcePatternEdge? Pending=node.Children;
    }
    private async ValueTask<PdfRenderFunctionProgram> AcquireRenderingFunction(SourcePatternDefinition node,int depth,bool asynchronous)
    {
        if(FindRenderingFunction(node) is { } existing)return existing;
        RenderingFunctionFrame? frame=Push(node,depth,null);
        while(frame is not null)
        {
            budget.Work(1,frame.Node.Origin);
            if(frame.Pending is { } edge)
            {
                frame.Pending=edge.Next;
                if(FindRenderingFunction(edge.Node) is null)frame=Push(edge.Node,frame.Depth+1,frame);
                continue;
            }
            _=await CaptureRenderingFunction(frame.Node,asynchronous).ConfigureAwait(false);frame=frame.Parent;
        }
        return FindRenderingFunction(node)??throw budget.Malformed(node.Origin);
        RenderingFunctionFrame Push(SourcePatternDefinition selected,int level,RenderingFunctionFrame? parent)
        {
            if(level>budget.Limits.MaxPatternDepth)throw budget.Limit("MaxPatternDepth",selected.Origin);
            RenderingColorStorage(256);budget.Work(1,selected.Origin);return new(selected,level,parent);
        }
    }
    private PdfRenderFunctionProgram? FindRenderingFunction(SourcePatternDefinition node)
    {
        for(var old=renderingFunctions;old is not null;old=old.Next)
        {budget.Work(1,node.Origin);if(ReferenceEquals(old.Native,node))return old.Program;}
        return null;
    }
    private async ValueTask<PdfRenderFunctionProgram> CaptureRenderingFunction(SourcePatternDefinition node,bool asynchronous)
    {
        long origin=node.Origin;budget.Work(1,origin);
        if(renderingFunctionCount>=budget.Limits.MaxFunctions)throw budget.Limit("MaxFunctions",origin);
        RenderingColorStorage(2048);renderingFunctionCount++;
        var dictionary=node.Dictionary;
        var domain=await Numbers("Domain").ConfigureAwait(false);var range=await Numbers("Range").ConfigureAwait(false);
        double[] c0=[],c1=[],bounds=[],encode=[],decode=[];int[] size=[];byte[] samples=[];
        double exponent=0;int bits=0,order=1;PdfRenderFunctionProgram[] children=[];
        if(node.Type==2)
        {c0=await Numbers("C0").ConfigureAwait(false);c1=await Numbers("C1").ConfigureAwait(false);exponent=await Number("N",0).ConfigureAwait(false);}
        else if(node.Type==3)
        {
            bounds=await Numbers("Bounds").ConfigureAwait(false);encode=await Numbers("Encode").ConfigureAwait(false);
            int count=0;for(var edge=node.Children;edge is not null;edge=edge.Next){budget.Work(1,origin);count++;}
            RenderingColorStorage(128L+IntPtr.Size*(long)count);budget.Work(count,origin);children=new PdfRenderFunctionProgram[count];
            renderingColorBuffers=new(children,renderingColorBuffers);int at=0;
            for(var edge=node.Children;edge is not null;edge=edge.Next)
            {budget.Work(1,origin);children[at++]=FindRenderingFunction(edge.Node)??throw budget.Malformed(origin);}
        }
        else if(node.Type==4)
        {
            if(node.Calculator is null)throw budget.Malformed(origin);
        }
        else
        {
            encode=await Numbers("Encode").ConfigureAwait(false);decode=await Numbers("Decode").ConfigureAwait(false);
            var dimensions=await Numbers("Size").ConfigureAwait(false);RenderingColorStorage(128L+4L*dimensions.Length);
            budget.Work(dimensions.Length,origin);size=new int[dimensions.Length];renderingColorBuffers=new(size,renderingColorBuffers);
            for(int i=0;i<size.Length;i++){budget.Work(1,origin);size[i]=checked((int)dimensions[i]);}
            bits=checked((int)await Number("BitsPerSample",0).ConfigureAwait(false));order=checked((int)await Number("Order",1).ConfigureAwait(false));
            samples=asynchronous?await ReadPatternPayloadAsync(node.Stream!,origin).ConfigureAwait(false):ReadPatternPayload(node.Stream!,origin);
            renderingColorStorage=checked(renderingColorStorage+PatternPayloadStorage(samples.Length));
            renderingColorBuffers=new(samples,renderingColorBuffers);
            // Validate the actual reacquired snapshot, not only the payload
            // previously consumed while admitting the native resource graph.
            _=PatternFunctionData.ValidateSampled(domain,range,size,bits,order,encode,decode,samples,
                budget.Limits.MaxFunctionSamples,SourcePatternBudget(origin));
        }
        var source=node.Stream is { } stream?new PdfRenderSource(stream.Object,stream.Generation,origin):new PdfRenderSource(Offset:origin);
        var result=new PdfRenderFunctionProgram(node.Type,node.Shape.Inputs,node.Shape.Outputs,domain,range,c0,c1,exponent,bounds,encode,decode,size,bits,order,samples,children,source)
            {Calculator=node.Calculator};
        renderingFunctions=new(node,result,renderingFunctions);return result;

        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<double[]> Numbers(string key)
        {
            if(!TryGet(dictionary,key,out var raw)||await Resolve(raw).ConfigureAwait(false) is Null)return [];
            if(await Resolve(raw).ConfigureAwait(false) is not Array array)throw budget.Malformed(origin);
            var values=RenderingColorNumbers(array.Items.Count);
            for(int i=0;i<values.Length;i++){budget.Work(1,origin);if(await Resolve(array.Items[i]).ConfigureAwait(false) is not Number number||!double.IsFinite(number.Real))throw budget.Malformed(origin);values[i]=number.Real;}
            return values;
        }
        async ValueTask<double> Number(string key,double fallback)
        {if(!TryGet(dictionary,key,out var raw)||await Resolve(raw).ConfigureAwait(false) is Null)return fallback;
            if(await Resolve(raw).ConfigureAwait(false) is not Number number||!double.IsFinite(number.Real))throw budget.Malformed(origin);return number.Real;}
    }
}
