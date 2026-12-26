namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // The enclosing driver charges512 bytes for these facts and fax parameters.
    // Dictionaries, references and codec payloads remain with their actual owner.
    private sealed class SourceImageCodecHeader
    {
        internal PdfImageKind Kind;
        internal int Width, Height, Components, Precision;
        internal long EncodedLength;
        internal int? ColorTransform;
        internal CcittDecodeParameters? Fax;
        internal Reference? Mask, Globals;
        internal int SMaskInData;
        internal int DecodeComponents;
        internal bool HasUpstreamFilters, HasColorSpace;
    }

    private SourceImageCodecHeader? ReadSourceImageCodecHeader(Dictionary dictionary, Reference identity, long origin)
        => ReadSourceImageCodecHeaderCore(dictionary, identity, origin, false).GetAwaiter().GetResult();
    private ValueTask<SourceImageCodecHeader?> ReadSourceImageCodecHeaderAsync(Dictionary dictionary, Reference identity, long origin)
        => ReadSourceImageCodecHeaderCore(dictionary, identity, origin, true);

    private async ValueTask<SourceImageCodecHeader?> ReadSourceImageCodecHeaderCore(Dictionary dictionary,
        Reference identity, long origin, bool asynchronous,bool canonicalize=true)
    {
        if(canonicalize)dictionary = CanonicalOptionalObjectDictionary(dictionary, identity);
        await AdmitSourceStructureObjectParent(dictionary,identity,asynchronous).ConfigureAwait(false);
        // Includes the bounded continuation, resolver delegates, temporary facts
        // and fax parameter record. No cloned dictionary/array is necessary.
        budget.Storage(4096, origin);
        try
        {
            budget.Work(1, origin);
            if (asynchronous) await ReadOptionalObjectMembershipAsync(dictionary, origin).ConfigureAwait(false);
            else ReadOptionalObjectMembership(dictionary, origin);
            if (!TryGet(dictionary, "Filter", out var rawFilters)) return null;
            var filters = await Resolve(rawFilters).ConfigureAwait(false);
            if (filters is Null) return null;
            var count = filters is Array array ? array.Items.Count : 1;
            if (count == 0) throw Malformed();
            if (count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength", origin);
            var terminal = await Filter(count - 1).ConfigureAwait(false);
            var kind = Kind(terminal);
            for (var i = 0; i < count - 1; i++)
            {
                budget.Work(1, origin); var name = await Filter(i).ConfigureAwait(false);
                if (Kind(name) is not null) throw Unsupported();
                if (kind is not null && !Matches(name.Bytes, "FlateDecode") && !Matches(name.Bytes, "ASCIIHexDecode")
                    && !Matches(name.Bytes, "ASCII85Decode") && !Matches(name.Bytes, "LZWDecode") && !Matches(name.Bytes, "RunLengthDecode"))
                    throw Unsupported();
            }
            if (kind is null) return null;
            Value parameters = new Null();
            if (TryGet(dictionary, "DecodeParms", out var rawParameters))
            {
                parameters = await Resolve(rawParameters).ConfigureAwait(false);
                if (parameters is not Null)
                {
                    if (filters is Array)
                    {
                        if (parameters is not Array values || values.Items.Count != count) throw Malformed();
                        for (var i = 0; i < count; i++)
                        {
                            var item = await Resolve(values.Items[i]).ConfigureAwait(false);
                            if (item is not Null and not Dictionary) throw Malformed();
                            if (i == count - 1) parameters = item;
                        }
                    }
                    else if (parameters is not Dictionary) throw Malformed();
                }
            }
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (Matches(pair.Key, "Type") || Matches(pair.Key, "Subtype") || Matches(pair.Key, "Width")
                    || Matches(pair.Key, "Height") || Matches(pair.Key, "BitsPerComponent") || Matches(pair.Key, "ColorSpace")
                    || Matches(pair.Key, "Length") || Matches(pair.Key, "Filter") || Matches(pair.Key, "DecodeParms")
                    || Matches(pair.Key, "ImageMask") || Matches(pair.Key, "Mask") || Matches(pair.Key, "SMask")
                    || Matches(pair.Key, "SMaskInData") || Matches(pair.Key, "Decode") || Matches(pair.Key, "Interpolate") || Matches(pair.Key, "Intent")
                    || Matches(pair.Key, "OC") || Matches(pair.Key,"StructParent")) continue;
                throw Unsupported();
            }
            if (TryGet(dictionary, "Type", out var type) && await Resolve(type).ConfigureAwait(false) is not Null)
                await RequireName(type, "XObject").ConfigureAwait(false);
            await RequireName(Required(dictionary, "Subtype"), "Image").ConfigureAwait(false);
            if (await Flag(dictionary, "ImageMask", false).ConfigureAwait(false)) throw Unsupported();
            _ = await Flag(dictionary, "Interpolate", false).ConfigureAwait(false);
            if (TryGet(dictionary, "Intent", out var rawIntent))
            {
                var intent = await Resolve(rawIntent).ConfigureAwait(false);
                if (intent is not Null) { RequireEdition(1, origin); _ = ReadSourceRenderingIntent(intent, origin); }
            }
            var width = await Integer(dictionary, "Width").ConfigureAwait(false);
            var height = await Integer(dictionary, "Height").ConfigureAwait(false);
            if (width <= 0 || height <= 0) throw Malformed();
            if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension)
                throw budget.Limit("MaxImageDimension", origin);
            if (width > budget.Limits.MaxImagePixels / height) throw budget.Limit("MaxImagePixels", origin);
            var length = await Integer(dictionary, "Length").ConfigureAwait(false);
            if (length < 0) throw Malformed();
            if (length > budget.Limits.MaxImageEncodedBytes) throw budget.Limit("MaxImageEncodedBytes", origin);
            if (length > budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
            var facts = new SourceImageCodecHeader
            { Kind = kind.Value, Width = (int)width, Height = (int)height, HasUpstreamFilters = count > 1, EncodedLength = length };
            if (kind == PdfImageKind.Jbig2) RequireEdition(4, origin);
            if (kind == PdfImageKind.Jpeg2000) RequireEdition(5, origin);
            if (TryGet(dictionary, "ColorSpace", out var rawColor) && await Resolve(rawColor).ConfigureAwait(false) is not Null)
            {
                facts.HasColorSpace = true;
                var color = asynchronous ? await ReadSourceColorSpaceAsync(rawColor, origin).ConfigureAwait(false) : ReadSourceColorSpace(rawColor, origin);
                if (asynchronous) await AdmitSourceColorDefaultsAsync(color, sourceImageColorResources ?? textResources, origin).ConfigureAwait(false);
                else AdmitSourceColorDefaults(color, textResources, origin);
                if (kind == PdfImageKind.Jpeg)
                {
                    if (color.Components is not (1 or 3) || color.Kind is not (SourceColorSpaceKind.Gray or SourceColorSpaceKind.Rgb
                        or SourceColorSpaceKind.CalGray or SourceColorSpaceKind.CalRgb or SourceColorSpaceKind.IccBased)) throw Unsupported();
                }
                else if (color.Kind is not (SourceColorSpaceKind.Gray or SourceColorSpaceKind.Rgb)) throw Unsupported();
                facts.Components = color.Components;
            }
            else if (kind != PdfImageKind.Jpeg2000) throw Malformed();
            var precision = await Integer(dictionary, "BitsPerComponent", kind == PdfImageKind.Jpeg2000 ? 0 : null).ConfigureAwait(false);
            if (kind == PdfImageKind.Jpeg2000)
            {
                // Table89: optional dictionary BPC is ignored for JPX; the codec
                // supplies its actual unsigned precision, not this hint.
                facts.Precision = 0;
            }
            else
            {
                if (precision is not (1 or 2 or 4 or 8 or 16)) throw Malformed();
                if (precision != (kind == PdfImageKind.Jpeg ? 8 : 1)) throw Malformed();
                facts.Precision = (int)precision;
                if (kind != PdfImageKind.Jpeg && facts.Components != 1) throw Malformed();
            }
            if (TryGet(dictionary, "Decode", out var rawDecode) && await Resolve(rawDecode).ConfigureAwait(false) is not Null)
            {
                var decode = await Resolve(rawDecode).ConfigureAwait(false);
                if (decode is not Array values || values.Items.Count is not (2 or 6)) throw Malformed();
                if (facts.Components != 0 && values.Items.Count != facts.Components * 2) throw Malformed();
                facts.DecodeComponents = values.Items.Count / 2;
                foreach (var item in values.Items)
                    if (await Resolve(item).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real)) throw Malformed();
            }
            if (TryGet(dictionary, "Mask", out var rawMask) && await Resolve(rawMask).ConfigureAwait(false) is not Null)
                throw Unsupported(); // Explicit stencil and color-key image masks are not selected.
            if (TryGet(dictionary, "SMask", out var mask) && mask is not Null)
            {
                if (mask is not Reference reference || reference == identity) throw Malformed();
                RequireEdition(4, origin); facts.Mask = reference;
            }
            var smaskInData = await Integer(dictionary, "SMaskInData", 0).ConfigureAwait(false);
            if (smaskInData is < 0 or > 2) throw Malformed();
            if (smaskInData != 0 && facts.Mask is not null) throw Malformed();
            if (smaskInData == 2 || smaskInData != 0 && kind != PdfImageKind.Jpeg2000) throw Unsupported();
            facts.SMaskInData = (int)smaskInData;
            var settings = parameters as Dictionary;
            if (settings is not null)
            foreach (var pair in settings.Items)
            {
                budget.Work(1, origin);
                var allowed = kind == PdfImageKind.Jpeg ? Matches(pair.Key, "ColorTransform")
                    : kind == PdfImageKind.Jbig2 ? Matches(pair.Key, "JBIG2Globals")
                    : kind == PdfImageKind.Ccitt && (Matches(pair.Key, "K") || Matches(pair.Key, "Columns") || Matches(pair.Key, "Rows")
                        || Matches(pair.Key, "EndOfLine") || Matches(pair.Key, "EncodedByteAlign") || Matches(pair.Key, "EndOfBlock")
                        || Matches(pair.Key, "BlackIs1") || Matches(pair.Key, "DamagedRowsBeforeError"));
                if (!allowed) throw Unsupported();
            }
            if (settings is not null && kind == PdfImageKind.Jpeg && TryGet(settings, "ColorTransform", out _))
            {
                var transform = await Integer(settings, "ColorTransform").ConfigureAwait(false);
                if (transform is not (0 or 1)) throw Malformed(); facts.ColorTransform = (int)transform;
            }
            if (settings is not null && kind == PdfImageKind.Jbig2 && TryGet(settings, "JBIG2Globals", out var globals) && globals is not Null)
            {
                if (globals is not Reference reference || reference == identity) throw Malformed();
                facts.Globals = reference;
            }
            if (kind == PdfImageKind.Ccitt)
            {
                var k = settings is null ? 0 : await Integer(settings, "K", 0).ConfigureAwait(false);
                var columns = settings is null ? 1728 : await Integer(settings, "Columns", 1728).ConfigureAwait(false);
                var rows = settings is null ? 0 : await Integer(settings, "Rows", 0).ConfigureAwait(false);
                var damaged = settings is null ? 0 : await Integer(settings, "DamagedRowsBeforeError", 0).ConfigureAwait(false);
                var endOfBlock = settings is null || await Flag(settings, "EndOfBlock", true).ConfigureAwait(false);
                // Table11: a required RTC/EOFB overrides the Rows hint. The
                // decoder still enforces the image's finite Height and EOD.
                if (columns <= 0 || rows < 0 || damaged < 0 || columns != width
                    || !endOfBlock && rows != 0 && rows != height) throw Malformed();
                if (damaged != 0) throw Unsupported();
                facts.Fax = new((int)width, (int)height, k < 0 ? -1 : k > 0 ? 1 : 0,
                    settings is not null && await Flag(settings, "EndOfLine", false).ConfigureAwait(false),
                    settings is not null && await Flag(settings, "EncodedByteAlign", false).ConfigureAwait(false),
                    endOfBlock,
                    settings is not null && await Flag(settings, "BlackIs1", false).ConfigureAwait(false));
            }
            return facts;

            async ValueTask<Name> Filter(int i)
            {
                var value = filters is Array items ? items.Items[i] : filters;
                return await Resolve(value).ConfigureAwait(false) is Name name ? name : throw Malformed();
            }
        }
        finally { budget.ReleaseStorage(4096); }

        ValueTask<Value> Resolve(Value value) => asynchronous ? ResolveAsyncResourceValue(value) : ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<long> Integer(Dictionary values, string key, long? fallback = null)
        {
            budget.Work(1, origin);
            if (!TryGet(values, key, out var raw)) return fallback ?? throw Malformed();
            var value = await Resolve(raw).ConfigureAwait(false);
            if (value is Null && fallback.HasValue) return fallback.Value;
            return value is Number { Integer: { } integer } ? integer : throw Malformed();
        }
        async ValueTask<bool> Flag(Dictionary values, string key, bool fallback)
        {
            budget.Work(1, origin); if (!TryGet(values, key, out var raw)) return fallback;
            var value = await Resolve(raw).ConfigureAwait(false);
            return value is Null ? fallback : value is Boolean boolean ? boolean.IsTrue : throw Malformed();
        }
        async ValueTask RequireName(Value raw, string name)
        { if (await Resolve(raw).ConfigureAwait(false) is not Name value || !Matches(value.Bytes, name)) throw Malformed(); }
        PdfException Malformed() => new("MalformedInput", metadataOperation, featureId: "PDF-015", sourceOffset: origin);
        PdfException Unsupported() => new("UnsupportedFeature", metadataOperation, featureId: "PDF-015", sourceOffset: origin);
        PdfImageKind? Kind(Name name) => Matches(name.Bytes, "DCTDecode") ? PdfImageKind.Jpeg
            : Matches(name.Bytes, "CCITTFaxDecode") ? PdfImageKind.Ccitt : Matches(name.Bytes, "JBIG2Decode") ? PdfImageKind.Jbig2
            : Matches(name.Bytes, "JPXDecode") ? PdfImageKind.Jpeg2000 : null;
    }
}
