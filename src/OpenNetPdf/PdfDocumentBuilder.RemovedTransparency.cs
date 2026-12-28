namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Match import's definition classification, but only over the staged retained
    // graph. Nothing changes on the live batch until RemovePage commits its plan.
    private static void StageRemovedTransparency(RemovedBatchPlan plan, Page[] pages,
        Action<long> charge, Action<long> reserve, Action<long> release)
    {
        var frameStorage = ImportArrayStorage(CopiedEmitFrameCapacity, 32);
        reserve(frameStorage);
        CopiedTransparencyFrame[]? frames = null;
        CopiedTransparencyDefinition? definitions = null;
        long definitionStorage = 0;
        try
        {
            charge(CopiedEmitFrameCapacity);
            frames = new CopiedTransparencyFrame[CopiedEmitFrameCapacity];
            foreach (var item in plan.Objects)
            {
                if (item.OptionalMetadata) { charge(1); continue; }
                charge(1);
                // Only a Form consumes the group quota; page Group metadata does not.
                if (item.StreamKind == CopiedPdfStreamKind.Form)
                foreach (var entry in item.Value.Entries)
                { charge(1); if (CopiedKey(entry.Name, "Group", charge)) { Admit(item.Value, 1); break; } }
                Visit(item.Value);
            }
            foreach (var page in pages)
            {
                charge(1);
                if (page.Copied is { } copied && ReferenceEquals(copied.Batch, plan.Batch)
                    && page.Geometry?.ImportedTransparencyGroup is { } group) Visit(group);
            }
        }
        finally
        {
            frames = null; definitions = null;
            release(frameStorage + definitionStorage);
        }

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
                                if (subtype.Kind == CopiedPdfKind.Name && (CopiedKey(subtype.Bytes, "Alpha", charge)
                                    || CopiedKey(subtype.Bytes, "Luminosity", charge))) Admit(value, 2);
                            }
                            if (!CopiedKey(entry.Name, "ExtGState", charge)) continue;
                            var resources = CopiedDereference(entry.Value, charge);
                            if (shadingPattern) { Admit(resources, 0); continue; }
                            foreach (var state in resources.Entries)
                            { charge(1); Admit(CopiedDereference(state.Value, charge), 0); }
                        }
                    }
                    // Indirect targets are enumerated once in plan.Objects, not
                    // recursively followed from each page/resource alias.
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length)
                        throw new InvalidOperationException("Copied direct depth exceeds its admitted profile.");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames, 0, depth); }
        }

        void Admit(CopiedPdfValue value, int kind)
        {
            for (var item = definitions; item is not null; item = item.Next)
            { charge(1); if (item.Kind == kind && ReferenceEquals(item.Value, value)) return; }
            reserve(256); definitionStorage += 256; charge(1);
            definitions = new(value, kind, definitions);
            if (kind == 0) plan.TransparencyStates++;
            else if (kind == 1) plan.TransparencyGroups++;
            else plan.SoftMasks++;
        }
    }
}
