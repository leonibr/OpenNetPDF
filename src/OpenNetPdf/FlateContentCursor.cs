using System.Security.Cryptography;

namespace OpenNetPdf;

internal interface IVectorTokenCursor
{
    PdfLexer.Token Next();
    bool HasSourceOffsets { get; }
}

internal readonly record struct TiffPrediction(int Bits, long Colors, long Samples, int RowBytes, int Predictor = 2, int Stride = 1);

// A forward-only decoded cursor; all diagnostics identify the encoded stream origin.
internal sealed class FlateContentCursor : DecodedVectorTokenCursor, IDisposable
{
    private readonly EncodedRange range;
    private readonly PortableZlibDecoderStream codec;
    private readonly byte[] decoded = new byte[1024];
    private readonly byte[] quarantine = new byte[1];
    private int position, count;
    private long accepted;
    private long reconstructed;
    private readonly TiffPrediction? prediction;
    private byte[]? previousRow;
    private byte[]? currentRow;
    private int rowPosition, rowCount;
    private long lifetimeRemaining;
    private long allowance;
    private string limit;
    private bool complete;
    internal override long Accepted => accepted + reconstructed;
    internal override void SetLifetimeAllowance(long amount)
    {
        lifetimeRemaining = amount;
        allowance = Math.Min(budget.Limits.MaxContentBytesPerStream, amount);
        limit = amount < budget.Limits.MaxContentBytesPerStream ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream";
    }

    internal static void CheckHost(ReaderBudget budget, long origin)
    {
        budget.Check(origin);
    }

    internal FlateContentCursor(ReaderBudget budget, PdfLexer lexer, long start, long length, long lifetimeRemaining,
        TiffPrediction? prediction = null) : base(budget, start)
    {
        this.prediction = prediction; this.lifetimeRemaining = lifetimeRemaining;
        if (prediction is { } setup)
        {
            previousRow = new byte[setup.RowBytes];
            currentRow = new byte[setup.RowBytes];
        }
        allowance = Math.Min(budget.Limits.MaxContentBytesPerStream, lifetimeRemaining);
        limit = lifetimeRemaining < budget.Limits.MaxContentBytesPerStream ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream";
        range = new EncodedRange(budget, lexer, start, length);
        try { codec = new PortableZlibDecoderStream(range, leaveOpen: false, checkpoint: () => budget.Check(start)); }
        catch
        {
            try { range.Dispose(); } catch { }
            ClearPlaintext(); throw;
        }
    }

    private static PdfException Unsupported(long origin)
        => new("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);

    // Only the plain binary consumer calls this after its declared final extent.
    internal void RequirePlainExactEnd()
    {
        budget.Work(1, origin);
        if (PeekInflated(exactFinalProbe: true) >= 0) throw budget.Malformed(origin);
    }
    internal void RequireImageExactEnd()
    {
        if(prediction is null) RequirePlainExactEnd(); else RequirePredictedExactEnd();
    }

    // Reconstructed output is final; inflated prediction input keeps its ordinary quotas.
    internal void RequirePredictedExactEnd()
    {
        budget.Work(1, origin);
        if (rowPosition < rowCount) throw budget.Malformed(origin);
        if (PeekInflated() >= 0) throw budget.Malformed(origin);
    }

    private int PeekInflated(bool exactFinalProbe = false)
    {
        if (position < count) return decoded[position];
        if (complete) return -1;
        budget.Work(1, origin);
        int returned;
        var remaining = prediction is null ? allowance - accepted
            : Math.Min(budget.Limits.MaxContentBytesPerStream - accepted, lifetimeRemaining - accepted - reconstructed);
        var ownerRemaining = remaining;
        remaining = budget.DecodeAllowance(remaining);
        try
        {
            returned = remaining == 0 || exactFinalProbe ? codec.Read(quarantine, 0, 1)
                : codec.Read(decoded, 0, (int)Math.Min(1024, remaining));
        }
        catch (EncodedRange.Exhausted) { throw budget.Malformed(origin); }
        catch (InvalidDataException error) when (!ReferenceEquals(error, range.SourceFailure)) { throw budget.Malformed(origin); }
        if (returned > 0) budget.AttachmentProduced(accepted + returned, prediction is null, origin);
        budget.Check(origin);
        if (returned > 0) budget.Work(returned, origin);
        if (exactFinalProbe && returned > 0) throw budget.Malformed(origin);
        if (remaining == 0 && returned > 0) throw budget.DecodeLimit(prediction is null ? limit
            : lifetimeRemaining - accepted - reconstructed == 0 ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", ownerRemaining, origin);
        if (returned == 0)
        {
            if (range.Consumed != range.Length) throw Unsupported(origin);
            complete = true; return -1;
        }
        budget.AcceptDecoded(returned, origin);
        accepted += returned;
        count = returned; position = 0;
        return decoded[0];
    }

    protected override int Peek()
    {
        if (prediction is not { } setup) return PeekInflated();
        if (rowPosition < rowCount) return currentRow![rowPosition];
        if (PeekInflated() < 0) return -1;
        var tag = 0;
        if (setup.Predictor >= 10)
        {
            budget.Work(1, origin);
            tag = PeekInflated(); position++;
            if (tag is < 0 or > 4) throw budget.Malformed(origin);
            (previousRow, currentRow) = (currentRow, previousRow);
        }
        for (var i = 0; i < setup.RowBytes; i++)
        {
            var value = PeekInflated();
            if (value < 0) throw budget.Malformed(origin);
            budget.Work(1, origin); currentRow![i] = (byte)value; position++;
        }
        if (setup.RowBytes > budget.Limits.MaxContentBytesPerStream - reconstructed)
            throw budget.Limit("MaxContentBytesPerStream", origin);
        if (setup.RowBytes > lifetimeRemaining - accepted - reconstructed)
            throw budget.Limit("MaxLifetimeContentBytes", origin);
        budget.AcceptDecoded(setup.RowBytes, origin);
        reconstructed += setup.RowBytes;
        if (setup.Predictor >= 10)
        {
            for (var i = 0; i < setup.RowBytes; i++)
            {
                budget.Work(1, origin);
                var value = currentRow![i];
                var left = 0; var upper = 0;
                if (tag is 1 or 3 or 4 && i >= setup.Stride) { budget.Work(1, origin); left = currentRow[i - setup.Stride]; }
                if (tag is 2 or 3 or 4) { budget.Work(1, origin); upper = previousRow![i]; }
                var prior = tag == 3 ? (left + upper) / 2 : tag == 1 ? left : upper;
                if (tag == 4)
                {
                    var corner = 0;
                    if (i >= setup.Stride) { budget.Work(1, origin); corner = previousRow![i - setup.Stride]; }
                    var estimate = left + upper - corner;
                    var dl = Math.Abs(estimate - left); var du = Math.Abs(estimate - upper); var dc = Math.Abs(estimate - corner);
                    prior = dl <= du && dl <= dc ? left : du <= dc ? upper : corner;
                }
                budget.Work(1, origin); currentRow[i] = (byte)((value + prior) & 255);
                if (budget.AttachmentProduction is not null)
                    budget.AttachmentProduced(reconstructed - setup.RowBytes + i + 1, true, origin);
            }
        }
        else for (long sample = 0; sample < setup.Samples; sample++)
        {
            budget.Work(1, origin);
            var value = ReadSample(sample, setup.Bits);
            var left = sample >= setup.Colors ? ReadSample(sample - setup.Colors, setup.Bits) : 0;
            WriteSample(sample, setup.Bits, (value + left) & ((1 << setup.Bits) - 1));
        }
        budget.AttachmentProduced(reconstructed, true, origin);
        rowPosition = 0; rowCount = setup.RowBytes;
        return currentRow![0];
    }

    private int ReadSample(long sample, int bits)
    {
        var value = 0;
        for (var bit = 0; bit < bits; bit++)
        {
            budget.Work(1, origin);
            var offset = sample * bits + bit;
            value = (value << 1) | ((currentRow![(int)(offset / 8)] >> (7 - (int)(offset % 8))) & 1);
        }
        return value;
    }

    private void WriteSample(long sample, int bits, int value)
    {
        for (var bit = 0; bit < bits; bit++)
        {
            budget.Work(1, origin);
            var offset = sample * bits + bit;
            var index = (int)(offset / 8); var mask = 1 << (7 - (int)(offset % 8));
            currentRow![index] = (byte)((currentRow[index] & ~mask) | (((value >> (bits - bit - 1)) & 1) * mask));
            if ((offset & 7) == 7 && budget.AttachmentProduction is not null)
                budget.AttachmentProduced(reconstructed - prediction!.Value.RowBytes + (offset + 1) / 8, true, origin);
        }
    }

    protected override int Take() { var value = Peek(); if (value >= 0) { budget.Work(1, origin); if (prediction is null) position++; else rowPosition++; } return value; }

    public void Dispose()
    {
        try { codec.Dispose(); }
        finally { ClearPlaintext(); }
    }

    private void ClearPlaintext()
    {
        CryptographicOperations.ZeroMemory(decoded);
        CryptographicOperations.ZeroMemory(quarantine);
        CryptographicOperations.ZeroMemory(previousRow.AsSpan());
        CryptographicOperations.ZeroMemory(currentRow.AsSpan());
        previousRow = currentRow = null;
        position = count = rowPosition = rowCount = 0; complete = true;
    }

    private sealed class EncodedRange(ReaderBudget budget, PdfLexer lexer, long start, long length) : Stream
    {
        internal sealed class Exhausted : IOException;
        internal long Consumed { get; private set; }
        internal Exception? SourceFailure { get; private set; }
        private bool disposed;
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                budget.Check(start);
                if (buffer.Length == 0) return 0;
                if (Consumed == length) throw new Exhausted();
                budget.Work(1, start + Consumed);
                buffer[0] = (byte)lexer.At(start + Consumed); Consumed++;
            }
            catch (Exception error) { SourceFailure = error; throw; }
            return 1;
        }
        protected override void Dispose(bool disposing) { disposed = true; base.Dispose(disposing); }
        public override bool CanRead => !disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get => Consumed; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
