namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfDecodedImageInfo DecodeImage(PdfImage image, Stream destination,
        PdfImageDecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        var args = ImageDecodeArguments(image, destination, options);
        var pending = DecodeOwnedImage(image, destination, args.LeaveOpen, args.MaxOutputBytes, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous image decoding suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfDecodedImageInfo> DecodeImageAsync(PdfImage image, Stream destination,
        PdfImageDecodeOptions? options = null, CancellationToken cancellationToken = default)
    {
        var args = ImageDecodeArguments(image, destination, options);
        return DecodeOwnedImage(image, destination, args.LeaveOpen, args.MaxOutputBytes, cancellationToken, true).AsTask();
    }

    private static (bool LeaveOpen, long MaxOutputBytes) ImageDecodeArguments(PdfImage image,
        Stream destination, PdfImageDecodeOptions? options)
    {
        ArgumentNullException.ThrowIfNull(image); ArgumentNullException.ThrowIfNull(destination);
        var limit = options?.MaxOutputBytes ?? 67_108_864;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        return (options?.LeaveOpen ?? true, limit);
    }

    private async ValueTask<PdfDecodedImageInfo> DecodeOwnedImage(PdfImage image, Stream destination,
        bool leaveOpen, long outputLimit, CancellationToken token, bool asynchronous)
    {
        using var op = ImageOwnerOperation.Begin(this, asynchronous ? "DecodeImageAsync" : "DecodeImage", token, AuthorizationAccess.Extract);
        IImageRowDecoder? decoder = null; byte[]? row = null; Exception? primary = null;
        var acquired = false;
        try
        {
            if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to a different builder.", nameof(image));
            _ = image.Payload;
            if (image.ColorSpaceIdentity is ColorSpaceDefinition color && color.Kind is not (ColorSpaceKind.Gray or ColorSpaceKind.Rgb))
                throw new PdfException("UnsupportedFeature", op.Name, featureId: "PDF-016");
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            acquired = true;
            decoder = image.Kind switch
            {
                PdfImageKind.Sampled => new SampledImageRows(image, op.Budget),
                PdfImageKind.Jpeg => JpegDecoder.Open(image.Payload[..image.Length], op.Budget, image.ColorTransform),
                PdfImageKind.Ccitt => CcittDecoder.Open(image.Payload[..image.Length], image.Fax!, op.Budget),
                PdfImageKind.Jbig2 => Jbig2Decoder.Open(image.Payload[..image.Length], image.Globals[..image.GlobalsLength], op.Budget),
                PdfImageKind.Jpeg2000 => Jpeg2000Decoder.Open(image.Payload[..image.Length], op.Budget),
                _ => throw op.Budget.Unsupported()
            };
            if (decoder.Components is not 1 and not 3 || decoder.Precision is < 1 or > 16) throw op.Budget.Unsupported();
            var storageBits = decoder.Precision <= 8 ? 8 : 16;
            var rowBytes = checked((long)decoder.Width * (decoder.Components + (decoder.HasAlpha ? 1 : 0)) * (storageBits / 8));
            if (rowBytes > this.options.MaxImageRowBytes || rowBytes > Array.MaxLength) throw op.Budget.Limit("MaxImageRowBytes");
            if (decoder.Width > this.options.MaxImageDimension || decoder.Height > this.options.MaxImageDimension) throw op.Budget.Limit("MaxImageDimension");
            if ((long)decoder.Width * decoder.Height > this.options.MaxImagePixels) throw op.Budget.Limit("MaxImagePixels");
            if (rowBytes > this.options.MaxImageDecodedBytes / decoder.Height) throw op.Budget.Limit("MaxImageDecodedBytes");
            var info = new PdfDecodedImageInfo(decoder.Width, decoder.Height,
                decoder.Components == 1 ? PdfDecodedImageColor.Gray : PdfDecodedImageColor.Rgb,
                decoder.Precision, storageBits, decoder.HasAlpha, (int)rowBytes, checked(rowBytes * decoder.Height));
            op.Budget.Reserve(ArrayStorage((int)rowBytes)); op.Work(rowBytes); row = new byte[(int)rowBytes];
            long written = 0;
            for (var y = 0; y < decoder.Height; y++)
            {
                op.Check(); if (!decoder.ReadRow(row)) throw op.Budget.Malformed();
                for (var at = 0; at < row.Length; at += 1024)
                {
                    var count = Math.Min(1024, row.Length - at); op.Work(count);
                    if (count > outputLimit - written) throw op.Budget.Limit("MaxOutputBytes");
                    if (asynchronous) await destination.WriteAsync(row.AsMemory(at, count), token).ConfigureAwait(false);
                    else destination.Write(row.AsSpan(at, count));
                    written += count; op.Check();
                }
            }
            decoder.Complete();
            if (written != info.ByteLength) throw new InvalidOperationException("Decoded image byte count mismatch.");
            if (asynchronous) await destination.FlushAsync(token).ConfigureAwait(false); else destination.Flush();
            op.Check(); return info;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (acquired && !leaveOpen)
                {
                    try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                    catch (Exception error) { if (primary is null) { primary = error; throw; } MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                try { decoder?.Dispose(); }
                catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                finally { decoder = null; row = null; image = null!; destination = null!; }
            }
        }
    }

    private sealed class SampledImageRows(PdfImage image, ImageCodecBudget budget) : IImageRowDecoder
    {
        private PdfImage? image = image;
        private int nextRow;
        public int Width => image!.PixelWidth;
        public int Height => image!.PixelHeight;
        public int Components => image!.Components;
        public int Precision => image!.Precision;
        public bool HasAlpha => image!.HasAlpha;
        public bool ReadRow(Span<byte> destination)
        {
            var current = image ?? throw new ObjectDisposedException(nameof(SampledImageRows));
            if (nextRow == Height) return false;
            if (HasAlpha && current.AlphaPrecision != Precision) throw budget.Unsupported();
            var bytes = Precision <= 8 ? 1 : 2;
            var channels = Components + (HasAlpha ? 1 : 0);
            if (destination.Length != checked(Width * channels * bytes)) throw new ArgumentException("Row buffer has an invalid length.", nameof(destination));
            var packedRow = checked(((long)Width * Components * Precision + 7) / 8);
            var maskRow = checked(((long)Width * Precision + 7) / 8);
            var color = current.Payload.Span; var alpha = HasAlpha ? current.Alpha.Span : default;
            var at = 0;
            for (var x = 0; x < Width; x++)
            {
                for (var c = 0; c < channels; c++)
                {
                    budget.Work(4);
                    var mask = c == Components;
                    var sample = mask ? x : checked(x * Components + c);
                    var bit = (mask ? maskRow : packedRow) * nextRow * 8 + (long)sample * Precision;
                    var plane = mask ? alpha : color; var value = 0;
                    budget.Work(Precision);
                    for (var b = 0; b < Precision; b++)
                        value = (value << 1) | ((plane[(int)((bit + b) >> 3)] >> (7 - (int)((bit + b) & 7))) & 1);
                    if (bytes == 2) destination[at++] = (byte)(value >> 8);
                    destination[at++] = (byte)value;
                }
            }
            nextRow++; budget.Produced(at); return true;
        }
        public void Complete() { budget.Check(); if (nextRow != Height) throw budget.Malformed(); }
        public void Dispose() { image = null; }
    }
}
