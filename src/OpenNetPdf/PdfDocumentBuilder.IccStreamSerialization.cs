namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Inventory calls these helpers once per representative stream, independently
    // of the number of indirect ICCBased arrays that reference that stream.
    private void PrepareIccStream(ColorSpaceDefinition item, PdfContentCompression compression,
        Action<long> charge, string operation)
    {
        var profile = item.Profile!;
        if (compression == PdfContentCompression.Flate)
        {
            var encoded = EncodeImagePlane(profile.Bytes.AsMemory(0, profile.Length), null, charge, operation);
            item.IccEncodedBytes = encoded.Bytes; item.IccEncodedTrailer = encoded.Trailer;
            return;
        }
        RequireCapacity(options.MaxContentBytesPerStream, profile.Length, "MaxContentBytesPerStream", operation);
        RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes, profile.Length, "MaxLifetimeContentBytes", operation);
        for (var at = 0; at < profile.Length;)
        {
            var count = Math.Min(1024, profile.Length - at); charge(count);
            lifetimeContentBytes += count; at += count;
        }
        item.IccEncodedBytes = profile.Length; item.IccEncodedTrailer = 0;
    }

    private int FormatIccStreamObject(ColorSpaceDefinition item,
        PdfContentCompression compression, Span<char> buffer, long? origin = null)
    {
        var length = FormatColorPatternObject(buffer, 0, item.IccStreamObject, origin);
        length = Append(buffer, length, " 0 obj\n<< /N ");
        length = AppendNumber(buffer, length, item.Components);
        if (!SameColorAlternate(null, item.Alternate, item.Components))
        {
            length = Append(buffer, length, " /Alternate ");
            length = FormatColorPatternSpace(item.Alternate!, buffer, length, origin);
        }
        length = Append(buffer, length, " /Length ");
        length = AppendNumber(buffer, length, EncryptedStreamLength(item.IccEncodedBytes));
        if (compression == PdfContentCompression.Flate)
            length = Append(buffer, length, " /Filter /FlateDecode");
        return Append(buffer, length, " >>\nstream\n");
    }

    private void PreflightIccStream(ColorSpaceDefinition item,
        PdfContentCompression compression, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[256]; charge(buffer.Length);
        item.IccObjectBytes = checked(FormatIccStreamObject(item, compression, buffer)
            + EncryptedStreamLength(item.IccEncodedBytes) + "\nendstream\nendobj\n".Length);
    }

    private void EmitIccStream(ColorSpaceDefinition item, long[] offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, PdfContentCompression compression, Action<long> charge)
    {
        Span<char> buffer = stackalloc char[256]; charge(buffer.Length);
        offsets[item.IccStreamObject] = position();
        emit(buffer[..FormatIccStreamObject(item, compression, buffer, position())]);
        var start = position(); var profile = item.Profile!;
        EncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            encrypted = BeginEncryptedStream(item.IccEncodedBytes, raw);
            ByteFragment output = encrypted is null ? raw : encrypted.Write;
            if (compression == PdfContentCompression.Flate)
            {
                var encoded = EncodeImagePlane(profile.Bytes.AsMemory(0, profile.Length), output, charge, "Save");
                if (encoded.Bytes != item.IccEncodedBytes || encoded.Trailer != item.IccEncodedTrailer)
                    throw new InvalidOperationException("ICC compression plan mismatch.");
            }
            else for (var at = 0; at < profile.Length;)
            {
                var count = Math.Min(1024, profile.Length - at); charge(count);
                output(profile.Bytes.AsSpan(at, count)); at += count;
            }
            encrypted?.Complete();
        }
        catch (Exception error) { primary = error; throw; }
        finally { encrypted?.Dispose(primary); }
        if (position() - start != EncryptedStreamLength(item.IccEncodedBytes))
            throw new InvalidOperationException("ICC stream inventory mismatch.");
        emit("\nendstream\nendobj\n");
        if (position() - offsets[item.IccStreamObject] != item.IccObjectBytes)
            throw new InvalidOperationException("ICC object inventory mismatch.");
    }

    private async ValueTask WriteIccStreamAsync(ColorSpaceDefinition item, BlankAsyncWriter writer,
        long[] offsets, PdfContentCompression compression)
    {
        AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            writer.ChargeGeometry(256); offsets[item.IccStreamObject] = writer.BytesWritten;
            var length = FormatIccStreamObject(item, compression, writer.Characters!, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            var start = writer.BytesWritten;
            encrypted = await BeginEncryptedStreamAsync(item.IccEncodedBytes, writer).ConfigureAwait(false);
            if (compression == PdfContentCompression.Flate)
            {
                var encoded = await EncodeAsyncImagePlane(writer,
                    item.Profile!.Bytes.AsMemory(0, item.Profile.Length), encrypted).ConfigureAwait(false);
                if (encoded.Bytes != item.IccEncodedBytes || encoded.Trailer != item.IccEncodedTrailer)
                    throw new InvalidOperationException("ICC compression plan mismatch.");
            }
            else for (var at = 0; at < item.Profile!.Length;)
            {
                var count = Math.Min(1024, item.Profile.Length - at); writer.ChargeGeometry(count);
                item.Profile.Bytes.AsSpan(at, count).CopyTo(writer.Bytes!);
                if (encrypted is null) await WriteAsyncRawFont(writer, writer.Bytes!, count).ConfigureAwait(false);
                else await encrypted.WriteAsync(writer.Bytes!.AsMemory(0, count)).ConfigureAwait(false); at += count;
            }
            if (encrypted is not null) { await encrypted.CompleteAsync().ConfigureAwait(false); encrypted.Dispose(); encrypted = null; }
            if (writer.BytesWritten - start != EncryptedStreamLength(item.IccEncodedBytes))
                throw new InvalidOperationException("ICC stream inventory mismatch.");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            if (writer.BytesWritten - offsets[item.IccStreamObject] != item.IccObjectBytes)
                throw new InvalidOperationException("ICC object inventory mismatch.");
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { encrypted?.Dispose(primary); } finally { encrypted = null; item = null!; writer = null!; offsets = null!; } }
    }
}
