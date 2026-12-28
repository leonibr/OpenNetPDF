namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private byte[] DownsampleLossyCopiedImage(OptimizationPlan plan, LossyCopiedValues values, CopiedPdfValue body,
        byte[] original, LossyCopiedCodec codec, int width, int height, int channels, int outputWidth, int outputHeight)
    {
        plan.Reserve(8192);
        AttachmentOwnedDecoder? transport = null; ImageCodecBudget? budget = null;
        IImageRowDecoder? decoder = null; LossyImageRows? rows = null;
        byte[]? terminal = null, encoded = null, scratch = null; Exception? primary = null;
        long inputCodecStorage = 0;
        CopiedPdfObject? view = null;
        try
        {
            plan.Work(4096);
            if (width > options.MaxImageDimension || height > options.MaxImageDimension) throw plan.Limit("MaxImageDimension");
            if ((long)width * height > options.MaxImagePixels) throw plan.Limit("MaxImagePixels");
            long rowBytes = checked((long)width * channels), sourceBytes = checked(rowBytes * height);
            if (rowBytes > options.MaxImageRowBytes || rowBytes > Array.MaxLength) throw plan.Limit("MaxImageRowBytes");
            if (sourceBytes > options.MaxImageDecodedBytes) throw plan.Limit("MaxImageDecodedBytes");
            if (sourceBytes > options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes) throw plan.Limit("MaxLifetimeImageDecodedBytes");
            plan.Decoded(sourceBytes); plan.Decoded(checked((long)outputWidth * outputHeight * channels));
            if (original.LongLength > plan.Limits.Stream) throw plan.Limit("MaxOptimizationStreamBytes");
            plan.Edge(); plan.Encoded(original.LongLength);
            var header = values.Header(body, original.LongLength, codec.Filter, codec.Parameters);
            view = new CopiedPdfObject(-1, CopiedPdfStreamKind.EmbeddedFile) { Value = header, Stream = original };
            transport = new AttachmentOwnedDecoder(this, view, plan.Work, plan.Token, plan.Started, plan.Deadline, plan.Operation,
                static (_, _, _) => { }, InputStorage, WrapperDecoded,
                codec.Jpeg ? Math.Min(options.MaxImageEncodedBytes, plan.Limits.Stream) : Math.Min(options.MaxImageDecodedBytes, plan.Limits.Decoded));
            budget = new(ImageCodecLimits.From(options), plan.Work,
                () => CheckBoundary(plan.Token, plan.Started, plan.Deadline, plan.Operation), InputStorage, ImageDecoded, plan.Operation);
            if (codec.Jpeg)
            {
                using var native = new OptimizationEncodedSink(plan);
                scratch = new byte[1024]; // Fixed scratch and its wipe were reserved/prepaid above.
                while (true)
                {
                    plan.Work(1); int count = transport.Read(scratch);
                    if (count == 0) break;
                    if (count > options.MaxImageEncodedBytes - native.Count) throw plan.Limit("MaxImageEncodedBytes");
                    native.Write(scratch.AsSpan(0, count));
                }
                terminal = native.Take();
                decoder = JpegDecoder.Open(terminal, budget, codec.ColorTransform);
            }
            else decoder = new CopiedLossySampleRows(transport, budget, width, height, channels);
            if (decoder.Width != width || decoder.Height != height || decoder.Components != channels || decoder.Precision != 8 || decoder.HasAlpha)
                throw budget.Malformed();
            rows = new LossyImageRows(plan, decoder, outputWidth, outputHeight, checked((int)rowBytes), options.MaxImageRowBytes);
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
        catch (Exception error) { primary = error; RetireCandidate(); throw; }
        finally
        {
            try
            {
                try { rows?.Dispose(); }
                finally
                {
                    try { decoder?.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                    finally
                    {
                        try { transport?.Dispose(); }
                        catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                        finally { budget?.Dispose(); }
                    }
                }
            }
            catch { RetireCandidate(); throw; }
            finally
            {
                if (terminal is not null) { Array.Clear(terminal); plan.Release(checked(64L + terminal.Length)); }
                if (scratch is not null) Array.Clear(scratch);
                if (view is not null) { view.Stream = null; view.Value = null!; }
                plan.Release(8192);
            }
        }
        return encoded!;

        void RetireCandidate()
        { if (encoded is not null) { Array.Clear(encoded); plan.Release(checked(64L + encoded.Length)); encoded = null; } }
        void SignedStorage(long amount) { if (amount >= 0) plan.Reserve(amount); else plan.Release(-amount); }
        void InputStorage(long amount)
        {
            if (amount >= 0 && amount > options.MaxImageCodecScratchBytes - inputCodecStorage) throw plan.Limit("MaxImageCodecScratchBytes");
            SignedStorage(amount); inputCodecStorage = checked(inputCodecStorage + amount);
        }
        void WrapperDecoded(long amount)
        {
            long remaining = options.MaxLifetimeContentBytes - lifetimeContentBytes;
            lifetimeContentBytes = checked(lifetimeContentBytes + Math.Min(amount, remaining)); plan.Decoded(amount);
            if (amount > remaining) throw plan.Limit("MaxLifetimeContentBytes");
        }
        void ImageDecoded(long amount)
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

    // An exact row adapter over the existing filter/predictor driver, not an
    // additional sample decoder or a source-sized intermediate raster.
    private sealed class CopiedLossySampleRows(AttachmentOwnedDecoder transport, ImageCodecBudget budget,
        int width, int height, int channels) : IImageRowDecoder
    {
        private bool disposed;
        private int nextRow;
        public int Width => width;
        public int Height => height;
        public int Components => channels;
        public int Precision => 8;
        public bool HasAlpha => false;
        public bool ReadRow(Span<byte> destination)
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Work(1);
            if (destination.Length != checked(width * channels)) throw new InvalidOperationException("Invalid copied image row extent.");
            if (nextRow == height) return false;
            for (int at = 0; at < destination.Length;)
            {
                int count = Math.Min(1024, destination.Length - at); budget.Work(count);
                int read = transport.Read(destination.Slice(at, count)); if (read == 0) throw budget.Malformed(); at += read;
            }
            nextRow++; budget.Produced(destination.Length); return true;
        }
        public void Complete()
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Work(1);
            if (nextRow != height) throw budget.Malformed();
            Span<byte> extra = stackalloc byte[1];
            try { if (transport.Read(extra) != 0) throw budget.Malformed(); }
            finally { extra.Clear(); }
        }
        public void Dispose() { disposed = true; }
    }
}
