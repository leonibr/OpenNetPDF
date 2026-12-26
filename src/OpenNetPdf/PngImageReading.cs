namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool HasEmptyUnfilteredImageParameters(Dictionary dictionary, Value parameters)
        => parameters is Dictionary { Items.Count: 0 }
            && (!TryGet(dictionary, "Filter", out var filter) || filter is Null or Array { Items.Count: 0 });

    private bool IsEmptyUnfilteredImageParameterEntry(Dictionary dictionary, KeyValuePair<byte[], Value> entry)
        => HasEmptyUnfilteredImageParameters(dictionary, entry.Value) && Matches(entry.Key, "DecodeParms")
            && TryGet(dictionary, "Subtype", out var subtype) && subtype is Name name && Matches(name.Bytes, "Image");

    private readonly record struct PngImageHeader(long Width, long Height, int Components, long Decoded, Reference? Mask, Reference Identity, int Precision = 8)
    {
        internal long CanonicalBytes => checked(Width * Height * Components * (Precision > 8 ? 2 : 1));
    }
    private PdfException UnsupportedImage(long origin)=>new("UnsupportedFeature",budget.OperationName,featureId:"PDF-014",sourceOffset:origin);
    private bool ImageMetadataKey(byte[] key)=>Matches(key,"StructParent") || Matches(key,"Type") || Matches(key,"Subtype") || Matches(key,"Width")
        || Matches(key,"Height") || Matches(key,"BitsPerComponent") || Matches(key,"ColorSpace") || Matches(key,"SMask") || Matches(key,"Decode") || Matches(key,"OC");

    private bool IsDctImage(Dictionary header)
    {
        if(!TryGet(header,"Filter",out var value)) return false;
        value=ResolveTextValue(value);
        if(value is Array {Items.Count:1} array) value=ResolveTextValue(array.Items[0]);
        return value is Name name && Matches(name.Bytes,"DCTDecode");
    }

    private PngImageHeader ReadPngImageHeader(Dictionary header, Reference identity, long origin, PngImageHeader? parent=null, bool resolvedHeader=false)
    {
        // Async callers validate the original header before resolving metadata.
        if(!resolvedHeader) { header=CanonicalOptionalObjectDictionary(header,identity); ReadOptionalObjectMembership(header,origin); }
        Value Resolve(Value value) => resolvedHeader ? value : ResolveTextValue(value);
        foreach(var pair in header.Items)
        {
            budget.Work(1,origin);
            if(ImageMetadataKey(pair.Key) || Matches(pair.Key,"Length") || Matches(pair.Key,"Filter") || Matches(pair.Key,"DecodeParms")) continue;
            throw UnsupportedImage(origin);
        }
        long Integer(string key)=>Resolve(Required(header,key)) is Number {Integer:{} n}?n:throw budget.Malformed(origin);
        var width=Integer("Width");var height=Integer("Height");var bits=Integer("BitsPerComponent");
        if(width<=0 || height<=0) throw budget.Malformed(origin);
        if(width>budget.Limits.MaxImageDimension || height>budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension",origin);
        if(width>budget.Limits.MaxImagePixels/height) throw budget.Limit("MaxImagePixels",origin);
        if(bits is not 1 and not 2 and not 4 and not 8 and not 16) throw budget.Malformed(origin);
        if(bits==16) { encounteredPredictor16=true; RequireEdition(5,origin); }
        var color=Resolve(Required(header,"ColorSpace"));
        if(color is not Name && color is not Array) throw budget.Malformed(origin);
        var components=color is Name name?Matches(name.Bytes,"DeviceGray")?1:Matches(name.Bytes,"DeviceRGB")?3:0:0;
        if(components==0) throw UnsupportedImage(origin);
        if(components==3 && bits<8) throw UnsupportedImage(origin);
        if(TryGet(header,"Decode",out var decode))
        {
            decode=Resolve(decode);
            if(decode is not Array values) throw budget.Malformed(origin);
            if(values.Items.Count!=components*2) throw budget.Malformed(origin);
            for(var i=0;i<values.Items.Count;i++)
            {budget.Work(1,origin);var value=Resolve(values.Items[i]);if(value is not Number n) throw budget.Malformed(origin);if(n.Real!=i%2) throw UnsupportedImage(origin);}
        }
        Reference? mask=null;
        if(TryGet(header,"SMask",out var maskValue))
        {
            if(maskValue is not Reference reference) throw maskValue is Name?UnsupportedImage(origin):budget.Malformed(origin);
            if(reference==identity) throw budget.Malformed(origin);mask=reference;
            RequireEdition(4,origin);
        }
        if(parent is {} p)
        {
            if(width!=p.Width || height!=p.Height) throw budget.Malformed(origin);
            if(mask==p.Identity) throw budget.Malformed(origin);
            if(components!=1 || mask is not null || bits<8) throw UnsupportedImage(origin);
        }
        var ceiling=budget.ImportImageLimits;
        var maxDimension=Math.Min(budget.Limits.MaxImageDimension,ceiling?.MaxImageDimension??int.MaxValue);
        var maxPixels=Math.Min(budget.Limits.MaxImagePixels,ceiling?.MaxImagePixels??long.MaxValue);
        var maxRow=Math.Min(budget.Limits.MaxImageRowBytes,ceiling?.MaxImageRowBytes??int.MaxValue);
        var maxDecoded=Math.Min(budget.Limits.MaxImageDecodedBytes,ceiling?.MaxImageDecodedBytes??long.MaxValue);
        if(width>maxDimension || height>maxDimension) throw budget.Limit("MaxImageDimension",origin);
        if(width>maxPixels/height) throw budget.Limit("MaxImagePixels",origin);
        var row=checked(width*components*(bits>8?2:1));
        if(row>maxRow) throw budget.Limit("MaxImageRowBytes",origin);
        if(row>maxDecoded/height) throw budget.Limit("MaxImageDecodedBytes",origin);
        var canonical=checked(row*height);
        var additional=parent is {} ancestor?ancestor.CanonicalBytes:mask is null?0:checked(width*height);
        if(additional>maxDecoded-canonical) throw budget.Limit("MaxImageDecodedBytes",origin);
        var decoded=checked(((width*components*bits+7)/8)*height);
        var encoded=Integer("Length");if(encoded<0) throw budget.Malformed(origin);
        if(encoded>ImageCodecEncodedLimit) throw budget.Limit("MaxImageEncodedBytes",origin);
        return new(width,height,components,decoded,mask,identity,(int)bits);
    }

    private void DebitSampledImageByte(PngImageHeader spec,long offset,long origin)
    {
        var samples=checked(spec.Width*spec.Components);
        var packedRow=(samples*spec.Precision+7)/8;
        var within=offset%packedRow;
        var before=Math.Min(samples,within*8/spec.Precision);
        var after=Math.Min(samples,(within+1)*8/spec.Precision);
        var produced=(after-before)*(spec.Precision>8?2:1);
        if(produced!=0) DebitImageCodecSamples(produced,origin);
    }

    private async ValueTask<Dictionary> ResolveImageHeaderAsync(Dictionary header,long origin)
    {
        await ReadOptionalObjectMembershipAsync(header,origin).ConfigureAwait(false);
        // Only bounded known metadata can be cloned; stream Filter/DecodeParms retain existing grammar.
        if(header.Items.Count>12) throw UnsupportedImage(origin);
        var items=new SortedDictionary<byte[],Value>(header.Comparer);
        foreach(var pair in header.Items)
        {
            budget.Work(1,origin);
            var value=Matches(pair.Key,"SMask") || Matches(pair.Key,"OC")?pair.Value:await ResolveAsyncResourceValue(pair.Value).ConfigureAwait(false);
            if(Matches(pair.Key,"Decode") && value is Array array)
            {
                if(array.Items.Count>6) throw budget.Malformed(origin);
                var values=new List<Value>(array.Items.Count);
                foreach(var item in array.Items) values.Add(await ResolveAsyncResourceValue(item).ConfigureAwait(false));
                value=new Array(values);
            }
            items.Add(pair.Key,value);
        }
        return new Dictionary(items);
    }
}
