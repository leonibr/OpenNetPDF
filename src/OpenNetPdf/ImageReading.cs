namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private (long Start, long Length) ReadImageObject(Dictionary dictionary, Reference reference, long origin)
    {
        budget.Work(1, origin);
        dictionary = CanonicalOptionalObjectDictionary(dictionary, reference);
        var securityHeader=ValidateSecurityStreamFilters(dictionary,false);
        if(!securityHeader.IsCompleted)throw new InvalidOperationException("Synchronous security filter acquisition suspended.");
        dictionary=securityHeader.GetAwaiter().GetResult();
        AdmitSourceStructureObjectParent(dictionary,reference);
        ReadOptionalObjectMembership(dictionary, origin);
        budget.CheckImageResource(reference.Object, reference.Generation, origin);
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if (Matches(pair.Key, "Type") || Matches(pair.Key, "Subtype") || Matches(pair.Key, "Width")
                || Matches(pair.Key, "Height") || Matches(pair.Key, "BitsPerComponent") || Matches(pair.Key, "ColorSpace")
                || Matches(pair.Key, "Filter") || Matches(pair.Key, "DecodeParms") || Matches(pair.Key, "Length")
                || Matches(pair.Key, "OC") || Matches(pair.Key,"StructParent")) continue;
            throw budget.Unsupported(origin);
        }
        var width = Integer("Width"); var height = Integer("Height");
        if (width <= 0 || height <= 0) throw budget.Malformed(origin);
        if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension", origin);
        if (width > budget.Limits.MaxImagePixels / height) throw budget.Limit("MaxImagePixels", origin);
        var bits = Integer("BitsPerComponent");
        if (bits is not 1 and not 2 and not 4 and not 8 and not 16) throw budget.Malformed(origin);
        if (bits != 8) throw budget.Unsupported(origin);
        var color = ResolveTextValue(Required(dictionary, "ColorSpace"));
        if (color is not Name && color is not Array) throw budget.Malformed(origin);
        if (color is not Name colorName) throw budget.Unsupported(origin);
        var components = Matches(colorName.Bytes, "DeviceGray") ? 1 : Matches(colorName.Bytes, "DeviceRGB") ? 3 : 0;
        if (components == 0) throw budget.Unsupported(origin);
        var filter = ResolveTextValue(Required(dictionary, "Filter"));
        if (filter is not Name && filter is not Array) throw budget.Malformed(origin);
        var arrayFilter = filter is Array;
        if (filter is Array { Items.Count: 1 } filters) filter = ResolveTextValue(filters.Items[0]);
        if (filter is not Name && filter is not Array) throw budget.Malformed(origin);
        if (filter is not Name filterName || !Matches(filterName.Bytes, "DCTDecode")) throw budget.Unsupported(origin);
        if (TryGet(dictionary, "DecodeParms", out var parameters) && parameters is not Null)
        {
            parameters = ResolveTextValue(parameters);
            if (arrayFilter && parameters is Array { Items.Count: 1 } values) parameters = ResolveTextValue(values.Items[0]);
            if (parameters is not Null)
            {
                var settings = RequireDictionary(parameters);
                foreach (var pair in settings.Items)
                {
                    budget.Work(1, origin);
                    if (!Matches(pair.Key, "ColorTransform")) throw budget.Unsupported(origin);
                    if (ResolveTextValue(pair.Value) is not Number { Integer: 0 or 1 }) throw budget.Malformed(origin);
                }
            }
        }
        // Length uses ordinary bounded reference resolution; no direct-Length-only image subset.
        var length = Integer("Length");
        if (length < 0) throw budget.Malformed(origin);
        Expect("stream"); var start = lexer.Position;
        if (lexer.At(start) == 10) start++;
        else if (lexer.At(start) == 13 && lexer.At(start + 1) == 10) start += 2;
        else throw budget.Malformed(start);
        if (start > eof || length > eof - start) throw budget.Malformed(start);
        var physicalLength = length;
        var securityWindow = OpenSecurityStream(start, length,SecurityStreamDecrypts(dictionary));
        try
        {
        if (securityWindow is not null) length = securityWindow.Length;
        if (length > budget.Limits.MaxImageEncodedBytes || length > int.MaxValue) throw budget.Limit("MaxImageEncodedBytes", origin);
        if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
        if (length > budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes) throw budget.Limit("MaxLifetimeContentBytes", origin);
        lifetimeContentBytes += length;
        var limits = new JpegStructureLimits(budget.Limits.MaxImageDimension, budget.Limits.MaxImagePixels, budget.Limits.MaxImageMarkers);
        // Fixed callbacks/parser state are covered by the existing charged header lease. No payload array.
        JpegHeader header;
        try { header = JpegStructure.Read((int)length, at => lexer.At(start + at), limits, amount => budget.Work(amount, start),
            (at, remaining) => lexer.SkipBufferedJpegData(start + at, remaining)); }
        catch (PdfException failure) when (failure.FeatureId == "PDF-014")
        {
            var offset = start + (failure.SourceOffset ?? 0);
            throw failure.Code == "MalformedInput" ? budget.Malformed(offset) : budget.Unsupported(offset);
        }
        catch (PdfException failure) when (failure.FeatureId == "PDF-080" && failure.LimitName is "MaxDimension" or "MaxPixels" or "MaxMarkers")
        {
            var name = failure.LimitName switch { "MaxDimension" => "MaxImageDimension", "MaxPixels" => "MaxImagePixels", _ => "MaxImageMarkers" };
            throw budget.Limit(name, start + (failure.SourceOffset ?? 0));
        }
        if (header.Width != width || header.Height != height || header.Components != components) throw budget.Malformed(start);
        return (start, physicalLength);
        }
        finally { CloseSecurityStream(securityWindow, false); }

        long Integer(string name)
            => ResolveTextValue(Required(dictionary, name)) is Number { Integer: { } value } ? value : throw budget.Malformed(origin);
    }
}
