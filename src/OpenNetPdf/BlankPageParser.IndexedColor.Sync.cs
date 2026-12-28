namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private void ReadSourceIndexedColor(SourceColorSpaceDefinition node, Array array, long origin)
    {
        if (array.Items.Count != 4) throw MalformedColor(origin);
        var rawBase = array.Items[1]; var baseValue = PatternResolve(rawBase);
        IndexedBaseName(baseValue, origin);
        if (baseValue is Array baseArray && baseArray.Items.Count != 0)
            IndexedBaseName(PatternResolve(baseArray.Items[0]), origin);
        var basis = ReadSourceColorSpace(rawBase, origin);
        var required = IndexedShape(node, basis, PatternResolve(array.Items[2]), origin);
        var raw = array.Items[3]; Value lookup; Reference? stream = null;
        if (raw is Reference reference)
        {
            var header = ReadImportObject(reference);
            if (header.Stream)
            { if (header.Value is not Dictionary) throw MalformedColor(origin); lookup = header.Value; stream = reference; }
            else lookup = PatternResolve(raw);
        }
        else lookup = PatternResolve(raw);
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
        _ = SourceColorDictionary(stream!, origin, stream: true);
        byte[]? bytes = null;
        try
        {
            bytes = ReadImageCodecPayload(stream!, origin, terminal: false,
                maximumBytes: remaining, useImageLimit: false, limitName: "MaxColorDataBytes",decodedByte: _=>renderingBudget?.Decoded(1));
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
