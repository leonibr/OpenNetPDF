namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // The setter/source admission owns validation and packet storage. Save only
    // inventories and emits those exact bytes; it never reparses or normalizes XML.
    private void PrepareXmpStream(PdfContentCompression compression, Action<long> charge, string operation)
    {
        if (xmpPacket is not { } packet) return;
        if (compression == PdfContentCompression.Flate)
        {
            var encoded = EncodeImagePlane(packet, null, charge, operation);
            xmpEncodedBytes = encoded.Bytes; xmpEncodedTrailer = encoded.Trailer;
            return;
        }
        RequireCapacity(options.MaxContentBytesPerStream, packet.Length, "MaxContentBytesPerStream", operation);
        RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, packet.Length, "MaxLifetimeContentBytes", operation);
        for (var at = 0; at < packet.Length;)
        {
            var count = Math.Min(1024, packet.Length - at); charge(count);
            lifetimeContentBytes += count; at += count;
        }
        xmpEncodedBytes = packet.Length; xmpEncodedTrailer = 0;
    }

    private int FormatXmpStreamObject(PdfContentCompression compression, Span<char> buffer)
    {
        var length = AppendLinearizationObjectNumber(buffer, 0, xmpObject);
        length = Append(buffer, length, " 0 obj\n<< /Type /Metadata /Subtype /XML /Length ");
        length = AppendNumber(buffer, length, EncryptedStreamLength(xmpEncodedBytes));
        if (compression == PdfContentCompression.Flate)
            length = Append(buffer, length, " /Filter /FlateDecode");
        return Append(buffer, length, " >>\nstream\n");
    }

    private void PreflightXmpStream(PdfContentCompression compression, Action<long> charge)
    {
        if (xmpPacket is null) return;
        ReservePatternWriter("Save");
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            Span<char> buffer = stackalloc char[256]; charge(buffer.Length);
            xmpObjectBytes = checked(FormatXmpStreamObject(compression, buffer)
                + EncryptedStreamLength(xmpEncodedBytes) + "\nendstream\nendobj\n".Length);
        }
        finally { saveLinearizationDryRun = previousDryRun; liveStorage -= PatternWriterScratch; }
    }

    private void EmitXmpStream(long[] offsets, Func<long> position, TextFragment emit,
        ByteFragment raw, PdfContentCompression compression, Action<long> charge)
    {
        if (xmpPacket is not { } packet) return;
        ReservePatternWriter("Save");
        try
        {
            Span<char> buffer = stackalloc char[256]; charge(buffer.Length);
            offsets[xmpObject] = position();
            emit(buffer[..FormatXmpStreamObject(compression, buffer)]);
            var start = position();
            EncryptedStreamScope? encrypted = null; Exception? primary = null;
            try
            {
                encrypted = BeginEncryptedStream(xmpEncodedBytes, raw);
                ByteFragment output = encrypted is null ? raw : encrypted.Write;
                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = EncodeImagePlane(packet, output, charge, "Save");
                    if (encoded.Bytes != xmpEncodedBytes || encoded.Trailer != xmpEncodedTrailer)
                        throw new InvalidOperationException("XMP compression plan mismatch.");
                }
                else for (var at = 0; at < packet.Length;)
                {
                    var count = Math.Min(1024, packet.Length - at); charge(count);
                    output(packet.AsSpan(at, count)); at += count;
                }
                encrypted?.Complete();
            }
            catch (Exception error) { primary = error; throw; }
            finally { encrypted?.Dispose(primary); }
            if (position() - start != EncryptedStreamLength(xmpEncodedBytes))
                throw new InvalidOperationException("XMP stream inventory mismatch.");
            emit("\nendstream\nendobj\n");
            if (position() - offsets[xmpObject] != xmpObjectBytes)
                throw new InvalidOperationException("XMP object inventory mismatch.");
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private async ValueTask WriteXmpStreamAsync(BlankAsyncWriter writer, long[] offsets,
        PdfContentCompression compression)
    {
        byte[]? packet = null;
        var reserved = false;
        AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            if (xmpPacket is null) return;
            ReservePatternWriter("SaveAsync"); reserved = true;
            packet = xmpPacket;
            writer.ChargeGeometry(256); offsets[xmpObject] = writer.BytesWritten;
            var length = FormatXmpStreamObject(compression, writer.Characters!);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            var start = writer.BytesWritten;
            encrypted = await BeginEncryptedStreamAsync(xmpEncodedBytes, writer).ConfigureAwait(false);
            if (compression == PdfContentCompression.Flate)
            {
                var encoded = await EncodeAsyncImagePlane(writer, packet, encrypted).ConfigureAwait(false);
                if (encoded.Bytes != xmpEncodedBytes || encoded.Trailer != xmpEncodedTrailer)
                    throw new InvalidOperationException("XMP compression plan mismatch.");
            }
            else for (var at = 0; at < packet.Length;)
            {
                var count = Math.Min(1024, packet.Length - at); writer.ChargeGeometry(count);
                packet.AsSpan(at, count).CopyTo(writer.Bytes!);
                if (encrypted is null) await WriteAsyncRawFont(writer, writer.Bytes!, count).ConfigureAwait(false);
                else await encrypted.WriteAsync(writer.Bytes!.AsMemory(0, count)).ConfigureAwait(false); at += count;
            }
            if (encrypted is not null) { await encrypted.CompleteAsync().ConfigureAwait(false); encrypted.Dispose(); encrypted = null; }
            if (writer.BytesWritten - start != EncryptedStreamLength(xmpEncodedBytes))
                throw new InvalidOperationException("XMP stream inventory mismatch.");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            if (writer.BytesWritten - offsets[xmpObject] != xmpObjectBytes)
                throw new InvalidOperationException("XMP object inventory mismatch.");
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { encrypted?.Dispose(primary); }
            finally
            {
                encrypted = null; packet = null; writer = null!; offsets = null!;
                if (reserved) liveStorage -= PatternWriterScratch;
            }
        }
    }
}
