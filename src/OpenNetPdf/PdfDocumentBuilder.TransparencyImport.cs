namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int copiedTransparencyStates, copiedTransparencyGroups, copiedSoftMasks;
    private sealed record CopiedTransparencyDefinition(CopiedPdfValue Value, int Kind, CopiedTransparencyDefinition? Next);
    private struct CopiedTransparencyFrame { internal CopiedPdfValue Value; internal int Next; }

    private static bool IsCopiedShadingPattern(CopiedPdfValue value, Action<long> charge)
    {
        foreach (var entry in value.Entries)
        {
            charge(1);
            if (CopiedKey(entry.Name, "PatternType", charge))
                return CopiedDereference(entry.Value, charge).Integer == 2;
        }
        return false;
    }

    private void AdmitCopiedTransparency(CopiedPdfBatch batch, Page[] staged, int count,
        Action<long> charge, Action<long> reserve, Action<long> release, string operation)
    {
        var frameStorage = ImportArrayStorage(CopiedEmitFrameCapacity, 32);
        reserve(frameStorage); charge(CopiedEmitFrameCapacity);
        CopiedTransparencyFrame[]? frames = null;
        CopiedTransparencyDefinition? definitions = null;
        long definitionStorage = 0;
        var states = 0; var groups = 0; var masks = 0;
        try
        {
            frames = new CopiedTransparencyFrame[CopiedEmitFrameCapacity];
            foreach (var item in batch.Objects)
            {
                charge(1);
                if (item.OptionalMetadata) continue;
                if (item.StreamKind == CopiedPdfStreamKind.Form)
                foreach (var entry in item.Value.Entries)
                { charge(1); if (CopiedKey(entry.Name, "Group", charge)) { Admit(item.Value, 1); break; } }
                Visit(item.Value);
            }
            for (var page = 0; page < count; page++)
            { charge(1); if (staged[page].Geometry?.ImportedTransparencyGroup is { } group) Visit(group); }
            batch.TransparencyStates = states; batch.TransparencyGroups = groups; batch.SoftMasks = masks;
        }
        finally { frames = null; definitions = null; release(frameStorage + definitionStorage); }

        void Visit(CopiedPdfValue root)
        {
            var depth = 1; frames![0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                    if (frame.Next == 0 && value.Kind == CopiedPdfKind.Dictionary)
                    {
                        var shadingPattern = IsCopiedShadingPattern(value, charge);
                        foreach (var entry in value.Entries)
                        {
                            charge(1);
                            if (CopiedKey(entry.Name, "S", charge))
                            {
                                var subtype = CopiedDereference(entry.Value, charge);
                                if (subtype.Kind == CopiedPdfKind.Name && (CopiedKey(subtype.Bytes, "Alpha", charge) || CopiedKey(subtype.Bytes, "Luminosity", charge))) Admit(value, 2);
                            }
                            if (!CopiedKey(entry.Name, "ExtGState", charge)) continue;
                            var resources = CopiedDereference(entry.Value, charge);
                            if (shadingPattern) { Admit(resources, 0); continue; }
                            foreach (var state in resources.Entries) { charge(1); Admit(CopiedDereference(state.Value, charge), 0); }
                        }
                    }
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw ImportLimit("MaxDirectNesting");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }

        void Admit(CopiedPdfValue value, int kind)
        {
            for (var item = definitions; item is not null; item = item.Next)
            { charge(1); if (item.Kind == kind && ReferenceEquals(item.Value, value)) return; }
            var requested = kind == 0 ? (long)transparencyStateCount + copiedTransparencyStates + states + 1
                : kind == 1 ? (long)transparencyGroupCount + copiedTransparencyGroups + groups + 1
                : (long)softMaskCount + copiedSoftMasks + masks + 1;
            RequireCapacity(kind == 0 ? options.MaxTransparencyStates : kind == 1 ? options.MaxTransparencyGroups : options.MaxSoftMasks,
                requested, kind == 0 ? "MaxTransparencyStates" : kind == 1 ? "MaxTransparencyGroups" : "MaxSoftMasks", operation);
            reserve(256); definitionStorage += 256; charge(1);
            definitions = new(value, kind, definitions);
            if (kind == 0) states++; else if (kind == 1) groups++; else masks++;
        }
    }
}
