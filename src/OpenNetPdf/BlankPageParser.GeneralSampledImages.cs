namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool TryReadGeneralSampledImage(Dictionary dictionary, Reference identity, long origin)
        => TryReadGeneralSampledImageCore(dictionary, identity, origin, false).GetAwaiter().GetResult();

    private ValueTask<bool> TryReadGeneralSampledImageAsync(Dictionary dictionary, Reference identity, long origin)
        => TryReadGeneralSampledImageCore(dictionary, identity, origin, true);

    // Validation does not manufacture a Gray/RGB resource, evaluate Decode or
    // expand a palette. The admitted original dictionary/stream stays authoritative.
    private async ValueTask<bool> TryReadGeneralSampledImageCore(Dictionary dictionary,
        Reference identity, long origin, bool asynchronous)
    {
        budget.Storage(4096, origin);
        GeneralSampledHeader? image = null, alpha = null;
        Dictionary? maskDictionary = null;
        Reference? maskIdentity = null;
        try
        {
            var filter = await GeneralSampledFilter(dictionary, origin, asynchronous).ConfigureAwait(false);
            if (filter.TerminalCodec) return false;
            image = await ReadGeneralSampledHeader(dictionary, identity, origin, asynchronous, filter.RunLength).ConfigureAwait(false);
            budget.CheckImageResource(identity.Object, identity.Generation, origin);
            if (image.Samples.Mask is { } mask)
            {
                maskDictionary = image.MaskDictionary!; maskIdentity = mask;
                var maskOrigin = image.MaskOrigin;
                var childFilter = await GeneralSampledFilter(maskDictionary, maskOrigin, asynchronous).ConfigureAwait(false);
                if (childFilter.TerminalCodec) throw UnsupportedColor(maskOrigin);
                alpha = await ReadGeneralSampledHeader(maskDictionary, mask, maskOrigin, asynchronous,
                    childFilter.RunLength, softMask: true).ConfigureAwait(false);
                if (alpha.Color.Kind != SourceColorSpaceKind.Gray) throw MalformedColor(maskOrigin);
                if (alpha.Samples.Mask == identity) throw MalformedColor(maskOrigin);
                if (alpha.Samples.Precision is not (8 or 16) || alpha.Samples.Mask is not null)
                    throw UnsupportedColor(maskOrigin);
                // ISO Table145 permits differing dimensions without Matte;
                // those are valid, but outside this selected same-grid model.
                if (alpha.Samples.Width != image.Samples.Width || alpha.Samples.Height != image.Samples.Height)
                    throw UnsupportedColor(maskOrigin);
                if (alpha.Samples.CanonicalBytes > GeneralSampledDecodedLimit - image.Samples.CanonicalBytes)
                    throw budget.Limit("MaxImageDecodedBytes", origin);
            }
            await ReadGeneralSampledPixels(image.Samples, identity, origin, asynchronous).ConfigureAwait(false);
            if (alpha is not null)
            {
                await ReadGeneralSampledPixels(alpha.Samples, maskIdentity!, image.MaskOrigin, asynchronous).ConfigureAwait(false);
                budget.AdmitImageMask(maskIdentity!.Object, maskIdentity.Generation, image.MaskOrigin);
            }
            budget.AdmitImage(identity.Object, identity.Generation, origin);
            return true;
        }
        finally
        {
            image = alpha = null; dictionary = null!; maskDictionary = null;
            identity = null!; maskIdentity = null; budget.ReleaseStorage(4096);
        }
    }

    private long GeneralSampledDecodedLimit => Math.Min(budget.Limits.MaxImageDecodedBytes,
        budget.ImportImageLimits?.MaxImageDecodedBytes ?? long.MaxValue);

    private async ValueTask ReadGeneralSampledPixels(PngImageHeader spec, Reference identity, long origin, bool asynchronous)
    {
        budget.Storage(1024, origin); byte[]? bytes = null; long held = 0;
        try
        {
            budget.AdmitPixels(checked(spec.Width * spec.Height), origin);
            int length;
            if (asynchronous)
            {
                (_, length) = await ReadImageCodecPayloadCoreAsync(identity, origin, terminal: false,
                    maximumBytes: GeneralSampledDecodedLimit, useImageLimit: false,
                    limitName: "MaxImageDecodedBytes", decodedByte: Produced, retain: false).ConfigureAwait(false);
            }
            else
            {
                bytes = ReadImageCodecPayload(identity, origin, terminal: false,
                    maximumBytes: GeneralSampledDecodedLimit, useImageLimit: false,
                    limitName: "MaxImageDecodedBytes", decodedByte: Produced);
                length = bytes.Length;
            }
            held = ImageCodecArrayStorage(length);
            if (length != spec.Decoded) throw MalformedColor(origin);
            // Unused final row bits are padding, with no zero-bit requirement on
            // source data. No decoded sample or transformed color is retained here.
        }
        finally
        {
            RetireSecurityPayload(bytes); bytes = null; identity = null!; budget.ReleaseStorage(held + 1024);
        }
        void Produced(long offset)
        {
            if (offset >= spec.Decoded) throw MalformedColor(origin);
            DebitSampledImageByte(spec, offset, origin);
        }
    }

    private readonly record struct GeneralSampledFilterFacts(bool TerminalCodec, bool RunLength);

    private async ValueTask<GeneralSampledFilterFacts> GeneralSampledFilter(Dictionary dictionary,
        long origin, bool asynchronous)
    {
        budget.Storage(1024, origin);
        try
        {
            if (!TryGet(dictionary, "Filter", out var raw)) return default;
            var filters = await Resolve(raw).ConfigureAwait(false);
            if (filters is Null) return default;
            var count = filters is Array array ? array.Items.Count : 1;
            if (count == 0) throw MalformedColor(origin);
            if (count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
            var terminal = false; var runLength = false;
            for (var i = 0; i < count; i++)
            {
                budget.Work(1, origin);
                var item = filters is Array values ? values.Items[i] : filters;
                if (await Resolve(item).ConfigureAwait(false) is not Name name) throw MalformedColor(origin);
                var codec = Matches(name.Bytes, "DCTDecode") || Matches(name.Bytes, "CCITTFaxDecode")
                    || Matches(name.Bytes, "JBIG2Decode") || Matches(name.Bytes, "JPXDecode");
                if (codec && i != count - 1) throw UnsupportedColor(origin);
                if (i == count - 1)
                { terminal = codec; runLength = Matches(name.Bytes, "RunLengthDecode"); }
            }
            return new(terminal, runLength);
        }
        finally { dictionary = null!; budget.ReleaseStorage(1024); }
        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value)
            : ValueTask.FromResult(ResolveTextValue(value));
    }

    private sealed record GeneralSampledHeader(PngImageHeader Samples, SourceColorSpaceDefinition Color,
        Dictionary? MaskDictionary, long MaskOrigin);

    private async ValueTask<GeneralSampledHeader> ReadGeneralSampledHeader(Dictionary dictionary,
        Reference identity, long origin, bool asynchronous, bool runLength, bool softMask = false)
    {
        dictionary = CanonicalOptionalObjectDictionary(dictionary, identity);
        await AdmitSourceStructureObjectParent(dictionary,identity,asynchronous).ConfigureAwait(false);
        budget.Storage(2048, origin);
        try
        {
            if (asynchronous) await ReadOptionalObjectMembershipAsync(dictionary, origin).ConfigureAwait(false);
            else ReadOptionalObjectMembership(dictionary, origin);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (pair.Value is Null || Matches(pair.Key, "Type") || Matches(pair.Key, "Subtype")
                    || Matches(pair.Key, "Width") || Matches(pair.Key, "Height") || Matches(pair.Key, "BitsPerComponent")
                    || Matches(pair.Key, "ColorSpace") || Matches(pair.Key, "Length") || Matches(pair.Key, "Filter")
                    || Matches(pair.Key, "DecodeParms") || Matches(pair.Key, "ImageMask") || Matches(pair.Key, "Decode")
                    || Matches(pair.Key, "Interpolate") || Matches(pair.Key, "Intent") || Matches(pair.Key, "SMask")
                    || Matches(pair.Key, "Mask") || Matches(pair.Key, "SMaskInData") || Matches(pair.Key, "OC") || Matches(pair.Key,"StructParent")) continue;
                throw UnsupportedColor(origin);
            }
            if (TryGet(dictionary, "Type", out var type) && await Resolve(type).ConfigureAwait(false) is not Null)
                await RequireName(type, "XObject").ConfigureAwait(false);
            await RequireName(Required(dictionary, "Subtype"), "Image").ConfigureAwait(false);
            if (await Flag("ImageMask").ConfigureAwait(false))
                throw softMask ? MalformedColor(origin) : UnsupportedColor(origin);
            _ = await Flag("Interpolate").ConfigureAwait(false);
            var width = await Integer("Width").ConfigureAwait(false);
            var height = await Integer("Height").ConfigureAwait(false);
            if (width <= 0 || height <= 0) throw MalformedColor(origin);
            var limits = budget.ImportImageLimits;
            var maxDimension = Math.Min(budget.Limits.MaxImageDimension, limits?.MaxImageDimension ?? int.MaxValue);
            var maxPixels = Math.Min(budget.Limits.MaxImagePixels, limits?.MaxImagePixels ?? long.MaxValue);
            if (width > maxDimension || height > maxDimension) throw budget.Limit("MaxImageDimension", origin);
            if (width > maxPixels / height) throw budget.Limit("MaxImagePixels", origin);
            var bits = await Integer("BitsPerComponent").ConfigureAwait(false);
            if (bits is not (1 or 2 or 4 or 8 or 16)) throw MalformedColor(origin);
            if (runLength && bits != 8) throw MalformedColor(origin);
            if (bits == 16) { encounteredPredictor16 = true; RequireEdition(5, origin); }
            var color = asynchronous
                ? await ReadSourceColorSpaceAsync(Required(dictionary, "ColorSpace"), origin).ConfigureAwait(false)
                : ReadSourceColorSpace(Required(dictionary, "ColorSpace"), origin);
            if (!softMask)
            {
                if (asynchronous) await AdmitSourceColorDefaultsAsync(color, sourceImageColorResources ?? textResources, origin).ConfigureAwait(false);
                else AdmitSourceColorDefaults(color, textResources, origin);
            }
            if (color.Kind == SourceColorSpaceKind.Indexed && bits == 16) throw MalformedColor(origin);
            if (color.Components <= 0) throw MalformedColor(origin);
            var maxRow = Math.Min(budget.Limits.MaxImageRowBytes, limits?.MaxImageRowBytes ?? int.MaxValue);
            // Canonical accounting expands packed samples to one byte each, or
            // two bytes for 16-bit precision, without allocating that expansion.
            var canonicalRow = checked(width * color.Components * (bits > 8 ? 2 : 1));
            if (canonicalRow > maxRow) throw budget.Limit("MaxImageRowBytes", origin);
            if (canonicalRow > GeneralSampledDecodedLimit / height) throw budget.Limit("MaxImageDecodedBytes", origin);
            var decoded = checked(((width * color.Components * bits + 7) / 8) * height);
            var length = await Integer("Length").ConfigureAwait(false);
            if (length < 0) throw MalformedColor(origin);
            if (length > ImageCodecEncodedLimit) throw budget.Limit("MaxImageEncodedBytes", origin);
            if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
            if (TryGet(dictionary, "Decode", out var rawDecode))
            {
                var decode = await Resolve(rawDecode).ConfigureAwait(false);
                if (decode is not Null)
                {
                    if (decode is not Array values || values.Items.Count != 2 * color.Components) throw MalformedColor(origin);
                    foreach (var item in values.Items)
                    {
                        budget.Work(1, origin);
                        if (await Resolve(item).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real))
                            throw MalformedColor(origin);
                    }
                    // Finite descending/out-of-range endpoints are valid. Keep
                    // their original numeric spellings; a renderer clamps them
                    // in the actual space (Indexed uses its index-domain default).
                }
            }
            if (TryGet(dictionary, "Intent", out var rawIntent) && await Resolve(rawIntent).ConfigureAwait(false) is not Null)
            {
                if (await Resolve(rawIntent).ConfigureAwait(false) is not Name) throw MalformedColor(origin);
                RequireEdition(1, origin); // Unknown names mean RelativeColorimetric; original bytes remain.
            }
            if (TryGet(dictionary, "Mask", out var rawMask) && rawMask is not Null)
            {
                if (rawMask is Reference explicitMask)
                {
                    var maskValue = asynchronous ? await ReadImportObjectAsync(explicitMask).ConfigureAwait(false) : ReadImportObject(explicitMask);
                    if (maskValue.Stream || maskValue.Value is not Null)
                        throw softMask ? MalformedColor(origin) : UnsupportedColor(origin);
                }
                else if (await Resolve(rawMask).ConfigureAwait(false) is not Null)
                    throw softMask ? MalformedColor(origin) : UnsupportedColor(origin);
            }
            Reference? mask = null; Dictionary? maskDictionary = null; long maskOrigin = origin;
            if (TryGet(dictionary, "SMask", out var rawSoftMask) && rawSoftMask is not Null)
            {
                if (rawSoftMask is not Reference reference || reference == identity) throw MalformedColor(origin);
                var child = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
                if (!child.Stream && child.Value is Null) { }
                else
                {
                    if (!child.Stream || child.Value is not Dictionary childDictionary) throw MalformedColor(origin);
                    if (softMask) throw MalformedColor(origin); // Table145 forbids nested soft masks.
                    mask = reference; maskDictionary = childDictionary; maskOrigin = child.Start; RequireEdition(4, origin);
                }
            }
            if (TryGet(dictionary, "SMaskInData", out var rawInData))
            {
                var value = await Resolve(rawInData).ConfigureAwait(false);
                if (value is not Null)
                {
                    if (value is not Number { Integer: { } integer } || integer is < 0 or > 2) throw MalformedColor(origin);
                    if (integer != 0) throw UnsupportedColor(origin);
                }
            }
            return new(new(width, height, color.Components, decoded, mask, identity, (int)bits), color, maskDictionary, maskOrigin);
        }
        finally { dictionary = null!; identity = null!; budget.ReleaseStorage(2048); }
        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value)
            : ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<long> Integer(string key)
        {
            budget.Work(1, origin);
            return await Resolve(Required(dictionary, key)).ConfigureAwait(false) is Number { Integer: { } integer }
                ? integer : throw MalformedColor(origin);
        }
        async ValueTask<bool> Flag(string key)
        {
            budget.Work(1, origin);
            if (!TryGet(dictionary, key, out var raw)) return false;
            var value = await Resolve(raw).ConfigureAwait(false);
            return value is Null ? false : value is Boolean flag ? flag.IsTrue : throw MalformedColor(origin);
        }
        async ValueTask RequireName(Value raw, string name)
        {
            budget.Work(1, origin);
            if (await Resolve(raw).ConfigureAwait(false) is not Name value || !Matches(value.Bytes, name)) throw MalformedColor(origin);
        }
    }
}
