using System.Runtime.CompilerServices;

namespace PdfLibrary;

// Conservative equality of admitted closed values. References are identity
// leaves; no indirect object, stream, or arbitrary extension graph is followed.
internal static class OptionalContentMetadataEquality
{
    private struct Frame
    {
        internal CopiedPdfValue? Left, Right;
        internal int Next;
        internal bool Entered;
    }

    internal static bool Same(CopiedPdfValue left, CopiedPdfValue right,
        Action<long> work, Action<long> signedStorage, Action checkpoint, int depthLimit)
    {
        if (depthLimit <= 0) return false;
        if (depthLimit > System.Array.MaxLength) return false;
        long storage = checked((64L + (long)depthLimit * Unsafe.SizeOf<Frame>() + 7) & ~7L);
        Frame[]? frames = null; bool reserved = false;
        try
        {
            checkpoint(); signedStorage(storage); reserved = true;
            // Initialization and the nonthrowing finally clear are both paid.
            Step(2L * depthLimit); frames = new Frame[depthLimit];
            frames[0] = new() { Left = left, Right = right }; int depth = 1;
            while (depth != 0)
            {
                Step(); ref var frame = ref frames[depth - 1];
                var a = frame.Left!; var b = frame.Right!;
                if (!frame.Entered)
                {
                    frame.Entered = true;
                    if (a.Kind != b.Kind) return false;
                    switch (a.Kind)
                    {
                        case CopiedPdfKind.Null: frames[--depth] = default; continue;
                        case CopiedPdfKind.Boolean:
                            if (a.Integer != b.Integer) return false;
                            frames[--depth] = default; continue;
                        case CopiedPdfKind.Number:
                            if (!Number(a, b)) return false;
                            frames[--depth] = default; continue;
                        case CopiedPdfKind.Name: case CopiedPdfKind.String:
                            if (!Bytes(a.Bytes, b.Bytes)) return false;
                            frames[--depth] = default; continue;
                        case CopiedPdfKind.Reference:
                            if (a.Target is null || !ReferenceEquals(a.Target, b.Target)) return false;
                            frames[--depth] = default; continue;
                        case CopiedPdfKind.Array:
                            if (a.Items.Length != b.Items.Length) return false;
                            break;
                        case CopiedPdfKind.Dictionary:
                            if (a.Entries.Length != b.Entries.Length) return false;
                            break;
                        default: return false;
                    }
                }
                int count = a.Kind == CopiedPdfKind.Array ? a.Items.Length : a.Entries.Length;
                if (frame.Next == count) { frames[--depth] = default; continue; }
                if (depth == frames.Length) return false;
                CopiedPdfValue childA; CopiedPdfValue? childB = null;
                if (a.Kind == CopiedPdfKind.Array)
                {
                    childA = a.Items[frame.Next]; childB = b.Items[frame.Next++];
                }
                else
                {
                    var entry = a.Entries[frame.Next++]; childA = entry.Value;
                    // Admitted dictionary byte keys are unique. A paid search
                    // avoids a hash policy and preserves independence of order.
                    for (var i = 0; i < b.Entries.Length; i++)
                    {
                        Step(); if (!Bytes(entry.Name, b.Entries[i].Name)) continue;
                        childB = b.Entries[i].Value; break;
                    }
                    if (childB is null) return false;
                }
                frames[depth++] = new() { Left = childA, Right = childB };
            }
            checkpoint(); return true;
        }
        finally
        {
            if (frames is not null) System.Array.Clear(frames);
            frames = null;
            if (reserved) signedStorage(-storage);
        }

        void Step(long count = 1)
        {
            while (count > 0)
            {
                int part = (int)Math.Min(512, count); checkpoint(); work(part); count -= part;
            }
        }
        bool Bytes(byte[] a, byte[] b)
        {
            Step(); if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length;)
            {
                int count = Math.Min(512, a.Length - i); Step(count);
                if (!a.AsSpan(i, count).SequenceEqual(b.AsSpan(i, count))) return false;
                i += count;
            }
            return true;
        }
        bool Number(CopiedPdfValue a, CopiedPdfValue b)
        {
            Step(); if (a.Integer.HasValue != b.Integer.HasValue) return false;
            // Raw admitted decimal spelling takes precedence in serialization.
            // Different spellings remain unproven rather than being rounded
            // through binary floating point into a false equality.
            if (a.Bytes.Length != 0 || b.Bytes.Length != 0) return Bytes(a.Bytes, b.Bytes);
            if (a.Integer is { } integer) return integer == b.Integer;
            return double.IsFinite(a.Real) && double.IsFinite(b.Real)
                && BitConverter.DoubleToInt64Bits(a.Real) == BitConverter.DoubleToInt64Bits(b.Real);
        }
    }
}
