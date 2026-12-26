namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private const long PatternWriterScratch = 16_384;

    private void ReservePatternWriter(string operation)
    { RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, PatternWriterScratch, "MaxAccountedStorageBytes", operation); liveStorage += PatternWriterScratch; }

    private void PreflightPatternObjects(SavedFont[]? fonts, SavedImage[]? images, PdfContentCompression compression, Action<long> charge, string operation)
    {
        if (colorSpaces is null && iccProfiles is null && xmpPacket is null
            && patternFunctions is null && patternShadings is null && patterns is null) return;
        ReservePatternWriter(operation);
        try
        {
            PreflightColorObjects(compression, charge);
            PreflightXmpStream(compression, charge);
            for (var f = patternFunctions; f is not null; f = f.Next)
            {
                charge(1); if (!f.Used) continue; long bytes = 0;
                EmitPatternTokens(FunctionHeader(f, compression), Count, charge);
                if (f.Type is 0 or 4) bytes = checked(bytes + EncryptedStreamLength(f.EncodedBytes) + "\nendstream\nendobj\n".Length);
                f.ObjectBytes = bytes;
                void Count(ReadOnlySpan<char> part) { charge(part.Length); bytes = checked(bytes + part.Length); }
            }
            for (var s = patternShadings; s is not null; s = s.Next)
            {
                charge(1); if (!s.Used) continue; long bytes = 0;
                EmitPatternTokens(ShadingHeader(s, compression), Count, charge);
                if (s.Type >= 4) bytes = checked(bytes + EncryptedStreamLength(s.EncodedBytes) + "\nendstream\nendobj\n".Length);
                s.ObjectBytes = bytes;
                void Count(ReadOnlySpan<char> part) { charge(part.Length); bytes = checked(bytes + part.Length); }
            }
            for (var p = patterns; p is not null; p = p.Next)
            {
                charge(1); if (!p.Used) continue; long bytes = 0;
                EmitPatternTokens(TilingHeader(p, compression), Count, charge);
                if (p.Shading is null)
                {
                    EmitTransparencyResources(p, fonts, images, Count, charge);
                    bytes = checked(bytes + " >>\nstream\n".Length + EncryptedStreamLength(p.Content?.Bytes ?? 0) + "\nendstream\nendobj\n".Length);
                }
                p.ObjectBytes = bytes;
                void Count(ReadOnlySpan<char> part) { charge(part.Length); bytes = checked(bytes + part.Length); }
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private void EmitPatternObjects(long[] offsets, Func<long> position, TextFragment emit, Stream destination,
        PdfContentCompression compression, long outputLimit, SavedFont[]? fonts, SavedImage[]? images,
        Action<long> charge, Action<long> advance, CancellationToken token, long started, TimeSpan deadline, ref long work)
    {
        ReservePatternWriter("Save");
        try
        {
            EmitColorObjects(offsets, position, emit, Write, compression, charge);
            for (var f = patternFunctions; f is not null; f = f.Next)
            {
                charge(1); if (!f.Used) continue; offsets[f.Object] = position();
                EmitPatternTokens(FunctionHeader(f, compression), emit, charge, record: true);
                if (f.Type is 0 or 4) Payload(f.Payload, f.EncodedBytes, f.EncodedTrailer);
                if (position() - offsets[f.Object] != f.ObjectBytes) throw new InvalidOperationException("Function inventory mismatch.");
            }
            for (var s = patternShadings; s is not null; s = s.Next)
            {
                charge(1); if (!s.Used) continue; offsets[s.Object] = position();
                EmitPatternTokens(ShadingHeader(s, compression), emit, charge, record: true);
                if (s.Type >= 4) Payload(s.Payload, s.EncodedBytes, s.EncodedTrailer);
                if (position() - offsets[s.Object] != s.ObjectBytes) throw new InvalidOperationException("Shading inventory mismatch.");
            }
            for (var p = patterns; p is not null; p = p.Next)
            {
                charge(1); if (!p.Used) continue; offsets[p.Object] = position();
                EmitPatternTokens(TilingHeader(p, compression), emit, charge, record: true);
                if (p.Shading is null)
                {
                    EmitTransparencyResources(p, fonts, images, emit, charge, record: true); emit(" >>\nstream\n");
                    var begin = position();
                    EncryptedStreamScope? encrypted = null; Exception? primary = null;
                    try
                    {
                        encrypted = BeginEncryptedStream(p.Content?.Bytes ?? 0, Write);
                        if (p.Content is { } content)
                        {
                            if (compression == PdfContentCompression.Flate)
                            {
                                EncodedContent encoded;
                                if (encrypted is null)
                                {
                                    encoded = EncodeContent(content, destination, outputLimit - position(), ref work, token, started, deadline);
                                    advance(encoded.Bytes);
                                }
                                else
                                {
                                    const long adapterStorage = 256;
                                    RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, adapterStorage, "MaxAccountedStorageBytes", "Save");
                                    liveStorage += adapterStorage;
                                    try
                                    {
                                        charge(adapterStorage);
                                        using var adapter = new EncryptedStreamAdapter(encrypted);
                                        encoded = EncodeContent(content, adapter, outputLimit - position(), ref work, token, started, deadline);
                                    }
                                    finally { liveStorage -= adapterStorage; }
                                }
                                if (encoded.Bytes != content.Bytes || encoded.Trailer != content.EncodedTrailer) throw new InvalidOperationException("Pattern compression plan mismatch.");
                            }
                            else
                            {
                                TextFragment output = encrypted is null ? emit : encrypted.Text;
                                EmitTransparencyContent(content, output, ref work, "Save");
                            }
                        }

                        encrypted?.Complete();
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { encrypted?.Dispose(primary); }
                    if (position() - begin != EncryptedStreamLength(p.Content?.Bytes ?? 0)) throw new InvalidOperationException("Pattern stream inventory mismatch.");
                    emit("\nendstream\nendobj\n");
                }
                if (position() - offsets[p.Object] != p.ObjectBytes) throw new InvalidOperationException("Pattern inventory mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }

        void Payload(byte[] bytes, long expected, uint trailer)
        {
            var begin = position();
            EncryptedStreamScope? encrypted = null; Exception? primary = null;
            try
            {
                encrypted = BeginEncryptedStream(expected, Write);
                ByteFragment output = encrypted is null ? Write : encrypted.Write;

                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = EncodeImagePlane(bytes, output, charge, "Save");
                    if (encoded.Bytes != expected || encoded.Trailer != trailer) throw new InvalidOperationException("Numeric stream compression plan mismatch.");
                }
                else for (var at = 0; at < bytes.Length; at += 1024) output(bytes.AsSpan(at, Math.Min(1024, bytes.Length - at)));

                encrypted?.Complete();
            }
            catch (Exception error) { primary = error; throw; }
            finally { encrypted?.Dispose(primary); }
            if (position() - begin != EncryptedStreamLength(expected)) throw new InvalidOperationException("Numeric stream inventory mismatch.");
            emit("\nendstream\nendobj\n");
        }
        void Write(ReadOnlySpan<byte> part)
        {
            charge(part.Length); RequireCapacity(outputLimit - position(), part.Length, "MaxOutputBytes", "Save");
            destination.Write(part); advance(part.Length); charge(1);
        }
    }

    private async ValueTask WritePatternObjectsAsync(BlankAsyncWriter writer, long[] offsets,
        SavedFont[] fonts, SavedImage[] images, PdfContentCompression compression)
    {
        ReservePatternWriter("SaveAsync");
        try
        {
            await WriteColorObjectsAsync(writer, offsets, compression).ConfigureAwait(false);
            for (var f = patternFunctions; f is not null; f = f.Next)
            {
                writer.ChargeGeometry(1); if (!f.Used) continue; offsets[f.Object] = writer.BytesWritten;
                await WritePatternTokensAsync(writer, FunctionHeader(f, compression)).ConfigureAwait(false);
                if (f.Type is 0 or 4) await Payload(f.Payload, f.EncodedBytes, f.EncodedTrailer).ConfigureAwait(false);
                if (writer.BytesWritten - offsets[f.Object] != f.ObjectBytes) throw new InvalidOperationException("Function inventory mismatch.");
            }
            for (var s = patternShadings; s is not null; s = s.Next)
            {
                writer.ChargeGeometry(1); if (!s.Used) continue; offsets[s.Object] = writer.BytesWritten;
                await WritePatternTokensAsync(writer, ShadingHeader(s, compression)).ConfigureAwait(false);
                if (s.Type >= 4) await Payload(s.Payload, s.EncodedBytes, s.EncodedTrailer).ConfigureAwait(false);
                if (writer.BytesWritten - offsets[s.Object] != s.ObjectBytes) throw new InvalidOperationException("Shading inventory mismatch.");
            }
            for (var p = patterns; p is not null; p = p.Next)
            {
                writer.ChargeGeometry(1); if (!p.Used) continue; offsets[p.Object] = writer.BytesWritten;
                await WritePatternTokensAsync(writer, TilingHeader(p, compression)).ConfigureAwait(false);
                if (p.Shading is null)
                {
                    await WriteTransparencyResourcesAsync(writer, p, fonts, images).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false); var begin = writer.BytesWritten;
                    AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
                    try
                    {
                        encrypted = await BeginEncryptedStreamAsync(p.Content?.Bytes ?? 0, writer).ConfigureAwait(false);
                        if (p.Content is { } content)
                        {
                            if (compression == PdfContentCompression.Flate)
                            {
                                var encoded = await EncodeAsyncTextContent(writer, content, allowImages: true, output: encrypted).ConfigureAwait(false);
                                if (encoded.Bytes != content.Bytes || encoded.Trailer != content.EncodedTrailer) throw new InvalidOperationException("Pattern compression plan mismatch.");
                            }
                            else if (encrypted is not null) await WriteEncryptedPatternContentAsync(writer, content, encrypted).ConfigureAwait(false);
                            else for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                            for (var i = 0; i < chunk.Count; i++)
                            {
                                writer.ChargeGeometry(1); var command = chunk.Commands[i];
                                if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph) await WriteAsyncTextCommand(writer, command).ConfigureAwait(false);
                                else
                                {
                                    var length = command.Operator == VectorOperator.Image ? FormatImageCommand(command, writer.Characters!) : FormatCommand(command, writer.Characters!);
                                    writer.ChargeGeometry(length); await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                                }
                            }
                        }

                        if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { encrypted?.Dispose(primary); }
                    if (writer.BytesWritten - begin != EncryptedStreamLength(p.Content?.Bytes ?? 0)) throw new InvalidOperationException("Pattern stream inventory mismatch.");
                    await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
                }
                if (writer.BytesWritten - offsets[p.Object] != p.ObjectBytes) throw new InvalidOperationException("Pattern inventory mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }

        async ValueTask Payload(byte[] bytes, long expected, uint trailer)
        {
            var begin = writer.BytesWritten;
            AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
            try
            {
                encrypted = await BeginEncryptedStreamAsync(expected, writer).ConfigureAwait(false);

                if (compression == PdfContentCompression.Flate)
                {
                    var encoded = await EncodeAsyncImagePlane(writer, bytes, encrypted).ConfigureAwait(false);
                    if (encoded.Bytes != expected || encoded.Trailer != trailer) throw new InvalidOperationException("Numeric stream compression plan mismatch.");
                }
                else for (var at = 0; at < bytes.Length; at += 1024)
                {
                    var length = Math.Min(1024, bytes.Length - at); writer.ChargeGeometry(length); bytes.AsSpan(at, length).CopyTo(writer.Bytes!);
                    if (encrypted is null) await WriteAsyncRawFont(writer, writer.Bytes!, length).ConfigureAwait(false);
                    else await encrypted.WriteAsync(writer.Bytes!.AsMemory(0, length)).ConfigureAwait(false);
                }

                if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
            }
            catch (Exception error) { primary = error; throw; }
            finally { encrypted?.Dispose(primary); }
            if (writer.BytesWritten - begin != EncryptedStreamLength(expected)) throw new InvalidOperationException("Numeric stream inventory mismatch.");
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
        }
    }
    private async ValueTask WriteEncryptedPatternContentAsync(BlankAsyncWriter writer, PageContent content,
        AsyncEncryptedStreamScope encrypted)
    {
        const long storage = 8192; // Same iterator/source floor as PatternScopeContentSource.
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", "SaveAsync");
        liveStorage += storage;
        try
        {
            writer.ChargeGeometry(storage);
            foreach (var fragment in PatternScopeAuthoredFragments(content, writer.ChargeGeometry))
                await encrypted.TextAsync(fragment.AsMemory()).ConfigureAwait(false);
        }
        finally { writer = null!; content = null!; encrypted = null!; liveStorage -= storage; }
    }

}
