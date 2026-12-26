namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private byte[] DownsampleLossyImage(OptimizationPlan plan, PdfImage image, int width, int height)
    {
        plan.Reserve(4096);
        ImageCodecBudget? budget = null; IImageRowDecoder? decoder = null; LossyImageRows? rows = null;
        byte[]? encoded = null;
        Exception? primary = null;
        try
        {
            plan.Work(128);
            if (image.PixelWidth > options.MaxImageDimension || image.PixelHeight > options.MaxImageDimension) throw plan.Limit("MaxImageDimension");
            long pixels = checked((long)image.PixelWidth * image.PixelHeight);
            if (pixels > options.MaxImagePixels) throw plan.Limit("MaxImagePixels");
            long rowBytes = checked((long)image.PixelWidth * image.Components);
            if (rowBytes > options.MaxImageRowBytes || rowBytes > Array.MaxLength) throw plan.Limit("MaxImageRowBytes");
            if (rowBytes > options.MaxImageDecodedBytes / image.PixelHeight) throw plan.Limit("MaxImageDecodedBytes");
            long sourceBytes = checked(rowBytes * image.PixelHeight);
            long outputBytes = checked((long)width * height * image.Components);
            if (sourceBytes > options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes) throw plan.Limit("MaxLifetimeImageDecodedBytes");
            // Known exact 8-bit source/output extents preflight the cumulative
            // pool before a decoder allocates pixel-derived coefficient storage.
            plan.Decoded(sourceBytes); plan.Decoded(outputBytes);
            if (image.Length > plan.Limits.Stream) throw plan.Limit("MaxOptimizationStreamBytes");
            if (image.Kind == PdfImageKind.Jpeg && image.Length > options.MaxImageEncodedBytes) throw plan.Limit("MaxImageEncodedBytes");
            plan.Edge(); // Physical image to its borrowed native decoder payload.
            plan.Encoded(image.Length);
            budget = new(ImageCodecLimits.From(options), plan.Work,
                () => CheckBoundary(plan.Token, plan.Started, plan.Deadline, plan.Operation), SignedStorage, Decoded, plan.Operation);
            decoder = image.Kind == PdfImageKind.Sampled ? new SampledImageRows(image, budget)
                : JpegDecoder.Open(image.Payload[..image.Length], budget, image.ColorTransform);
            if (decoder.Width != image.PixelWidth || decoder.Height != image.PixelHeight || decoder.Components != image.Components
                || decoder.Precision != 8 || decoder.HasAlpha) throw budget.Malformed();
            rows = new LossyImageRows(plan, decoder, width, height, checked((int)rowBytes), options.MaxImageRowBytes);
            using var sink = new OptimizationEncodedSink(plan);
            var context = new CompressionContext(this, 0, plan.Token, plan.Started, plan.Deadline, plan.Operation, plan.Work);
            try
            {
                _ = EncodePatternScopeStream(context, rows.Read, sink, PdfContentCompression.Flate, plan.Limits.Stream,
                    SignedStorage, Math.Min(plan.Limits.Stream, options.MaxContentBytesPerStream), Produced);
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-002")
            {
                var held = new PdfException("UnsupportedFeature", plan.Operation, featureId: "PDF-061");
                held.Data["PdfLibrary.OptimizationReason"] = "I53-FlateRuntime"; throw held;
            }
            encoded = sink.Take();
        }
        catch (Exception error)
        {
            primary = error;
            if (encoded is not null) { Array.Clear(encoded); plan.Release(checked(64L + encoded.Length)); encoded = null; }
            throw;
        }
        finally
        {
            try
            {
                try { rows?.Dispose(); }
                finally
                {
                    try { decoder?.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                    finally { budget?.Dispose(); }
                }
            }
            catch { if (encoded is not null) { Array.Clear(encoded); plan.Release(checked(64L + encoded.Length)); encoded = null; } throw; }
            finally { plan.Release(4096); }
        }
        return encoded!;
        void SignedStorage(long amount) { if (amount >= 0) plan.Reserve(amount); else plan.Release(-amount); }
        void Decoded(long amount)
        {
            long remaining = options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes;
            lifetimeImageDecodedBytes = checked(lifetimeImageDecodedBytes + Math.Min(amount, remaining));
            if (amount > remaining) throw plan.Limit("MaxLifetimeImageDecodedBytes");
        }
        void Produced(long amount)
        {
            long remaining = options.MaxLifetimeContentBytes - lifetimeContentBytes;
            lifetimeContentBytes = checked(lifetimeContentBytes + Math.Min(amount, remaining));
            if (amount > remaining) throw plan.Limit("MaxLifetimeContentBytes");
        }
    }

    // Only source/reduced rows and one accumulator row are owned. No full input
    // or reduced raster is materialized alongside the encoded candidate.
    private sealed class LossyImageRows : IDisposable
    {
        private readonly OptimizationPlan plan;
        private readonly IImageRowDecoder decoder;
        private readonly int width, height, channels;
        private readonly long storage;
        private byte[]? input, output;
        private ulong[]? sums;
        private int nextRow, sourceRow, outputAt;
        private bool complete, disposed;

        internal LossyImageRows(OptimizationPlan plan, IImageRowDecoder decoder, int width, int height, int inputLength, int maxRowBytes)
        {
            this.plan = plan; this.decoder = decoder; this.width = width; this.height = height; channels = decoder.Components;
            long samples = checked((long)width * channels);
            if (samples > Array.MaxLength || samples > maxRowBytes) throw plan.Limit("MaxImageRowBytes");
            // Every box sum and rounding add must fit before any scalar is read.
            if ((ulong)((long)decoder.Width * decoder.Height) > ulong.MaxValue / 256) throw plan.Limit("MaxImagePixels");
            storage = checked(256L + inputLength + 9L * samples); plan.Reserve(storage);
            try
            {
                plan.Work(checked(2L * inputLength + 18L * samples));
                input = new byte[inputLength]; output = new byte[(int)samples]; sums = new ulong[(int)samples]; outputAt = output.Length;
            }
            catch
            {
                if (input is not null) Array.Clear(input); if (output is not null) Array.Clear(output); if (sums is not null) Array.Clear(sums);
                plan.Release(storage); throw;
            }
        }
        internal int Read(Memory<byte> memory)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            plan.Work(1);
            if (outputAt == output!.Length)
            {
                if (nextRow == height)
                {
                    if (!complete) { decoder.Complete(); complete = true; }
                    return 0;
                }
                Generate(); outputAt = 0;
            }
            int count = Math.Min(memory.Length, output.Length - outputAt);
            plan.Work(count); output.AsSpan(outputAt, count).CopyTo(memory.Span); outputAt += count;
            return count;
        }
        private void Generate()
        {
            var accumulators = sums!;
            plan.Work(accumulators.Length); Array.Clear(accumulators);
            int end = checked((int)((long)(nextRow + 1) * decoder.Height / height));
            int start = sourceRow;
            while (sourceRow < end)
            {
                plan.Work(1); if (!decoder.ReadRow(input!)) throw new PdfException("MalformedInput", plan.Operation, featureId: "PDF-015");
                for (int x = 0; x < width; x++)
                {
                    plan.Work(4);
                    int left = checked((int)((long)x * decoder.Width / width));
                    int right = checked((int)((long)(x + 1) * decoder.Width / width));
                    for (int sx = left; sx < right; sx++)
                    for (int c = 0; c < channels; c++)
                    { plan.Work(2); int at = x * channels + c; accumulators[at] = checked(accumulators[at] + input![sx * channels + c]); }
                }
                sourceRow++;
            }
            for (int x = 0; x < width; x++)
            {
                plan.Work(8);
                long columns = (long)(x + 1) * decoder.Width / width - (long)x * decoder.Width / width;
                ulong count = checked((ulong)(columns * (end - start)));
                for (int c = 0; c < channels; c++)
                { plan.Work(4); int at = x * channels + c; output![at] = checked((byte)((accumulators[at] + count / 2) / count)); }
            }
            nextRow++;
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            if (input is not null) Array.Clear(input); if (output is not null) Array.Clear(output); if (sums is not null) Array.Clear(sums);
            input = output = null; sums = null; plan.Release(storage);
        }
    }
}
