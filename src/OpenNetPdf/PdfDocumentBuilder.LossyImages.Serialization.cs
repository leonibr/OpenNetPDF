namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int FormatLossyImageObject(SavedImage saved, LossyImageReplacement replacement, Span<char> buffer)
        => FormatPngObject(saved with { Compressed = true, ColorLength = replacement.Bytes.LongLength }, false, buffer, replacement);

    private void EmitLossyImageObject(SavedImage saved, LossyImageReplacement replacement, long[]? offsets,
        Func<long> position, TextFragment emit, ByteFragment raw, Action<long> charge, string operation)
    {
        if (replacement.Bytes.LongLength > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", operation);
        charge(2048); Span<char> header = stackalloc char[1024];
        if (offsets is not null) offsets[saved.Object] = position();
        emit(header[..FormatLossyImageObject(saved, replacement, header)]);
        EncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            encrypted = BeginEncryptedStream(replacement.Bytes.LongLength, raw);
            for (int at = 0; at < replacement.Bytes.Length; at += 1024)
            {
                int count = Math.Min(1024, replacement.Bytes.Length - at); charge(count);
                if (encrypted is null) raw(replacement.Bytes.AsSpan(at, count)); else encrypted.Write(replacement.Bytes.AsSpan(at, count));
            }
            encrypted?.Complete();
        }
        catch (Exception error) { primary = error; throw; }
        finally { encrypted?.Dispose(primary); }
        emit("\nendstream\nendobj\n");
    }

    private async ValueTask WriteLossyImageObjectAsync(BlankAsyncWriter writer, SavedImage saved,
        LossyImageReplacement replacement, long[] offsets)
    {
        writer.ChargeGeometry(2048); offsets[saved.Object] = writer.BytesWritten;
        int length = FormatLossyImageObject(saved, replacement, writer.Characters!);
        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            encrypted = await BeginEncryptedStreamAsync(replacement.Bytes.LongLength, writer).ConfigureAwait(false);
            for (int at = 0; at < replacement.Bytes.Length; at += 1024)
            {
                int count = Math.Min(1024, replacement.Bytes.Length - at); writer.ChargeGeometry(count);
                var bytes = replacement.Bytes.AsMemory(at, count);
                // This guarded raw writer accepts memory slices and performs the
                // same output/lifetime checks; it does not itself encrypt bytes.
                if (encrypted is null) await WriteEncryptedCiphertextAsync(writer, bytes).ConfigureAwait(false);
                else await encrypted.WriteAsync(bytes).ConfigureAwait(false);
            }
            if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally { encrypted?.Dispose(primary); }
        await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
    }
}
