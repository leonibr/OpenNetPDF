namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class SourceIndexedLookup(Value identity, long length, SourceIndexedLookup? next)
    {
        internal readonly Value Identity = identity;
        internal readonly long Length = length;
        internal readonly SourceIndexedLookup? Next = next;
    }
    private SourceIndexedLookup? sourceIndexedLookups;

    private void ResetIndexedColorResources() => sourceIndexedLookups = null;

    private SourceIndexedLookup? FindIndexedLookup(Value identity, long origin)
    {
        for (var item = sourceIndexedLookups; item is not null; item = item.Next)
        { budget.Work(1, origin); if (SamePatternIdentity(item.Identity, identity)) return item; }
        return null;
    }
    private void IndexedBaseName(Value value, long origin)
    {
        if (value is Name name && (Matches(name.Bytes, "Indexed") || Matches(name.Bytes, "Pattern")))
            throw MalformedColor(origin);
    }
    private long IndexedShape(SourceColorSpaceDefinition node, SourceColorSpaceDefinition basis, Value highest, long origin)
    {
        if (basis.Kind == SourceColorSpaceKind.Indexed) throw MalformedColor(origin);
        if (highest is not Number { Integer: >= 0 and <= 255 } number) throw MalformedColor(origin);
        ColorComponents(node, 1, origin); node.HighestIndex = (int)number.Integer!.Value;
        node.Alternate = basis;
        return checked((node.HighestIndex + 1L) * basis.Components);
    }
    private long IndexedAllowance(long required, long origin)
    {
        var remaining = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorDataBytes - sourceColorDataBytes;
        if (required > remaining) throw budget.Limit("MaxColorDataBytes", origin);
        return remaining;
    }
    private void PublishIndexedLookup(Value identity, long length, long origin)
    {
        ColorDefinitionStorage(128, origin); budget.Work(1, origin);
        sourceIndexedLookups = new(identity, length, sourceIndexedLookups);
        sourceColorDataBytes = checked(sourceColorDataBytes + length);
    }
    private void IndexedLookupFacts(SourceColorSpaceDefinition node, long actual, long required, Reference? stream, long origin)
    {
        budget.Work(1, origin);
        if (actual != required) throw MalformedColor(origin);
        node.LookupBytes = actual;
        if (stream is not null && importCurrentPage) importCopier?.RecordIndexedLookupPayload(stream, actual);
    }
}
