using System.Security.Cryptography;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfEncryptionContext? saveEncryption = null;
    private bool saveEncryptionCounting = false;
    // Optimization equality and ordinary resource preparation consume plaintext.
    // The save integrator enables typed output counting/emission explicitly.
    private bool saveEncryptionPlaintext = true;
    private int saveEncryptionStreamDepth = 0;
    private const long EncryptionStringScratch = 4096;

    private bool TryEmitEncryptedText(string text, bool ascii, TextFragment emit, Action<long> charge)
    {
        if (saveEncryptionPlaintext || saveEncryptionStreamDepth != 0 || OptimizationPlaintextComparison || saveEncryption is not { } security) return false;
        long length = ascii ? text.Length : checked(2L + 2L * text.Length);
        if (saveEncryptionCounting) { EmitEncryptedStringCount(security, length, emit); return true; }
        security.Work(2304); security.Reserve(EncryptionStringScratch);
        byte[]? input = null; PdfEncryptionCipher? cipher = null; Exception? primary = null;
        try
        {
            input = new byte[1024]; cipher = PdfEncryptionCipher.Create(security, length, false);
            emit("<"); EmitEncryptedHex(cipher.InitializationVector.Span, emit, security);
            int offset = 0; bool first = true;
            do
            {
                int count = EncodeEncryptionTextChunk(text, ascii, ref offset, first, input, security);
                first = false;
                if (count != 0) EmitEncryptedHex(cipher.Append(input.AsSpan(0, count)).Span, emit, security);
            } while (offset < text.Length);
            EmitEncryptedHex(cipher.Finish().Span, emit, security); emit(">");
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { cipher?.Dispose(primary); }
            finally { if (input is not null) CryptographicOperations.ZeroMemory(input); security.Release(EncryptionStringScratch); }
        }
    }

    private bool TryEmitEncryptedBytes(ReadOnlySpan<byte> bytes, TextFragment emit, Action<long> charge)
    {
        if (saveEncryptionPlaintext || saveEncryptionStreamDepth != 0 || OptimizationPlaintextComparison || saveEncryption is not { } security) return false;
        if (saveEncryptionCounting) { EmitEncryptedStringCount(security, bytes.Length, emit); return true; }
        security.Work(1024); security.Reserve(EncryptionStringScratch);
        PdfEncryptionCipher? cipher = null; Exception? primary = null;
        try
        {
            cipher = PdfEncryptionCipher.Create(security, bytes.Length, false);
            emit("<"); EmitEncryptedHex(cipher.InitializationVector.Span, emit, security);
            for (int at = 0; at < bytes.Length;)
            {
                int count = Math.Min(1024, bytes.Length - at);
                EmitEncryptedHex(cipher.Append(bytes.Slice(at, count)).Span, emit, security); at += count;
            }
            EmitEncryptedHex(cipher.Finish().Span, emit, security); emit(">");
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { cipher?.Dispose(primary); } finally { security.Release(EncryptionStringScratch); } }
    }

    private async ValueTask<bool> TryWriteEncryptedTextAsync(string text, bool ascii, BlankAsyncWriter writer)
    {
        if (saveEncryptionPlaintext || saveEncryptionStreamDepth != 0 || OptimizationPlaintextComparison || saveEncryption is not { } security) return false;
        if (saveEncryptionCounting) throw new InvalidOperationException("Counting cannot write to an async destination.");
        long length = ascii ? text.Length : checked(2L + 2L * text.Length);
        security.Work(2304); security.Reserve(EncryptionStringScratch);
        byte[]? input = null; PdfEncryptionCipher? cipher = null; Exception? primary = null;
        try
        {
            input = new byte[1024]; cipher = PdfEncryptionCipher.Create(security, length, false);
            await WriteAsyncLiteral(writer, "<").ConfigureAwait(false);
            await WriteEncryptedHexAsync(cipher.InitializationVector, writer, security).ConfigureAwait(false);
            int offset = 0; bool first = true;
            do
            {
                int count = EncodeEncryptionTextChunk(text, ascii, ref offset, first, input, security);
                first = false;
                if (count != 0)
                    await WriteEncryptedHexAsync(cipher.Append(input.AsSpan(0, count)), writer, security).ConfigureAwait(false);
            } while (offset < text.Length);
            await WriteEncryptedHexAsync(cipher.Finish(), writer, security).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, ">").ConfigureAwait(false);
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { cipher?.Dispose(primary); }
            finally { if (input is not null) CryptographicOperations.ZeroMemory(input); security.Release(EncryptionStringScratch); }
        }
    }

    private async ValueTask<bool> TryWriteEncryptedBytesAsync(ReadOnlyMemory<byte> bytes, BlankAsyncWriter writer)
    {
        if (saveEncryptionPlaintext || saveEncryptionStreamDepth != 0 || OptimizationPlaintextComparison || saveEncryption is not { } security) return false;
        if (saveEncryptionCounting) throw new InvalidOperationException("Counting cannot write to an async destination.");
        security.Work(1024); security.Reserve(EncryptionStringScratch);
        PdfEncryptionCipher? cipher = null; Exception? primary = null;
        try
        {
            cipher = PdfEncryptionCipher.Create(security, bytes.Length, false);
            await WriteAsyncLiteral(writer, "<").ConfigureAwait(false);
            await WriteEncryptedHexAsync(cipher.InitializationVector, writer, security).ConfigureAwait(false);
            for (int at = 0; at < bytes.Length;)
            {
                int count = Math.Min(1024, bytes.Length - at);
                await WriteEncryptedHexAsync(cipher.Append(bytes.Span.Slice(at, count)), writer, security).ConfigureAwait(false);
                at += count;
            }
            await WriteEncryptedHexAsync(cipher.Finish(), writer, security).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, ">").ConfigureAwait(false);
            return true;
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { cipher?.Dispose(primary); } finally { security.Release(EncryptionStringScratch); } }
    }

    private static int EncodeEncryptionTextChunk(string text, bool ascii, ref int offset, bool first,
        Span<byte> destination, PdfEncryptionContext security)
    {
        security.Work(1024); int written = 0;
        if (first && !ascii) { destination[written++] = 0xFE; destination[written++] = 0xFF; }
        int width = ascii ? 1 : 2;
        while (offset < text.Length && destination.Length - written >= width)
        {
            char value = text[offset++];
            if (ascii && value > 127) throw new InvalidOperationException("String was not admitted as ASCII.");
            if (!ascii) destination[written++] = (byte)(value >> 8);
            destination[written++] = (byte)value;
        }
        return written;
    }

    private static void EmitEncryptedStringCount(PdfEncryptionContext security, long plaintext, TextFragment emit)
    {
        long count = checked(2 + 2 * security.MeasureValue(plaintext, false));
        security.Work(1024);
        Span<char> scratch = stackalloc char[512]; scratch.Fill('0');
        while (count != 0)
        {
            int length = (int)Math.Min(scratch.Length, count); security.Work(length); emit(scratch[..length]); count -= length;
        }
    }

    private static void EmitEncryptedHex(ReadOnlySpan<byte> bytes, TextFragment emit, PdfEncryptionContext security)
    {
        Span<char> characters = stackalloc char[512];
        while (!bytes.IsEmpty)
        {
            int count = Math.Min(256, bytes.Length); security.Work(2L * count);
            int written = FormatEncryptionHex(bytes[..count], characters); emit(characters[..written]); bytes = bytes[count..];
        }
    }

    private static async ValueTask WriteEncryptedHexAsync(ReadOnlyMemory<byte> bytes, BlankAsyncWriter writer, PdfEncryptionContext security)
    {
        for (int at = 0; at < bytes.Length;)
        {
            int count = Math.Min(Math.Min(128, writer.Characters!.Length / 2), bytes.Length - at);
            if (count == 0) throw new InvalidOperationException("Encrypted string output workspace is missing.");
            security.Work(2L * count);
            int written = FormatEncryptionHex(bytes.Span.Slice(at, count), writer.Characters);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, written))).ConfigureAwait(false);
            at += count;
        }
    }

    private static int FormatEncryptionHex(ReadOnlySpan<byte> bytes, Span<char> destination)
    {
        const string hex = "0123456789ABCDEF"; int at = 0;
        foreach (byte value in bytes) { destination[at++] = hex[value >> 4]; destination[at++] = hex[value & 15]; }
        return at;
    }
}
