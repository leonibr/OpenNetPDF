namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private JpegHeader ReadOwnedJpeg(ReadOnlyMemory<byte> bytes, PdfJpegOptions requested,
        Action<long> work, Action check, Action<long> storage, string operation, long? decodedCeiling = null)
    {
        if (bytes.Length > options.MaxImageEncodedBytes) throw new PdfException("ResourceLimitExceeded", operation, "MaxImageEncodedBytes", "PDF-080");
        if (!JpegProgressiveProbe.Read(bytes.Length, at => bytes.Span[at], options.MaxImageMarkers, work, operation))
        {
            var header = JpegStructure.Read(bytes.Span, requested, work, operation);
            RequireCapacity(options.MaxImageDimension, Math.Max(header.Width, header.Height), "MaxImageDimension", operation);
            RequireCapacity(options.MaxImagePixels, (long)header.Width * header.Height, "MaxImagePixels", operation);
            if (decodedCeiling is { } maximum)
                RequireCapacity(Math.Min(options.MaxImageDecodedBytes, maximum),
                    (long)header.Width * header.Height * header.Components, "MaxImageDecodedBytes", operation);
            return header;
        }
        var caps = new ImageCodecLimits
        {
            MaxImageEncodedBytes = options.MaxImageEncodedBytes,
            MaxImageDimension = Math.Min(options.MaxImageDimension, requested.MaxDimension),
            MaxImagePixels = Math.Min(options.MaxImagePixels, requested.MaxPixels),
            MaxImageDecodedBytes = Math.Min(options.MaxImageDecodedBytes, decodedCeiling ?? long.MaxValue),
            MaxImageMarkers = Math.Min(options.MaxImageMarkers, requested.MaxMarkers),
            MaxImageCodecRecords = options.MaxImageCodecRecords, MaxImageCodecDepth = options.MaxImageCodecDepth,
            MaxImageRowBytes = options.MaxImageRowBytes, MaxImageCodecScratchBytes = options.MaxImageCodecScratchBytes,
            MaxJpegScans = options.MaxJpegScans
        };
        var context = new ImageCodecBudget(caps, work, check, storage, Produced, operation);
        JpegDecoder? decoder = null; byte[]? row = null; long rowStorage = 0; Exception? primary = null;
        try
        {
            decoder = JpegDecoder.Open(bytes, context);
            var neededRowStorage = ArrayStorage(decoder.RowBytes); context.Reserve(neededRowStorage); rowStorage = neededRowStorage;
            work(decoder.RowBytes); row = new byte[decoder.RowBytes];
            for (var y = 0; y < decoder.Height; y++) { check(); if (!decoder.ReadRow(row)) throw context.Malformed(); }
            decoder.Complete();
            return new(decoder.Width, decoder.Height, decoder.Components, decoder.ColorTransform);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
            finally { decoder = null; row = null; if (rowStorage != 0) context.Release(rowStorage); }
        }
        void Produced(long amount)
        {
            var remaining = options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes;
            lifetimeImageDecodedBytes += Math.Min(amount, remaining); check();
            if (amount > remaining) throw new PdfException("ResourceLimitExceeded", operation, "MaxLifetimeImageDecodedBytes", "PDF-080");
        }
    }
}
