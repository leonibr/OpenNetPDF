namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private bool SameLossyFinalImages(OptimizationPlan plan, SavedImage first, SavedImage second)
    {
        using var a = Capture(first); using var b = Capture(second);
        return plan.Bytes(a.Bytes, b.Bytes);

        OptimizationBytes Capture(SavedImage saved)
        {
            plan.Reserve(512); plan.Work(128);
            bool previous = plan.Capturing; plan.Capturing = true;
            try
            {
                saved = saved with { Object = 1 };
                long length = 0;
                EmitImageObject(saved, null, () => length, CountText, CountRaw, plan.Work, plan.Operation);
                if (length > Array.MaxLength) throw plan.Limit("MaxOptimizationAccountedStorageBytes");
                var captured = new OptimizationBytes(plan, checked((int)length));
                try
                {
                    int at = 0; long position = 0;
                    // Non-null offsets select the real compressed payload path.
                    var offsets = new long[3];
                    EmitImageObject(saved, offsets, () => position, Text, Raw, plan.Work, plan.Operation);
                    if (at != captured.Bytes.Length) throw new InvalidOperationException("A final image body changed during comparison.");
                    return captured;
                    void Text(ReadOnlySpan<char> text)
                    {
                        for (int offset = 0; offset < text.Length; offset += 1024)
                        {
                            int count = Math.Min(1024, text.Length - offset); plan.Work(count);
                            if (count > captured.Bytes.Length - at) throw new InvalidOperationException("A final image body grew during comparison.");
                            for (int i = 0; i < count; i++)
                            {
                                char value = text[offset + i]; if (value > 255) throw new InvalidOperationException("An image header contains a non-byte character.");
                                captured.Bytes[at++] = (byte)value;
                            }
                            position += count;
                        }
                    }
                    void Raw(ReadOnlySpan<byte> bytes)
                    {
                        for (int offset = 0; offset < bytes.Length; offset += 1024)
                        {
                            int count = Math.Min(1024, bytes.Length - offset); plan.Work(count);
                            if (count > captured.Bytes.Length - at) throw new InvalidOperationException("A final image body grew during comparison.");
                            bytes.Slice(offset, count).CopyTo(captured.Bytes.AsSpan(at, count)); at += count; position += count;
                        }
                    }
                }
                catch { captured.Dispose(); throw; }
                void CountText(ReadOnlySpan<char> text) { plan.Work(text.Length); length = checked(length + text.Length); }
                void CountRaw(ReadOnlySpan<byte> bytes) { plan.Work(bytes.Length); length = checked(length + bytes.Length); }
            }
            finally { plan.Capturing = previous; plan.Release(512); }
        }
    }
}
