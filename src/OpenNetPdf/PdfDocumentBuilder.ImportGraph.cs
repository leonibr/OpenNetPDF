namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private struct CopiedGraphFrame
    {
        internal CopiedPdfValue Value;
        internal int Next, Object, Depth, Longest;
    }

    private static void ValidateCopiedGraph(CopiedPdfBatch batch, PdfImportOptions limits,
        Action<long> charge, Action<long> reserve, Action<long> release)
    {
        var count = batch.Objects.Length;
        var stateStorage = ImportArrayStorage(count, 1) + ImportArrayStorage(count, 4);
        reserve(stateStorage); charge(count * 2L);
        var states = new byte[count]; var heights = new int[count];
        CopiedGraphFrame[] frames = []; var depth = 0;
        long frameStorage = 0;
        try
        {
            for (var root = 0; root < count; root++)
            {
                charge(1);
                if (states[root] != 0) continue;
                Push(batch.Objects[root].Value, root, 1);
                while (depth > 0)
                {
                    charge(1);
                    ref var frame = ref frames[depth - 1];
                    CopiedPdfValue? child = frame.Value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < frame.Value.Items.Length ? frame.Value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < frame.Value.Entries.Length ? frame.Value.Entries[frame.Next++].Value : null,
                        CopiedPdfKind.Reference => frame.Next++ == 0 ? frame.Value : null,
                        _ => null
                    };
                    if (child is null)
                    {
                        var longest = frame.Longest;
                        if (frame.Object >= 0)
                        {
                            longest = checked(longest + 1);
                            if (longest > limits.MaxReferenceDepth) throw ImportLimit("MaxReferenceDepth");
                            heights[frame.Object] = longest; states[frame.Object] = 2;
                        }
                        frames[--depth] = default;
                        if (depth > 0) frames[depth - 1].Longest = Math.Max(frames[depth - 1].Longest, longest);
                        continue;
                    }
                    if (child.Kind != CopiedPdfKind.Reference)
                    {
                        if (child.Kind is CopiedPdfKind.Array or CopiedPdfKind.Dictionary)
                            Push(child, -1, frame.Depth);
                        continue;
                    }
                    var target = child.Target ?? throw new InvalidOperationException("Unbound copied reference.");
                    if (target.Index < 0 || target.Index >= count || !ReferenceEquals(batch.Objects[target.Index], target))
                        throw new InvalidOperationException("Copied reference crosses its batch.");
                    if (states[target.Index] == 1) throw new PdfException("MalformedInput", "ImportPages", featureId: "PDF-001");
                    if (states[target.Index] == 2) { frame.Longest = Math.Max(frame.Longest, heights[target.Index]); continue; }
                    Push(target.Value, target.Index, checked(frame.Depth + 1));
                }
            }
        }
        finally { frames = []; states = []; heights = []; release(frameStorage + stateStorage); }

        void Push(CopiedPdfValue value, int obj, int referenceDepth)
        {
            charge(1);
            if (referenceDepth > limits.MaxReferenceDepth) throw ImportLimit("MaxReferenceDepth");
            if (depth == frames.Length)
            {
                var capacity = (int)Math.Min(Array.MaxLength, Math.Max(64L, 2L * depth));
                if (capacity <= depth) throw ImportLimit("MaxReferenceDepth");
                var storage = ImportArrayStorage(capacity, 64); reserve(storage); charge(capacity);
                var grown = new CopiedGraphFrame[capacity];
                for (var i = 0; i < depth; i++) { charge(1); grown[i] = frames[i]; }
                frames = grown; release(frameStorage); frameStorage = storage;
            }
            frames[depth++] = new() { Value = value, Object = obj, Depth = referenceDepth };
            if (obj >= 0) states[obj] = 1;
        }
    }
}
