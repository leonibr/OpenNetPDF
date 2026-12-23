namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // References are inventoried by the removal plan's actual object array;
    // this traversal only visits each retained direct tree.
    private static (long Nodes, long TextBytes) CountRetainedOptionalInline(
        Page[] candidate, RemovedBatchPlan? batches, Action<long> charge,
        Action<long> reserve, Action<long> release)
    {
        long workspace = ImportArrayStorage(CopiedEmitFrameCapacity, 16);
        reserve(workspace);
        RemovalFrame[]? frames = null;
        CopiedPdfValue[]? seen = null;
        int count = 0;
        long nodes = 0, text = 0;
        try
        {
            frames = new RemovalFrame[CopiedEmitFrameCapacity];
            foreach (var page in candidate)
            { charge(1); if (page.Copied is { } copied) Visit(copied.Resources); }
            for (var plan = batches; plan is not null; plan = plan.Next)
            {
                charge(1); if (!plan.Keep) continue;
                foreach (var obj in plan.Objects) { charge(1); Visit(obj.Value); }
            }
            return (nodes, text);
        }
        finally
        {
            if (frames is not null) Array.Clear(frames);
            if (seen is not null) Array.Clear(seen);
            frames = null; seen = null; release(workspace);
        }

        void Visit(CopiedPdfValue root)
        {
            int depth = 1; frames![0] = new() { Value = root };
            try
            {
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                    if (frame.Next == 0 && (value.OptionalInlineNodes != 0 || value.OptionalInlineTextBytes != 0))
                    {
                        bool known = false;
                        for (int i = 0; i < count; i++)
                        { charge(1); if (ReferenceEquals(seen![i], value)) { known = true; break; } }
                        if (!known)
                        {
                            if (seen is null || count == seen.Length)
                            {
                                int capacity = seen is null ? 4 : checked(seen.Length * 2);
                                long held = ImportArrayStorage(capacity, IntPtr.Size);
                                reserve(held); workspace = checked(workspace + held);
                                var grown = new CopiedPdfValue[capacity];
                                for (int i = 0; i < count; i++) { charge(1); grown[i] = seen![i]; }
                                long previous = seen is null ? 0 : ImportArrayStorage(seen.Length, IntPtr.Size);
                                if (seen is not null) Array.Clear(seen);
                                seen = grown;
                                if (previous != 0) { workspace -= previous; release(previous); }
                            }
                            seen[count++] = value;
                            nodes = checked(nodes + value.OptionalInlineNodes);
                            text = checked(text + value.OptionalInlineTextBytes);
                        }
                    }
                    CopiedPdfValue? child = value.Kind switch
                    {
                        CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                        CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                        _ => null
                    };
                    if (child is null) { frames[--depth] = default; continue; }
                    if (depth == frames.Length) throw new InvalidOperationException("Copied direct depth exceeds its admitted profile.");
                    frames[depth++] = new() { Value = child };
                }
            }
            finally { if (depth != 0) Array.Clear(frames!, 0, depth); }
        }
    }
}
