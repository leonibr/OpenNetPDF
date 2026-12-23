namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record SourceStructureResolvedAttributes(StructureAttributeResolvedInfo Effective, IReadOnlyList<int?>? HeaderElementIndices);

    // Call after hierarchy/ID acquisition. It publishes no reader snapshot and
    // keeps no source callbacks in the owned immutable result.
    private SourceStructureResolvedAttributes[] ResolveSourceStructureAttributes(SourceStructureData data, SourceStructureAttributeData attributes)
    {
        var c = data.Context;
        if (attributes.Elements.Length != data.Elements.Count) throw new InvalidOperationException("Mismatched structure attribute ownership.");
        var input = c.Array<StructureAttributeNodeInput>(data.Elements.Count, IntPtr.Size);
        for (int i = 0; i < input.Length; i++) {
            c.Node(); var node = data.Elements[i]; var values = attributes.Elements[i]; c.Reserve(128);
            input[i] = new(node.Parent, node.Depth, node.ResolvedRole!, values.Revision, values.Attributes, values.Classes);
        }
        var resolved = StructureAttributeResolution.Resolve(input, c.Reserve, c.Work, n => c.Node(n), c.Depth,
            boundary => StructureAttributeUnsupported(c, boundary), name => budget.Limit(name, c.Origin));
        c.Reserve(192); var ids = new SortedDictionary<byte[], int>(new StructureByteComparer(this, c));
        for (int i = 0; i < data.Elements.Count; i++) {
            c.Node(); if (data.Elements[i].Id is not { } id) continue; c.Reserve(128);
            if (!ids.TryAdd(id, i)) throw StructureMalformed(c.Origin);
        }
        var result = c.Array<SourceStructureResolvedAttributes>(resolved.Length, IntPtr.Size);
        for (int i = 0; i < result.Length; i++) {
            c.Node(); var effective = resolved[i]; IReadOnlyList<int?>? targets = null;
            if (effective.Table.Headers is { } headers) {
                var indices = c.Array<int?>(headers.Count, 8); bool current = false;
                foreach (var origin in effective.Resolutions[(int)PdfStructureAttributeProperty.Headers].Origins) {
                    c.Node(); if (origin.RevisionIsCurrent == true) current = true;
                }
                for (int h = 0; h < headers.Count; h++) {
                    c.Node(); var bytes = c.Array<byte>(headers[h].Count, 1);
                    for (int b = 0; b < bytes.Length; b++) { c.Work(); bytes[b] = headers[h][b]; }
                    bool found = ids.TryGetValue(bytes, out int target) && data.Elements[target].ResolvedRole == "TH";
                    if (!found && current) throw StructureMalformed(c.Origin);
                    indices[h] = found ? target : null;
                }
                c.Reserve(64); targets = System.Array.AsReadOnly(indices);
            }
            c.Reserve(80); result[i] = new(effective, targets);
        }
        return result;
    }
}
