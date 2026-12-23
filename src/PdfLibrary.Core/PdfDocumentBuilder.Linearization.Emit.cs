using System.Globalization;
using System.Security.Cryptography;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static int LinearizationRow(Span<byte> bytes, long offset, bool free = false)
    {
        Span<char> text = stackalloc char[32];
        int length = AppendNumber(text, 0, offset, "D10");
        length = Append(text, length, free ? " 65535 f \n" : " 00000 n \n");
        for (int i = 0; i < length; i++) bytes[i] = (byte)text[i];
        return length;
    }
    private static int LinearizationSlot(LinearizationCapture capture, LinearizationNumberSlot slot, Span<byte> output)
    {
        if (slot.Optional && slot.Target == 0) { output[..15].Fill(32); return 15; }
        int number = capture.Require(slot.Target).Number;
        Span<char> digits = stackalloc char[10];
        if (!number.TryFormat(digits, out int written, "D10", CultureInfo.InvariantCulture) || written != 10)
            throw new InvalidOperationException("A frozen typed number exceeds its slot.");
        for (int i = 0; i < 10; i++) output[i] = (byte)digits[i];
        if (!slot.Optional) return 10;
        output[10] = 32; output[11] = (byte)'0'; output[12] = 32; output[13] = (byte)'R'; output[14] = 32;
        return 15;
    }

    private static void EmitLinearizedDocument(LinearizationLayout layout, ByteFragment output)
    {
        var capture = layout.Capture; var budget = capture.Budget;
        budget.Reserve(1088, wipe: true);
        byte[]? scratch = null;
        try
        {
            scratch = new byte[1024];
            Literal(LinearizationLayout.Header); Literal(layout.Parameter); Literal(layout.FrontHeader);
            Row(LinearizationLayout.Header.Length);
            for (int i = layout.LowCount; i < layout.Numbers.Length; i++) Row(layout.Numbers[i].OutputOffset);
            Row(layout.HintOffset); Literal(layout.FrontTrailer);
            for (int i = layout.LowCount; i < layout.Numbers.Length; i++) Object(layout.Numbers[i]);
            Literal(layout.HintHeader); Bytes(layout.HintPayload.Span); Literal("\nendstream\nendobj\n");
            for (int i = 0; i < layout.LowCount; i++) Object(layout.Numbers[i]);
            Literal(layout.MainHeader); Row(0, free: true);
            for (int i = 0; i < layout.LowCount; i++) Row(layout.Numbers[i].OutputOffset);
            Literal(layout.MainTrailer);
        }
        finally { if (scratch is not null) CryptographicOperations.ZeroMemory(scratch); budget.Release(1088); }

        void Literal(string text)
        {
            // Latin-1 preserves the required binary header marker; all other
            // frozen syntax is ASCII. Never route this through replacement ASCII.
            int at = 0;
            Span<byte> chunk = stackalloc byte[1024];
            while (at < text.Length)
            {
                int count = Math.Min(1024, text.Length - at); budget.Work(count);
                for (int i = 0; i < count; i++) chunk[i] = checked((byte)text[at + i]);
                output(chunk[..count]); at += count;
            }
        }
        void Row(long offset, bool free = false)
        {
            Span<byte> row = stackalloc byte[32]; budget.Work(20);
            output(row[..LinearizationRow(row, offset, free)]);
        }
        void Bytes(ReadOnlySpan<byte> bytes)
        {
            while (!bytes.IsEmpty)
            { int count = Math.Min(1024, bytes.Length); budget.Work(count); output(bytes[..count]); bytes = bytes[count..]; }
        }
        void Range(long start, long length)
        {
            capture.Spool.Position = start;
            while (length != 0)
            {
                int count = (int)Math.Min(1024, length);
                // A local copy buffer belongs to this helper; registered source
                // arrays and the private spool never escape through the sink.
                int read = capture.Spool.Read(scratch.AsSpan(0, count));
                if (read != count) throw new IOException("Staged object ended before its frozen extent.");
                output(scratch.AsSpan(0, read)); length -= read;
            }
        }
        void Object(LinearizationObject node)
        {
            budget.Work(1); long at = node.Offset;
            Span<byte> number = stackalloc byte[16];
            for (var slot = node.Slots; slot is not null; slot = slot.Next)
            {
                budget.Work(1); Range(at, slot.Offset - at);
                output(number[..LinearizationSlot(capture, slot, number)]); at = slot.Offset + slot.Width;
            }
            Range(at, node.Offset + node.Length - at);
        }
    }

    private async ValueTask WriteLinearizedDocumentAsync(LinearizationLayout layout, BlankAsyncWriter writer, byte[] scratch)
    {
        if (scratch.Length < 32) throw new InvalidOperationException("Missing linearization copy workspace.");
        var capture = layout.Capture; var budget = capture.Budget;
        budget.Work(scratch.Length);
        try
        {
            await Literal(LinearizationLayout.Header).ConfigureAwait(false);
            await Literal(layout.Parameter).ConfigureAwait(false); await Literal(layout.FrontHeader).ConfigureAwait(false);
            await Row(LinearizationLayout.Header.Length).ConfigureAwait(false);
            for (int i = layout.LowCount; i < layout.Numbers.Length; i++) await Row(layout.Numbers[i].OutputOffset).ConfigureAwait(false);
            await Row(layout.HintOffset).ConfigureAwait(false); await Literal(layout.FrontTrailer).ConfigureAwait(false);
            for (int i = layout.LowCount; i < layout.Numbers.Length; i++) await Object(layout.Numbers[i]).ConfigureAwait(false);
            await Literal(layout.HintHeader).ConfigureAwait(false);
            for (int at = 0; at < layout.HintPayload.Length;)
            {
                int count = Math.Min(Math.Min(1024, scratch.Length), layout.HintPayload.Length - at); budget.Work(count);
                layout.HintPayload.Span.Slice(at, count).CopyTo(scratch);
                await WriteLinearizationRawAsync(writer, scratch, count).ConfigureAwait(false); at += count;
            }
            await Literal("\nendstream\nendobj\n").ConfigureAwait(false);
            for (int i = 0; i < layout.LowCount; i++) await Object(layout.Numbers[i]).ConfigureAwait(false);
            await Literal(layout.MainHeader).ConfigureAwait(false); await Row(0, free: true).ConfigureAwait(false);
            for (int i = 0; i < layout.LowCount; i++) await Row(layout.Numbers[i].OutputOffset).ConfigureAwait(false);
            await Literal(layout.MainTrailer).ConfigureAwait(false);
        }
        finally { CryptographicOperations.ZeroMemory(scratch); }

        async ValueTask Literal(string text)
        {
            int at = 0;
            while (at < text.Length)
            {
                int count = Math.Min(Math.Min(1024, scratch.Length), text.Length - at); budget.Work(count);
                for (int i = 0; i < count; i++) scratch[i] = checked((byte)text[at + i]);
                await WriteLinearizationRawAsync(writer, scratch, count).ConfigureAwait(false); at += count;
            }
        }
        async ValueTask Row(long offset, bool free = false)
        {
            budget.Work(20); int count = LinearizationRow(scratch, offset, free);
            await WriteLinearizationRawAsync(writer, scratch, count).ConfigureAwait(false);
        }
        async ValueTask Range(long start, long length)
        {
            capture.Spool.Position = start;
            while (length != 0)
            {
                int count = (int)Math.Min(Math.Min(1024, scratch.Length), length);
                int read = await capture.Spool.ReadAsync(scratch.AsMemory(0, count), budget.Token).ConfigureAwait(false);
                if (read != count) throw new IOException("Staged object ended before its frozen extent.");
                await WriteLinearizationRawAsync(writer, scratch, read).ConfigureAwait(false); length -= read;
            }
        }
        async ValueTask Object(LinearizationObject node)
        {
            budget.Work(1); long at = node.Offset;
            for (var slot = node.Slots; slot is not null; slot = slot.Next)
            {
                budget.Work(1); await Range(at, slot.Offset - at).ConfigureAwait(false);
                int count = LinearizationSlot(capture, slot, scratch);
                await WriteLinearizationRawAsync(writer, scratch, count).ConfigureAwait(false); at = slot.Offset + slot.Width;
            }
            await Range(at, node.Offset + node.Length - at).ConfigureAwait(false);
        }
    }
    private static async ValueTask WriteLinearizationRawAsync(BlankAsyncWriter writer, byte[] bytes, int count)
    {
        // Staged payload production already paid the content lifetime allowance.
        // This is output copying, just like the sync RawCompressedImage sink.
        writer.Check(); RequireCapacity(writer.OutputLimit - writer.BytesWritten, count, "MaxOutputBytes", "SaveAsync");
        writer.ChargeGeometry(count);
        await writer.Destination!.WriteAsync(bytes.AsMemory(0, count), writer.Token).ConfigureAwait(false);
        writer.BytesWritten = checked(writer.BytesWritten + count); writer.Check();
    }
}
