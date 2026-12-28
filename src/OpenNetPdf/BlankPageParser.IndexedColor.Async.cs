namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask ReadSourceIndexedColorAsync(SourceColorSpaceDefinition node, Array array, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (array.Items.Count != 4) throw MalformedColor(origin);
        var rawBase = array.Items[1]; var baseValue = await PatternResolveAsync(rawBase).ConfigureAwait(false);
        IndexedBaseName(baseValue, origin);
        if (baseValue is Array baseArray && baseArray.Items.Count != 0)
            IndexedBaseName(await PatternResolveAsync(baseArray.Items[0]).ConfigureAwait(false), origin);
        var basis = await ReadSourceColorSpaceAsync(rawBase, origin).ConfigureAwait(false);
        var required = IndexedShape(node, basis, await PatternResolveAsync(array.Items[2]).ConfigureAwait(false), origin);
        var raw = array.Items[3]; Value lookup; Reference? stream = null;
        if (raw is Reference reference)
        {
            var header = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (header.Stream)
            { if (header.Value is not Dictionary) throw MalformedColor(origin); lookup = header.Value; stream = reference; }
            else lookup = await PatternResolveAsync(raw).ConfigureAwait(false);
        }
        else lookup = await PatternResolveAsync(raw).ConfigureAwait(false);
        if (lookup is not Text && stream is null) throw MalformedColor(origin);
        var identity = raw is Reference ? raw : lookup;
        if (FindIndexedLookup(identity, origin) is { } existing)
        { IndexedLookupFacts(node, existing.Length, required, stream, origin); return; }
        var remaining = IndexedAllowance(required, origin);
        if (lookup is Text text)
        {
            if (text.Bytes.LongLength > remaining) throw budget.Limit("MaxColorDataBytes", origin);
            for (var at = 0; at < text.Bytes.Length; at += 1024)
                budget.Work(Math.Min(1024, text.Bytes.Length - at), origin);
            IndexedLookupFacts(node, text.Bytes.LongLength, required, null, origin);
            PublishIndexedLookup(identity, required, origin); return;
        }
        _ = await SourceColorDictionaryAsync(stream!, origin, stream: true).ConfigureAwait(false);
        byte[]? bytes = null;
        try
        {
            bytes = await ReadImageCodecPayloadAsync(stream!, origin, terminal: false,
                maximumBytes: remaining, useImageLimit: false, limitName: "MaxColorDataBytes",decodedByte: _=>renderingBudget?.Decoded(1)).ConfigureAwait(false);
            IndexedLookupFacts(node, bytes.LongLength, required, stream, origin);
            PublishIndexedLookup(identity, bytes.LongLength, origin);
        }
        finally
        {
            var storage = bytes is null ? 0 : ImageCodecArrayStorage(bytes.Length);
            RetireSecurityPayload(bytes); bytes = null; budget.ReleaseStorage(storage);
        }
    }
}
