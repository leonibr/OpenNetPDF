using System.Buffers;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // The admitted65536 category includes buffers/native context and async bookkeeping.
    private sealed class AsyncFlate
    {
        private static readonly AsyncFlate?[] available = new AsyncFlate?[8];
        private ReaderBudget? budget;
        private long origin, allowance, lifetimeRemaining;
        private TiffPrediction? prediction;
        private string limit = "";
        private readonly AsyncFlateRange range = new();
        private readonly Action checkpoint;
        private PortableZlibDecoderStream? codec;
        private byte[]? decoded;
        private readonly byte[] quarantine = new byte[1];
        private int position, count;
        private long accepted, debited;
        private long reconstructed;
        private byte[]? previousRow, currentRow;
        private int rowPosition, rowCount;
        private bool complete, closed, bufferEncoded;
        private AsyncFlate() => checkpoint = CheckDecoder;

        internal static AsyncFlate Rent(ReaderBudget budget, PdfAsyncLexer input, long origin, long length, TiffPrediction? prediction)
        {
            AsyncFlate? decoder = null;
            for (var i = 0; i < available.Length && decoder is null; i++)
                decoder = Interlocked.Exchange(ref available[i], null);
            decoder ??= new AsyncFlate();
            decoder.Initialize(budget, input, origin, length, prediction);
            return decoder;
        }

        private void Initialize(ReaderBudget budget, PdfAsyncLexer input, long origin, long length, TiffPrediction? prediction)
        {
            this.budget = budget; this.origin = origin;
            var remaining = budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes;
            lifetimeRemaining = remaining; this.prediction = prediction;
            allowance = Math.Min(remaining, budget.Limits.MaxContentBytesPerStream);
            limit = remaining < budget.Limits.MaxContentBytesPerStream ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream";
            range.Initialize(budget, input, origin, length);
            bufferEncoded = prediction is null && budget.OperationName is ("OpenAsync" or "ImportPagesAsync")
                && budget.Security is null && budget.AttachmentProduction is null && budget.AssetEncoded is null
                && !budget.Limits.SanitizationSource && !budget.Limits.SanitizationActions && !budget.Limits.SanitizationMetadata;
            try
            {
                decoded = ArrayPool<byte>.Shared.Rent(1024);
                if (prediction is { } setup) { previousRow = new byte[setup.RowBytes]; currentRow = new byte[setup.RowBytes]; }
                if (codec is null) codec = new PortableZlibDecoderStream(range, leaveOpen: true, checkpoint, inputCapacity: 256);
                else codec.Reopen(range, checkpoint);
                closed = complete = false;
            }
            catch { range.Invalidate(); this.budget = null; ClearPlaintext(); throw; }
        }

        private void CheckDecoder() => budget!.Check(origin);
        internal static void CheckHost(ReaderBudget budget, long origin)
        {
            budget.Check(origin);
        }
        private static PdfException Unsupported(long origin, string operation)
            => new("UnsupportedFeature", operation, featureId: "PDF-002", sourceOffset: origin);
        internal int SkipBufferedObjectBytes(long maximum)
        {
            if (prediction is not null || maximum < 8) return 0;
            int length = (int)Math.Min(count - position, maximum);
            if (length < 8) return 0;
            var currentBudget = budget!;
            var sourceType = currentBudget.Source.GetType();
            if (sourceType != typeof(MemoryStream) && sourceType != typeof(FileStream)) return 0;

            // Keep the cursor, object body and decoder's combined live allowance.
            currentBudget.Storage(2048, origin);
            try
            {
                if (!currentBudget.TryWorkWithinLimits(2L * length, origin)) return 0;
                position += length;
                return length;
            }
            finally { currentBudget.ReleaseStorage(2048); }
        }

        internal async ValueTask<int> ReadByteAsync(bool consume = true, bool completion = false)
        {
            var currentBudget = budget!;
            var currentRange = range;
            currentBudget.Storage(512);
            try
            {
                if (consume && prediction is { } setup) return await ReadPredictedByteAsync(setup, completion).ConfigureAwait(false);
                if (position == count && !complete)
                {
                    currentBudget.Work(1, origin);
                    var remaining = prediction is null ? allowance - accepted :
                        Math.Min(currentBudget.Limits.MaxContentBytesPerStream - accepted, lifetimeRemaining - accepted - reconstructed);
                    var ownerRemaining = remaining;
                    remaining = currentBudget.DecodeAllowance(remaining);
                    int returned;
                    try
                    {
                        var output = remaining == 0 || completion && prediction is null ? quarantine.AsMemory() :
                            decoded!.AsMemory(0, (int)Math.Min(1024, remaining));
                        returned = bufferEncoded
                            ? await codec!.ReadBufferedAsync(output, currentBudget.Token).ConfigureAwait(false)
                            : await codec!.ReadAsync(output, currentBudget.Token).ConfigureAwait(false);
                    }
                    catch (AsyncFlateRange.Exhausted) { throw currentBudget.Malformed(origin); }
                    catch (InvalidDataException error) when (!ReferenceEquals(error, currentRange.SourceFailure))
                    { throw currentBudget.Malformed(origin); }
                    if (returned > 0) currentBudget.AttachmentProduced(accepted + returned, prediction is null, origin);
                    currentBudget.Check(origin);
                    if (returned > 0) currentBudget.Work(returned, origin);
                    if (completion && prediction is null && returned > 0) throw currentBudget.Malformed(origin);
                    if (remaining == 0 && returned > 0) throw currentBudget.DecodeLimit(prediction is null ? limit :
                        lifetimeRemaining - accepted - reconstructed == 0 ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", ownerRemaining, origin);
                    if (returned == 0)
                    {
                        if (currentRange.Consumed - codec!.BufferedInput != currentRange.Length) throw Unsupported(origin, budget!.OperationName);
                        complete = true;
                    }
                    else { currentBudget.AcceptDecoded(returned, origin); accepted += returned; position = 0; count = returned; }
                }
                if (position == count) return -1;
                if (!consume) return decoded![position];
                currentBudget.Work(1, origin); return decoded![position++];
            }
            finally { currentBudget.ReleaseStorage(512); currentBudget = null!; currentRange = null!; }
        }
        private async ValueTask<int> ReadPredictedByteAsync(TiffPrediction setup, bool completion)
        {
            var currentBudget = budget!; currentBudget.Storage(512);
            try
            {
                if (rowPosition == rowCount)
                {
                    if (await ReadByteAsync(false).ConfigureAwait(false) < 0) return -1;
                    var tag = 0;
                    if (setup.Predictor >= 10)
                    {
                        currentBudget.Work(1, origin);
                        tag = await ReadByteAsync(false).ConfigureAwait(false); position++;
                        if (tag is < 0 or > 4) throw currentBudget.Malformed(origin);
                        (previousRow, currentRow) = (currentRow, previousRow);
                    }
                    for (var i = 0; i < setup.RowBytes; i++)
                    {
                        var value = await ReadByteAsync(false).ConfigureAwait(false);
                        if (value < 0) throw currentBudget.Malformed(origin);
                        currentBudget.Work(1, origin); currentRow![i] = (byte)value; position++;
                    }
                    if (!completion)
                    {
                        if (setup.RowBytes > currentBudget.Limits.MaxContentBytesPerStream - reconstructed)
                            throw currentBudget.Limit("MaxContentBytesPerStream", origin);
                        if (setup.RowBytes > lifetimeRemaining - accepted - reconstructed)
                            throw currentBudget.Limit("MaxLifetimeContentBytes", origin);
                        currentBudget.AcceptDecoded(setup.RowBytes, origin);
                        reconstructed += setup.RowBytes;
                    }
                    long attachmentRowBase = completion ? reconstructed : reconstructed - setup.RowBytes;
                    if (setup.Predictor >= 10)
                    {
                        for (var i = 0; i < (completion ? 1 : setup.RowBytes); i++)
                        {
                            currentBudget.Work(1, origin);
                            var value = currentRow![i];
                            var left = 0; var upper = 0;
                            if (tag is 1 or 3 or 4 && i >= setup.Stride)
                            { currentBudget.Work(1, origin); left = currentRow[i - setup.Stride]; }
                            if (tag is 2 or 3 or 4)
                            { currentBudget.Work(1, origin); upper = previousRow![i]; }
                            var prior = tag == 3 ? (left + upper) / 2 : tag == 1 ? left : upper;
                            if (tag == 4)
                            {
                                var corner = 0;
                                if (i >= setup.Stride)
                                { currentBudget.Work(1, origin); corner = previousRow![i - setup.Stride]; }
                                var estimate = left + upper - corner;
                                var dl = Math.Abs(estimate - left); var du = Math.Abs(estimate - upper); var dc = Math.Abs(estimate - corner);
                                prior = dl <= du && dl <= dc ? left : du <= dc ? upper : corner;
                            }
                            currentBudget.Work(1, origin); currentRow[i] = (byte)((value + prior) & 255);
                            if (currentBudget.AttachmentProduction is not null)
                                currentBudget.AttachmentProduced(attachmentRowBase + i + 1, true, origin);
                        }
                    }
                    else for (long sample = 0; sample < (completion
                        ? Math.Min(setup.Samples, Math.Max(1, 8 / setup.Bits)) : setup.Samples); sample++)
                    {
                        currentBudget.Work(1, origin);
                        // The first 16-bit sample has no left dependency; its high byte alone proves surplus.
                        var bits = completion && setup.Bits == 16 ? 8 : setup.Bits;
                        var value = ReadTiffSample(currentBudget, sample, bits);
                        var left = sample >= setup.Colors ? ReadTiffSample(currentBudget, sample - setup.Colors, bits) : 0;
                        WriteTiffSample(currentBudget, sample, bits, (value + left) & ((1 << bits) - 1), attachmentRowBase);
                    }
                    if (completion)
                    {
                        currentBudget.AttachmentProduced(reconstructed + 1, true, origin);
                        currentBudget.Work(1, origin);
                        throw currentBudget.Malformed(origin);
                    }
                    currentBudget.AttachmentProduced(reconstructed, true, origin);
                    rowPosition = 0; rowCount = setup.RowBytes;
                }
                currentBudget.Work(1, origin); return currentRow![rowPosition++];
            }
            finally { currentBudget.ReleaseStorage(512); currentBudget = null!; }
        }
        private int ReadTiffSample(ReaderBudget currentBudget, long sample, int bits)
        {
            var value = 0;
            for (var bit = 0; bit < bits; bit++)
            {
                currentBudget.Work(1, origin); var offset = sample * bits + bit;
                value = (value << 1) | ((currentRow![(int)(offset / 8)] >> (7 - (int)(offset % 8))) & 1);
            }
            return value;
        }
        private void WriteTiffSample(ReaderBudget currentBudget, long sample, int bits, int value, long attachmentRowBase)
        {
            for (var bit = 0; bit < bits; bit++)
            {
                currentBudget.Work(1, origin); var offset = sample * bits + bit;
                var index = (int)(offset / 8); var mask = 1 << (7 - (int)(offset % 8));
                currentRow![index] = (byte)((currentRow[index] & ~mask) | (((value >> (bits - bit - 1)) & 1) * mask));
                if ((offset & 7) == 7 && currentBudget.AttachmentProduction is not null)
                    currentBudget.AttachmentProduced(attachmentRowBase + (offset + 1) / 8, true, origin);
            }
        }
        internal async ValueTask CloseAsync(bool abandoning)
        {
            if (closed) return;
            closed = true;
            var currentBudget = budget!; budget = null;
            var currentRange = range;
            if (abandoning) currentRange.Invalidate();
            try { await codec!.DisposeAsync().ConfigureAwait(false); }
            finally
            {
                currentRange.Invalidate();
                ClearPlaintext();
                currentBudget.LifetimeContentBytes += accepted + reconstructed - debited;
                currentBudget = null!;
                accepted = reconstructed = debited = 0;
                prediction = null;
            }
            // The owning vector lease detaches the decoder before closing it.
            for (var i = 0; i < available.Length; i++)
                if (Interlocked.CompareExchange(ref available[i], this, null) is null) break;
        }
        private void ClearPlaintext()
        {
            if (decoded is not null) ArrayPool<byte>.Shared.Return(decoded, clearArray: true);
            CryptographicOperations.ZeroMemory(quarantine.AsSpan());
            CryptographicOperations.ZeroMemory(previousRow.AsSpan()); CryptographicOperations.ZeroMemory(currentRow.AsSpan());
            decoded = previousRow = currentRow = null;
            position = count = rowPosition = rowCount = 0; complete = true;
        }
    }

    private sealed class AsyncFlateRange : Stream
    {
        private ReaderBudget? budget;
        private PdfAsyncLexer? input;
        private long start, length;
        internal AsyncFlateRange() { invalid = true; }
        internal AsyncFlateRange(ReaderBudget budget, PdfAsyncLexer input, long start, long length)
            => Initialize(budget, input, start, length);
        internal void Initialize(ReaderBudget budget, PdfAsyncLexer input, long start, long length)
        {
            this.budget = budget; this.input = input; this.start = start; this.length = length;
            Consumed = 0;
            invalid = false;
        }
        internal sealed class Exhausted : IOException { }
        private bool invalid;
        internal long Consumed { get; private set; }
        internal Exception? SourceFailure { get; private set; }
        internal void Invalidate() { invalid = true; budget = null; input = null; SourceFailure = null; }
        public override bool CanRead => !invalid;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => Consumed; set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (invalid) throw new ObjectDisposedException(nameof(AsyncFlateRange));
            var currentBudget = budget!;
            var currentInput = input!;
            currentBudget.Storage(512);
            try
            {
                try
                {
                    cancellationToken.ThrowIfCancellationRequested(); currentBudget.Check(start + Consumed);
                    if (buffer.IsEmpty) return 0;
                    if (Consumed == length) throw new Exhausted();
                    var count = (int)Math.Min(buffer.Length, length - Consumed);
                    for (var i = 0; i < count; i++)
                    {
                        var copied = currentInput.CopyMeteredBufferedBytes(start + Consumed, buffer.Span[i..count]);
                        if (copied > 0)
                        {
                            Consumed += copied;
                            i += copied - 1;
                            continue;
                        }
                        currentBudget.Work(1, start + Consumed);
                        var value = await currentInput.AtAsync(start + Consumed).ConfigureAwait(false);
                        buffer.Span[i] = (byte)value;
                        Consumed++;
                    }
                    return count;
                }
                catch (Exception error) { SourceFailure = error; throw; }
            }
            finally { currentBudget.ReleaseStorage(512); currentBudget = null!; currentInput = null!; }
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(Span<byte> buffer) => throw new NotSupportedException();
        public override int ReadByte() => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Invalidate(); base.Dispose(disposing); }
    }
}
