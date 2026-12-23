namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private TextFont? ReadRenderingSimpleTextFont(Dictionary selected,long origin)
    {
        var pending=ReadRenderingSimpleTextFontCore(selected,origin,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous render font metrics suspended.");
        return pending.GetAwaiter().GetResult();
    }
    private async ValueTask<TextFont?> ReadRenderingSimpleTextFontCore(Dictionary selected,long origin,bool asynchronous)
    {
        if(!RenderingObserving)return null;
        var limits=renderingBudget!;limits.Work(8);
        if(await Get("Subtype").ConfigureAwait(false) is not Name kind)throw budget.Malformed(origin);
        if(Matches(kind.Bytes,"Type0"))return null;
        if(!Matches(kind.Bytes,"TrueType")&&!Matches(kind.Bytes,"Type1"))throw limits.Unsupported("I47-font-program",new(Offset:origin));
        var firstValue=await Get("FirstChar").ConfigureAwait(false);var lastValue=await Get("LastChar").ConfigureAwait(false);
        var widthValue=await Get("Widths").ConfigureAwait(false);
        if(firstValue is null||lastValue is null||widthValue is null)throw limits.Unsupported("I47-font-width-profile",new(Offset:origin));
        if(firstValue is not Number{Integer:>=0 and <=255} first||lastValue is not Number{Integer:>=0 and <=255} last
            ||last.Integer<first.Integer||widthValue is not Array widths||widths.Items.Count!=last.Integer-first.Integer+1)throw budget.Malformed(origin);
        var descriptorValue=await Get("FontDescriptor").ConfigureAwait(false);
        if(descriptorValue is null)throw limits.Unsupported("I47-font-descriptor-profile",new(Offset:origin));
        if(descriptorValue is not Dictionary descriptor)throw budget.Malformed(origin);
        double ascent=await Metric("Ascent").ConfigureAwait(false),descent=await Metric("Descent").ConfigureAwait(false);
        budget.Storage(512L+8L*widths.Items.Count,origin);limits.Work(widths.Items.Count);
        var owned=new List<Value>(widths.Items.Count);
        foreach(var raw in widths.Items)
        {
            limits.Work(1);var value=await Resolve(raw).ConfigureAwait(false);
            if(value is not Number number||!double.IsFinite(number.Real))throw budget.Malformed(origin);
            owned.Add(value);
        }
        return new TextFont(1,(int)first.Integer!.Value,new Array(owned),0,null,ascent,descent,new SortedDictionary<int,byte[]>());
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<Value?> Get(string key)
        {if(!TryGet(selected,key,out var value))return null;var actual=await Resolve(value).ConfigureAwait(false);return actual is Null?null:actual;}
        async ValueTask<double> Metric(string key)
        {if(!TryGet(descriptor,key,out var value)||await Resolve(value).ConfigureAwait(false) is not Number number||!double.IsFinite(number.Real))throw budget.Malformed(origin);return number.Real;}
    }
}
