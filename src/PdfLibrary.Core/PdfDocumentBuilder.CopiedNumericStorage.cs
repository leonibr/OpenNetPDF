namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static long CopiedNumericStorage(CopiedPdfValue root, RemovalFrame[] frames, Action<long> charge)
    {
        long bytes = 0; var depth = 1; frames[0] = new() { Value = root };
        try
        {
            while (depth != 0)
            {
                charge(1); ref var frame = ref frames[depth - 1]; var value = frame.Value;
                if (frame.Next == 0 && value.Kind == CopiedPdfKind.Number && value.Bytes.Length != 0)
                    bytes = checked(bytes + ImportArrayStorage(value.Bytes.Length, 1));
                CopiedPdfValue? child = value.Kind switch
                {
                    CopiedPdfKind.Array => frame.Next < value.Items.Length ? value.Items[frame.Next++] : null,
                    CopiedPdfKind.Dictionary => frame.Next < value.Entries.Length ? value.Entries[frame.Next++].Value : null,
                    _ => null
                };
                if (child is null) { frames[--depth] = default; continue; }
                if (depth == frames.Length) throw new InvalidOperationException("Copied numeric depth exceeds its admitted profile.");
                frames[depth++] = new() { Value = child };
            }
            return bytes;
        }
        finally { if (depth != 0) Array.Clear(frames, 0, depth); }
    }
}
