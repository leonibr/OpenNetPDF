namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed record RenderingColorCache(SourceColorSpaceDefinition Native,Dictionary? Resources,bool Defaults,
        PdfRenderColorSpace View,RenderingColorCache? Next);
    private sealed record RenderingColorBuffer(object Buffer,RenderingColorBuffer? Next);
    private RenderingColorCache? renderingColors;
    private RenderingColorBuffer? renderingColorBuffers;
    private long renderingColorStorage;
    private int renderingColorCount;
    private long renderingNextColorIdentity;
    private bool renderingInitialColors;

    private void RenderingColorStorage(long amount)
    {budget.Storage(amount);renderingColorStorage=checked(renderingColorStorage+amount);}
    private double[] RenderingColorNumbers(int count)
    {
        RenderingColorStorage(128L+8L*count);budget.Work(count);
        var result=new double[count];renderingColorBuffers=new(result,renderingColorBuffers);return result;
    }
    private byte[] RenderingColorBytes(int count)
    {
        RenderingColorStorage(128L+count);budget.Work(2L*count);
        var result=new byte[count];renderingColorBuffers=new(result,renderingColorBuffers);return result;
    }
    private void ClearRenderingColors()
    {
        ClearRenderingTilings();
        while(renderingColorBuffers is { } item)
        {if(item.Buffer is System.Array array)System.Array.Clear(array);renderingColorBuffers=item.Next;}
        renderingColors=null;renderingColorCount=0;renderingIccPrograms=null;renderingIccCount=0;renderingFunctions=null;renderingFunctionCount=0;renderingNextColorIdentity=0;renderingShadings=null;renderingShadingCount=0;
        if(renderingColorStorage!=0){var held=renderingColorStorage;renderingColorStorage=0;budget.ReleaseStorage(held);}
    }
    private async ValueTask<PdfRenderColorSpace> RenderingNamedColor(Name name,Dictionary? resources,long origin,bool asynchronous)
    {
        Value raw=name;
        if(!Matches(name.Bytes,"DeviceGray")&&!Matches(name.Bytes,"DeviceRGB")&&!Matches(name.Bytes,"DeviceCMYK"))
        {
            if(Matches(name.Bytes,"Pattern"))return RenderingPatternSpace(origin);
            if(resources is null)throw MalformedColor(origin);
            raw=asynchronous?await FindPatternNamedResourceAsync(name,resources,"ColorSpace",origin).ConfigureAwait(false)
                :FindPatternNamedResource(name,resources,"ColorSpace",origin);
        }
        var resolved=asynchronous?await ResolveAsyncResourceValue(raw).ConfigureAwait(false):ResolveTextValue(raw);
        if(resolved is Name patternName&&Matches(patternName.Bytes,"Pattern"))return RenderingPatternSpace(origin);
        if(resolved is Array{Items.Count:>0} patternArray)
        {
            var head=asynchronous?await ResolveAsyncResourceValue(patternArray.Items[0]).ConfigureAwait(false):ResolveTextValue(patternArray.Items[0]);
            if(head is Name patternHead&&Matches(patternHead.Bytes,"Pattern"))
            {
                if(patternArray.Items.Count==1)return RenderingPatternSpace(origin);
                if(patternArray.Items.Count!=2)throw MalformedColor(origin);
                return RenderingPatternSpace(origin,await AcquireRenderingColor(patternArray.Items[1],resources,true,origin,asynchronous).ConfigureAwait(false));
            }
        }
        return await AcquireRenderingColor(raw,resources,true,origin,asynchronous).ConfigureAwait(false);
    }
    private async ValueTask<PdfRenderColorSpace> AcquireRenderingColor(Value raw,Dictionary? resources,bool defaults,long origin,bool asynchronous)
    {
        RenderingColorStorage(512);
        var native=asynchronous?await ReadSourceColorSpaceAsync(raw,origin).ConfigureAwait(false):ReadSourceColorSpace(raw,origin);
        if(resources is not null)
        {if(asynchronous)await ReadSourceDefaultColorSpacesAsync(resources,origin).ConfigureAwait(false);else ReadSourceDefaultColorSpaces(resources,origin);}
        return await Acquire(native,defaults,0).ConfigureAwait(false);

        async ValueTask<PdfRenderColorSpace> Acquire(SourceColorSpaceDefinition node,bool allowDefaults,int depth)
        {
            budget.Work(1,origin);
            var limits=ColorResourceLimits.From(budget.Limits,budget.ImportColorLimits);
            if(depth>=limits.MaxColorSpaceDepth)throw budget.Limit("MaxColorSpaceDepth",origin);
            if(allowDefaults&&resources is not null&&DefaultReplacement(FindDefaultScope(resources,origin),node) is { } replacement)
                return await Acquire(replacement,false,depth+1).ConfigureAwait(false);
            for(var old=renderingColors;old is not null;old=old.Next)
            {budget.Work(1,origin);if(ReferenceEquals(old.Native,node)&&ReferenceEquals(old.Resources,resources)&&old.Defaults==allowDefaults)return old.View;}
            if(renderingColorCount>=limits.MaxColorSpaces)throw budget.Limit("MaxColorSpaces",origin);
            if(node.RenderIdentity==0)
            {if(renderingNextColorIdentity==long.MaxValue)throw budget.Limit("MaxColorSpaces",origin);node.RenderIdentity=++renderingNextColorIdentity;}
            RenderingColorStorage(2048);renderingColorCount++;
            var kind=node.Kind switch
            {
                SourceColorSpaceKind.Gray=>PdfRenderColorSpaceKind.DeviceGray,SourceColorSpaceKind.Rgb=>PdfRenderColorSpaceKind.DeviceRgb,
                SourceColorSpaceKind.Cmyk=>PdfRenderColorSpaceKind.DeviceCmyk,SourceColorSpaceKind.CalGray=>PdfRenderColorSpaceKind.CalGray,
                SourceColorSpaceKind.CalRgb=>PdfRenderColorSpaceKind.CalRgb,SourceColorSpaceKind.Lab=>PdfRenderColorSpaceKind.Lab,
                SourceColorSpaceKind.Indexed=>PdfRenderColorSpaceKind.Indexed,SourceColorSpaceKind.IccBased=>PdfRenderColorSpaceKind.IccBased,
                SourceColorSpaceKind.Separation=>PdfRenderColorSpaceKind.Separation,_=>PdfRenderColorSpaceKind.DeviceN
            };
            var domains=RenderingColorNumbers(2*node.Components);
            for(int i=0;i<node.Components;i++)domains[2*i+1]=1;
            if(kind==PdfRenderColorSpaceKind.Lab)
            {domains[1]=100;domains[2]=node.RangeStartA;domains[3]=node.RangeEndA;domains[4]=node.RangeStartB;domains[5]=node.RangeEndB;}
            if(kind==PdfRenderColorSpaceKind.Indexed)domains[1]=node.HighestIndex;
            double[] white=[],black=[],gamma=[],matrix=[],range=[];byte[] lookup=[];PdfRenderColorSpace? basis=null;
            if(kind is PdfRenderColorSpaceKind.CalGray or PdfRenderColorSpaceKind.CalRgb or PdfRenderColorSpaceKind.Lab)
            {
                white=await Numbers("WhitePoint",3,null).ConfigureAwait(false);black=await Numbers("BlackPoint",3,0).ConfigureAwait(false);
                if(kind is PdfRenderColorSpaceKind.CalGray or PdfRenderColorSpaceKind.CalRgb)
                    gamma=await Numbers("Gamma",kind==PdfRenderColorSpaceKind.CalGray?1:3,1).ConfigureAwait(false);
                if(kind==PdfRenderColorSpaceKind.CalRgb)
                {matrix=await Numbers("Matrix",9,0).ConfigureAwait(false);}
                if(kind==PdfRenderColorSpaceKind.Lab)
                {range=RenderingColorNumbers(4);for(int i=0;i<4;i++)range[i]=domains[i+2];}
            }
            if(kind==PdfRenderColorSpaceKind.Indexed)
            {
                basis=await Acquire(node.Alternate!,allowDefaults,depth+1).ConfigureAwait(false);
                if(node.Resolved is not Array array||array.Items.Count!=4)throw MalformedColor(origin);
                var lookupRaw=array.Items[3];Value payload;Reference? stream=null;
                if(lookupRaw is Reference reference)
                {var header=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);payload=header.Value;if(header.Stream)stream=reference;else payload=await Resolve(lookupRaw).ConfigureAwait(false);}
                else payload=await Resolve(lookupRaw).ConfigureAwait(false);
                int required=checked((node.HighestIndex+1)*basis.Components);
                if(required>limits.MaxColorDataBytes)throw budget.Limit("MaxColorDataBytes",origin);
                lookup=RenderingColorBytes(required);
                if(stream is null)
                {if(payload is not Text text||text.Bytes.Length!=required)throw MalformedColor(origin);text.Bytes.CopyTo(lookup,0);}
                else
                {
                    byte[]? bytes=null;
                    try
                    {
                        bytes=asynchronous?await ReadImageCodecPayloadAsync(stream,origin,false,required,false,"MaxColorDataBytes",_=>renderingBudget?.Decoded(1)).ConfigureAwait(false)
                            :ReadImageCodecPayload(stream,origin,false,required,false,"MaxColorDataBytes",_=>renderingBudget?.Decoded(1));
                        if(bytes.Length!=required)throw MalformedColor(origin);bytes.CopyTo(lookup,0);
                    }
                    finally{if(bytes is not null){long held=ImageCodecArrayStorage(bytes.Length);System.Array.Clear(bytes);budget.ReleaseStorage(held);}}
                }
            }
            PdfRenderFunctionProgram? tint=null;uint noneColorants=0;bool allColorant=false;
            if(kind is PdfRenderColorSpaceKind.Separation or PdfRenderColorSpaceKind.DeviceN)
            {
                basis=await Acquire(node.Alternate!,allowDefaults,depth+1).ConfigureAwait(false);
                tint=await AcquireRenderingFunction(node.Tint!,1,asynchronous).ConfigureAwait(false);
                for(int i=0;i<node.Colorants.Length;i++)
                {budget.Work(1,origin);if(Matches(node.Colorants[i],"None"))noneColorants|=1u<<i;else if(Matches(node.Colorants[i],"All"))allColorant=true;}
                if(noneColorants!=0&&node.Attributes is { } attributes&&TryGet(attributes,"Subtype",out var subtype)
                    &&await Resolve(subtype).ConfigureAwait(false) is Name subtypeName&&Matches(subtypeName.Bytes,"NChannel"))throw MalformedColor(origin);
            }
            var icc=kind==PdfRenderColorSpaceKind.IccBased?await AcquireRenderingIcc(node,origin,asynchronous).ConfigureAwait(false):null;
            var view=new PdfRenderColorSpace(kind,node.Components,domains,white,black,gamma,matrix,range,basis,node.HighestIndex,lookup,new(Offset:origin))
            {Identity=node.RenderIdentity,IccFacts=kind==PdfRenderColorSpaceKind.IccBased?node.ProfileFacts:null,
                IccProgram=icc,
                Tint=tint,NoneColorants=noneColorants,AllColorant=allColorant,
                Profile=node.ProfileReference is { } profile?new PdfRenderSource(profile.Object,profile.Generation,origin):null};
            renderingColors=new(node,resources,allowDefaults,view,renderingColors);return view;

            async ValueTask<double[]> Numbers(string key,int count,double? fallback)
            {
                var result=RenderingColorNumbers(count);
                if(!TryGet(node.Dictionary!,key,out var value))return Default();
                var resolved=await Resolve(value).ConfigureAwait(false);
                if(resolved is Null)return Default();
                if(count==1&&resolved is Number scalar){result[0]=scalar.Real;return result;}
                if(resolved is not Array values||values.Items.Count!=count)throw MalformedColor(origin);
                for(int i=0;i<count;i++){budget.Work(1,origin);if(await Resolve(values.Items[i]).ConfigureAwait(false) is not Number number||!double.IsFinite(number.Real))throw MalformedColor(origin);result[i]=number.Real;}
                return result;
                double[] Default()
                {
                    if(fallback is null)throw MalformedColor(origin);System.Array.Fill(result,fallback.Value);
                    if(key=="Matrix")result[0]=result[4]=result[8]=1;return result;
                }
            }
        }
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
    }
    private PdfRenderColorSelection RenderingSelection(PdfRenderColorSpace space,Value?[]? operands,int count,PdfRenderSource source)
    {
        if(operands is not null&&count!=space.Components)throw MalformedColor(source.Offset??0);
        var values=RenderingColorNumbers(space.Components);
        for(int i=0;i<values.Length;i++)
        {
            budget.Work(1,source.Offset??0);
            if(operands is not null){if(operands[i] is not Number number)throw MalformedColor(source.Offset??0);values[i]=number.Real;}
            else if((space.Kind==PdfRenderColorSpaceKind.DeviceCmyk||space.Kind==PdfRenderColorSpaceKind.IccBased&&space.Components==4)&&i==3)values[i]=1;
            else if(space.Kind is PdfRenderColorSpaceKind.Separation or PdfRenderColorSpaceKind.DeviceN)values[i]=1;
            else values[i]=Math.Clamp(0,space.Domains.Span[2*i],space.Domains.Span[2*i+1]);
        }
        return new(space,values,source);
    }
}
