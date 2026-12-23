namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private ValueTask<SourceColorSpaceDefinition> ReadSourceColorSpaceAsync(Value raw, long origin)
        => ReadSourceColorSpaceAsync(raw, origin, alternate: false);

    private async ValueTask<SourceColorSpaceDefinition> ReadSourceColorSpaceAsync(Value raw, long origin, bool alternate)
    {
        ColorEnter(origin);
        try
        {
            var value = await PatternResolveAsync(raw).ConfigureAwait(false);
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
            if (await PatternResolveAsync(array.Items[0]).ConfigureAwait(false) is not Name head) throw MalformedColor(origin);
            if (Matches(head.Bytes, "DeviceGray") || Matches(head.Bytes, "DeviceRGB") || Matches(head.Bytes, "DeviceCMYK"))
            { if (array.Items.Count != 1) throw MalformedColor(origin); return SourceDeviceColor(raw, head, origin); }
            if (alternate && Matches(head.Bytes, "Pattern")) throw MalformedColor(origin);
            var kind = ColorKind(head, origin);
            if (kind == SourceColorSpaceKind.DeviceN ? array.Items.Count is not (4 or 5)
                : array.Items.Count != (kind is SourceColorSpaceKind.Indexed or SourceColorSpaceKind.Separation ? 4 : 2)) throw MalformedColor(origin);
            if (alternate && kind == SourceColorSpaceKind.IccBased) throw UnsupportedColor(origin);
            var node = NewSourceColor(raw, value, kind, origin); node.State = 1;
            if (kind is SourceColorSpaceKind.Separation or SourceColorSpaceKind.DeviceN)
                await ReadSourceSpecialColorAsync(node, array, origin).ConfigureAwait(false);
            else if (kind == SourceColorSpaceKind.Indexed)
                await ReadSourceIndexedColorAsync(node, array, origin).ConfigureAwait(false);
            else if (kind == SourceColorSpaceKind.IccBased)
            { RequireEdition(3, origin); await ReadSourceIccAsync(node, array.Items[1], origin).ConfigureAwait(false); }
            else
            {
                RequireEdition(1, origin);
                ColorComponents(node, kind == SourceColorSpaceKind.CalGray ? 1 : 3, origin);
                var dictionary = await SourceColorDictionaryAsync(array.Items[1], origin, stream: false).ConfigureAwait(false);
                node.Dictionary = dictionary;
                await ReadSourceCieAsync(node, dictionary, origin).ConfigureAwait(false);
            }
            CompleteSourceColor(node, origin); return node;
        }
        catch (PdfException error) when (error.FeatureId is not ("PDF-016" or "PDF-050") && (error.Code is "MalformedInput" or "UnsupportedFeature"))
        { throw ColorSourceException(error, origin); }
        finally { sourceColorDepth--; budget.ReleaseStorage(1024); }
    }

    private async ValueTask<Dictionary> SourceColorDictionaryAsync(Value raw, long origin, bool stream)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (raw is Reference reference)
        {
            var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (header.Stream != stream || header.Value is not Dictionary dictionary) throw MalformedColor(origin);
            return dictionary;
        }
        if (stream || await PatternResolveAsync(raw).ConfigureAwait(false) is not Dictionary direct) throw MalformedColor(origin);
        return direct;
    }

    private async ValueTask<double> ColorNumberAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        var value = await PatternResolveAsync(raw).ConfigureAwait(false); budget.Work(1, origin);
        return value is Number number && double.IsFinite(number.Real) ? number.Real : throw MalformedColor(origin);
    }

    private async ValueTask<double[]> ColorNumbersAsync(Dictionary dictionary, string key, int count, PatternSourceScratch scratch,
        long origin, bool required = false)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        budget.Work(1, origin);
        if (!TryGet(dictionary, key, out var raw))
        { if (required) throw MalformedColor(origin); return []; }
        var value = await PatternResolveAsync(raw).ConfigureAwait(false);
        if (value is Null && !required) return [];
        if (value is not Array array || array.Items.Count != count) throw MalformedColor(origin);
        var values = scratch.Numbers(count, origin);
        for (int i = 0; i < count; i++) values[i] = await ColorNumberAsync(array.Items[i], origin).ConfigureAwait(false);
        return values;
    }

    private async ValueTask ReadSourceCieAsync(SourceColorSpaceDefinition node, Dictionary dictionary, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        ColorKeys(dictionary, node.Kind == SourceColorSpaceKind.CalGray ? "WhitePoint|BlackPoint|Gamma"
            : node.Kind == SourceColorSpaceKind.CalRgb ? "WhitePoint|BlackPoint|Gamma|Matrix"
            : "WhitePoint|BlackPoint|Range", origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var white = await ColorNumbersAsync(dictionary, "WhitePoint", 3, scratch, origin, required: true).ConfigureAwait(false);
        var black = await ColorNumbersAsync(dictionary, "BlackPoint", 3, scratch, origin).ConfigureAwait(false);
        double[] gamma = [], matrix = [], range = [];
        if (node.Kind == SourceColorSpaceKind.CalGray)
        {
            gamma = scratch.Numbers(1, origin);
            var value = TryGet(dictionary, "Gamma", out var raw) ? await PatternResolveAsync(raw).ConfigureAwait(false) : null;
            gamma[0] = value is null or Null ? 1 : await ColorNumberAsync(value, origin).ConfigureAwait(false);
        }
        else if (node.Kind == SourceColorSpaceKind.CalRgb)
        {
            gamma = await ColorNumbersAsync(dictionary, "Gamma", 3, scratch, origin).ConfigureAwait(false);
            matrix = await ColorNumbersAsync(dictionary, "Matrix", 9, scratch, origin).ConfigureAwait(false);
        }
        else range = await ColorNumbersAsync(dictionary, "Range", 4, scratch, origin).ConfigureAwait(false);
        ValidateCieFacts(node, white, black, gamma, matrix, range, origin);
    }

    private async ValueTask ReadSourceIccAsync(SourceColorSpaceDefinition node, Value raw, long origin)
    {
        if (sourceColorDepth >= ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (raw is not Reference reference) throw MalformedColor(origin);
        var dictionary = await SourceColorDictionaryAsync(reference, origin, stream: true).ConfigureAwait(false);
        node.Dictionary = dictionary; node.ProfileReference = reference;
        ColorKeys(dictionary, "N|Alternate|Range|Length|Filter|DecodeParms|Metadata|DL", origin);
        if (!TryGet(dictionary, "N", out var rawN)
            || await PatternResolveAsync(rawN).ConfigureAwait(false) is not Number { Integer: 1 or 3 or 4 } number) throw MalformedColor(origin);
        ColorComponents(node, (int)number.Integer!.Value, origin);
        using var scratch = new PatternSourceScratch(this, origin);
        var range = await ColorNumbersAsync(dictionary, "Range", 2 * node.Components, scratch, origin).ConfigureAwait(false);
        ValidateIccRange(range, node.Components, origin);
        if (TryGet(dictionary, "Alternate", out var alternate) && await PatternResolveAsync(alternate).ConfigureAwait(false) is not Null)
            ValidateIccAlternate(node, await ReadSourceColorSpaceAsync(alternate, origin, alternate: true).ConfigureAwait(false), origin);
        if (TryGet(dictionary, "Metadata", out var metadata)) await ReadSourceColorMetadataAsync(metadata, origin).ConfigureAwait(false);
        var profile = SourceProfileNode(reference, origin);
        if (!profile.Complete)
        {
            byte[]? bytes = null;
            try
            {
                bytes = await ReadColorProfilePayloadAsync(reference, origin,
                    ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorDataBytes - sourceColorDataBytes).ConfigureAwait(false);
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

    private async ValueTask ReadSourceColorMetadataAsync(Value raw, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (raw is Null) return;
        if (raw is not Reference reference) throw MalformedColor(origin);
        var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
        if (!header.Stream && header.Value is Null) return;
        if (!header.Stream || header.Value is not Dictionary) throw MalformedColor(origin);
        RequireEdition(4, origin);
        // Preserve inert metadata through the existing bounded copy graph.
    }
}
