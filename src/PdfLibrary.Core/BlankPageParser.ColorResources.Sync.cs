namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private SourceColorSpaceDefinition ReadSourceColorSpace(Value raw, long origin)
        => ReadSourceColorSpace(raw, origin, alternate: false);

    private SourceColorSpaceDefinition ReadSourceColorSpace(Value raw, long origin, bool alternate)
    {
        ColorEnter(origin);
        try
        {
            var value = PatternResolve(raw);
            if (value is Name device)
            {
                if (alternate && Matches(device.Bytes, "Pattern")) throw MalformedColor(origin);
                return SourceDeviceColor(raw, device, origin);
            }
            if (value is not Array array || array.Items.Count == 0) throw MalformedColor(origin);
            var existing = FindSourceColor(raw, value, origin);
            if (existing is not null)
            {
                if (existing.State != 2) throw MalformedColor(origin);
                AdmitCachedColorDepth(existing, origin);
                if (alternate && existing.Kind == SourceColorSpaceKind.IccBased) throw UnsupportedColor(origin);
                return existing;
            }
            if (PatternResolve(array.Items[0]) is not Name head) throw MalformedColor(origin);
            if (Matches(head.Bytes, "DeviceGray") || Matches(head.Bytes, "DeviceRGB") || Matches(head.Bytes, "DeviceCMYK"))
            { if (array.Items.Count != 1) throw MalformedColor(origin); return SourceDeviceColor(raw, head, origin); }
            if (alternate && Matches(head.Bytes, "Pattern")) throw MalformedColor(origin);
            var kind = ColorKind(head, origin);
            if (kind == SourceColorSpaceKind.DeviceN ? array.Items.Count is not (4 or 5)
                : array.Items.Count != (kind is SourceColorSpaceKind.Indexed or SourceColorSpaceKind.Separation ? 4 : 2)) throw MalformedColor(origin);
            if (alternate && kind == SourceColorSpaceKind.IccBased) throw UnsupportedColor(origin);
            var node = NewSourceColor(raw, value, kind, origin); node.State = 1;
            if (kind is SourceColorSpaceKind.Separation or SourceColorSpaceKind.DeviceN)
                ReadSourceSpecialColor(node, array, origin);
            else if (kind == SourceColorSpaceKind.Indexed)
                ReadSourceIndexedColor(node, array, origin);
            else if (kind == SourceColorSpaceKind.IccBased)
            { RequireEdition(3, origin); ReadSourceIcc(node, array.Items[1], origin); }
            else
            {
                RequireEdition(1, origin);
                ColorComponents(node, kind == SourceColorSpaceKind.CalGray ? 1 : 3, origin);
                var dictionary = SourceColorDictionary(array.Items[1], origin, stream: false);
                node.Dictionary = dictionary;
                ReadSourceCie(node, dictionary, origin);
            }
            CompleteSourceColor(node, origin); return node;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-016" or "PDF-050") && (error.Code is "MalformedInput" or "UnsupportedFeature"))
        { throw ColorSourceException(error, origin); }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private Dictionary SourceColorDictionary(Value raw, long origin, bool stream)
    {
        if (raw is Reference reference)
        {
            var header = ReadImportObject(reference);
            if (header.Stream != stream || header.Value is not Dictionary dictionary) throw MalformedColor(origin);
            return dictionary;
        }
        if (stream || PatternResolve(raw) is not Dictionary direct) throw MalformedColor(origin);
        return direct;
    }

    private double ColorNumber(Value raw, long origin)
    {
        var value = PatternResolve(raw); budget.Work(1, origin);
        return value is Number number && double.IsFinite(number.Real) ? number.Real : throw MalformedColor(origin);
    }

    private double[] ColorNumbers(Dictionary dictionary, string key, int count, PatternSourceScratch scratch,
        long origin, bool required = false)
    {
        budget.Work(1, origin);
        if (!TryGet(dictionary, key, out var raw))
        { if (required) throw MalformedColor(origin); return []; }
        var value = PatternResolve(raw);
        if (value is Null && !required) return [];
        if (value is not Array array || array.Items.Count != count) throw MalformedColor(origin);
        var values = scratch.Numbers(count, origin);
        for (int i = 0; i < count; i++) values[i] = ColorNumber(array.Items[i], origin);
        return values;
    }

    private void ReadSourceCie(SourceColorSpaceDefinition node, Dictionary dictionary, long origin)
    {
        ColorKeys(dictionary, node.Kind == SourceColorSpaceKind.CalGray ? "WhitePoint|BlackPoint|Gamma"
            : node.Kind == SourceColorSpaceKind.CalRgb ? "WhitePoint|BlackPoint|Gamma|Matrix"
            : "WhitePoint|BlackPoint|Range", origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var white = ColorNumbers(dictionary, "WhitePoint", 3, scratch, origin, required: true);
        var black = ColorNumbers(dictionary, "BlackPoint", 3, scratch, origin);
        double[] gamma = [], matrix = [], range = [];
        if (node.Kind == SourceColorSpaceKind.CalGray)
        {
            gamma = scratch.Numbers(1, origin);
            var value = TryGet(dictionary, "Gamma", out var raw) ? PatternResolve(raw) : null;
            gamma[0] = value is null or Null ? 1 : ColorNumber(value, origin);
        }
        else if (node.Kind == SourceColorSpaceKind.CalRgb)
        {
            gamma = ColorNumbers(dictionary, "Gamma", 3, scratch, origin);
            matrix = ColorNumbers(dictionary, "Matrix", 9, scratch, origin);
        }
        else range = ColorNumbers(dictionary, "Range", 4, scratch, origin);
        ValidateCieFacts(node, white, black, gamma, matrix, range, origin);
    }

    private void ReadSourceIcc(SourceColorSpaceDefinition node, Value raw, long origin)
    {
        if (sourceColorDepth >= ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
        if (raw is not Reference reference) throw MalformedColor(origin);
        var dictionary = SourceColorDictionary(reference, origin, stream: true);
        node.Dictionary = dictionary; node.ProfileReference = reference;
        ColorKeys(dictionary, "N|Alternate|Range|Length|Filter|DecodeParms|Metadata|DL", origin);
        if (!TryGet(dictionary, "N", out var rawN)
            || PatternResolve(rawN) is not Number { Integer: 1 or 3 or 4 } number) throw MalformedColor(origin);
        ColorComponents(node, (int)number.Integer!.Value, origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var range = ColorNumbers(dictionary, "Range", 2 * node.Components, scratch, origin);
        ValidateIccRange(range, node.Components, origin);
        if (TryGet(dictionary, "Alternate", out var alternate) && PatternResolve(alternate) is not Null)
            ValidateIccAlternate(node, ReadSourceColorSpace(alternate, origin, alternate: true), origin);
        if (TryGet(dictionary, "Metadata", out var metadata)) ReadSourceColorMetadata(metadata, origin);
        var profile = SourceProfileNode(reference, origin);
        if (!profile.Complete)
        {
            byte[]? bytes = null;
            try
            {
                bytes = ReadColorProfilePayload(reference, origin,
                    ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorDataBytes - sourceColorDataBytes);
                profile.Facts = ValidateSourceIcc(bytes, origin);
                if (profile.Facts.Components != node.Components) throw MalformedColor(origin);
                profile.DecodedLength = bytes.LongLength; profile.Complete = true;
            }
            finally
            {
                long storage = bytes is null ? 0 : checked((64L + bytes.LongLength + 7) & ~7L);
                RetireSecurityPayload(bytes); bytes = null; budget.ReleaseStorage(storage);
            }
        }
        if (profile.Facts.Components != node.Components) throw MalformedColor(origin);
        if (!profile.Facts.SourceCapability) throw UnsupportedColor(origin);
        if (importCurrentPage) importCopier?.RecordIccProfilePayload(reference, profile.DecodedLength);
        node.ProfileFacts = profile.Facts;
        if (profile.Facts.MajorVersion == 4) RequireEdition(7, origin);
    }

    private void ReadSourceColorMetadata(Value raw, long origin)
    {
        if (raw is Null) return;
        if (raw is not Reference reference) throw MalformedColor(origin);
        var header = ReadImportObject(reference);
        if (!header.Stream && header.Value is Null) return;
        if (!header.Stream || header.Value is not Dictionary) throw MalformedColor(origin);
        RequireEdition(4, origin);
        // This inert stream remains in the original copy graph; admission never
        // parses XML, activates a provider or opens an external metadata locator.
    }
}
