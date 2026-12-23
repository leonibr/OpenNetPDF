using System.Security.Cryptography;

namespace PdfLibrary;

// Private staging only. Never takes ownership of the eventual output stream.
internal sealed class PdfLinearizationSpool : Stream
{
    private const int SegmentSize = 65536;
    private readonly PdfLinearizationBudget budget;
    private readonly bool asynchronous;
    private readonly bool countOnly;
    private readonly long maximum;
    private byte[][] segments = [];
    private int segmentCount;
    private long tableStorage, held, length, position;
    private IPdfScratchLease? lease;
    private Stream? external;
    private bool disposed;
    internal long BytesWritten { get; private set; }
    internal long BytesRead { get; private set; }
    internal long SeekCount { get; private set; }
    internal bool UsedExternalScratch => external is not null;
    internal bool IsCountOnly => countOnly;

    private PdfLinearizationSpool(PdfLinearizationBudget budget, bool asynchronous, bool countOnly = false)
    {
        this.budget = budget; this.asynchronous = asynchronous; this.countOnly = countOnly;
        maximum = budget.Settings.ScratchBytes;
        held = 256;
    }

    // Baseline planning owns only typed object/slot metadata. Virtual byte
    // positions must never allocate payload segments or call a host factory.
    internal static PdfLinearizationSpool CreateCounting(PdfLinearizationBudget budget)
    {
        budget.Reserve(256);
        try { return new PdfLinearizationSpool(budget, false, countOnly: true); }
        catch { budget.Release(256); throw; }
    }

    internal void AdvanceCount(long count)
    {
        Active();
        if (!countOnly) throw new InvalidOperationException("Virtual positions require a count-only spool.");
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(count));
        if (count > uint.MaxValue - position) throw budget.Unsupported("I54-offset-profile");
        budget.Work(checked(count + 1));
        position += count; length = Math.Max(length, position);
    }

    internal static PdfLinearizationSpool Create(PdfLinearizationBudget budget, Stream destination)
    {
        budget.Reserve(256);
        PdfLinearizationSpool result;
        try { result = new PdfLinearizationSpool(budget, false); }
        catch { budget.Release(256); throw; }
        try
        {
            if (budget.Settings.Factory is { } factory)
            {
                budget.Work(2); budget.Check();
                var lease = factory.Create(new PdfScratchRequest(result.maximum), budget.Token);
                result.Accept(lease, destination); budget.Check();
            }
            return result;
        }
        catch (Exception primary) { result.CloseWithPrimary(primary); throw; }
    }

    internal static async ValueTask<PdfLinearizationSpool> CreateAsync(PdfLinearizationBudget budget, Stream destination)
    {
        budget.Reserve(256);
        PdfLinearizationSpool result;
        try { result = new PdfLinearizationSpool(budget, true); }
        catch { budget.Release(256); throw; }
        try
        {
            if (budget.Settings.AsyncFactory is { } factory)
            {
                budget.Work(2); budget.Check();
                var lease = await factory.CreateAsync(new PdfScratchRequest(result.maximum), budget.Token).ConfigureAwait(false);
                result.Accept(lease, destination); budget.Check();
            }
            return result;
        }
        catch (Exception primary) { await result.CloseWithPrimaryAsync(primary).ConfigureAwait(false); throw; }
    }

    private static ArgumentException Contract() => new("Scratch factory returned an invalid exclusive lease.", "ScratchFactory");
    private void Accept(IPdfScratchLease? acquired, Stream destination)
    {
        if (acquired is null) throw Contract();
        // As with reader scratch, a throwing identity getter or caller alias does
        // not transfer ownership. After identity succeeds all failures retire it.
        var stream = acquired.Stream;
        if (stream is null || ReferenceEquals(stream, destination)) throw Contract();
        lease = acquired; external = stream;
        budget.Check(); budget.Work(6);
        if (acquired.MaximumBytes != maximum || !stream.CanRead || !stream.CanWrite || !stream.CanSeek
            || stream.Position != 0 || stream.Length != 0) throw Contract();
        budget.Check();
    }

    public override bool CanRead => !disposed && !countOnly;
    public override bool CanWrite => !disposed;
    public override bool CanSeek => !disposed;
    public override long Length { get { Active(); return length; } }
    public override long Position
    {
        get { Active(); return position; }
        set
        {
            Active(); if (value < 0 || value > length) throw new ArgumentOutOfRangeException(nameof(value));
            if (value == position) return;
            budget.Work(1);
            if (external is { } stream)
            {
                if (stream.Seek(value, SeekOrigin.Begin) != value) throw Contract();
                budget.Check();
            }
            if (!countOnly) SeekCount++;
            position = value;
        }
    }
    private void Active() { if (disposed) throw new ObjectDisposedException(nameof(PdfLinearizationSpool)); }
    private void DemandWrite(int count)
    {
        Active();
        if (count > maximum - position) throw budget.Limit("MaxLinearizationScratchBytes");
    }
    private void EnsureSegment(int index)
    {
        if (index < segmentCount) return;
        if (index != segmentCount) throw new InvalidOperationException("Sparse staging writes are not supported.");
        if (segmentCount == segments.Length)
        {
            int capacity = segments.Length == 0 ? 4 : checked(segments.Length * 2);
            long nextStorage = checked(64L + 8L * capacity);
            budget.Reserve(nextStorage, wipe: true); held += nextStorage;
            byte[][]? replacement = null;
            try
            {
                budget.Work(segmentCount + (long)capacity);
                replacement = new byte[capacity][];
                segments.AsSpan(0, segmentCount).CopyTo(replacement);
            }
            catch { budget.Release(nextStorage); held -= nextStorage; throw; }
            Array.Clear(segments); segments = replacement;
            budget.Release(tableStorage); held -= tableStorage; tableStorage = nextStorage;
        }
        const long bytes = SegmentSize + 64L;
        budget.Reserve(bytes, wipe: true); held += bytes;
        try { segments[segmentCount] = new byte[SegmentSize]; segmentCount++; }
        catch { budget.Release(bytes); held -= bytes; throw; }
    }
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (countOnly) { AdvanceCount(buffer.Length); return; }
        DemandWrite(buffer.Length);
        if (external is not null && asynchronous) throw new InvalidOperationException("Async staging requires awaited writes.");
        while (!buffer.IsEmpty)
        {
            int count = Math.Min(1024, buffer.Length); budget.Work(count + 1L);
            if (external is { } stream) { stream.Write(buffer[..count]); budget.Check(); }
            else
            {
                int index = checked((int)(position / SegmentSize)), offset = (int)(position % SegmentSize);
                EnsureSegment(index); count = Math.Min(count, SegmentSize - offset);
                buffer[..count].CopyTo(segments[index].AsSpan(offset));
            }
            position += count; length = Math.Max(length, position); BytesWritten += count;
            buffer = buffer[count..];
        }
        ValidateExternalPosition();
    }
    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (countOnly) { cancellationToken.ThrowIfCancellationRequested(); AdvanceCount(buffer.Length); return; }
        DemandWrite(buffer.Length); cancellationToken.ThrowIfCancellationRequested();
        if (external is null) { Write(buffer.Span); return; }
        while (!buffer.IsEmpty)
        {
            int count = Math.Min(1024, buffer.Length); budget.Work(count + 1L);
            await external.WriteAsync(buffer[..count], budget.Token).ConfigureAwait(false); budget.Check();
            position += count; length = Math.Max(length, position); BytesWritten += count; buffer = buffer[count..];
        }
        ValidateExternalPosition();
    }
    private void ValidateExternalPosition()
    {
        if (external is null) return;
        budget.Work(2);
        if (external.Position != position || external.Length != length) throw Contract();
        budget.Check();
    }
    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override int Read(Span<byte> buffer)
    {
        Active();
        if (countOnly) throw new NotSupportedException("Count-only staging retains no payload bytes.");
        if (external is not null && asynchronous) throw new InvalidOperationException("Async staging requires awaited reads.");
        int total = 0;
        while (!buffer.IsEmpty && position < length)
        {
            int count = (int)Math.Min(Math.Min(1024, buffer.Length), length - position);
            budget.Work(count + 1L);
            if (external is { } stream)
            {
                int read = stream.Read(buffer[..count]); budget.Check();
                if (read <= 0 || read > count) throw new IOException("Scratch returned an invalid read count.");
                count = read;
            }
            else
            {
                int index = (int)(position / SegmentSize), offset = (int)(position % SegmentSize);
                count = Math.Min(count, SegmentSize - offset);
                segments[index].AsSpan(offset, count).CopyTo(buffer);
            }
            position += count; total += count; BytesRead += count; buffer = buffer[count..];
        }
        ValidateExternalPosition(); return total;
    }
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Active(); cancellationToken.ThrowIfCancellationRequested();
        if (countOnly) throw new NotSupportedException("Count-only staging retains no payload bytes.");
        if (external is null) return Read(buffer.Span);
        int total = 0;
        while (!buffer.IsEmpty && position < length)
        {
            int count = (int)Math.Min(Math.Min(1024, buffer.Length), length - position); budget.Work(count + 1L);
            int read = await external.ReadAsync(buffer[..count], budget.Token).ConfigureAwait(false); budget.Check();
            if (read <= 0 || read > count) throw new IOException("Scratch returned an invalid read count.");
            position += read; total += read; BytesRead += read; buffer = buffer[read..];
        }
        ValidateExternalPosition(); return total;
    }
    public override long Seek(long offset, SeekOrigin origin)
    {
        long target = origin switch
        {
            SeekOrigin.Begin => offset, SeekOrigin.Current => checked(position + offset),
            SeekOrigin.End => checked(length + offset), _ => throw new ArgumentOutOfRangeException(nameof(origin))
        };
        Position = target; return target;
    }
    public override void SetLength(long value) => throw new NotSupportedException("Staging uses bounded append/overwrite only.");
    public override void Flush()
    {
        Active(); budget.Work(1);
        if (external is not null && asynchronous) throw new InvalidOperationException("Async staging requires awaited flush.");
        external?.Flush(); budget.Check();
    }
    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        Active(); cancellationToken.ThrowIfCancellationRequested(); budget.Work(1);
        if (external is not null) await external.FlushAsync(budget.Token).ConfigureAwait(false);
        budget.Check();
    }
    private void ClearMemory()
    {
        for (int i = 0; i < segmentCount; i++) CryptographicOperations.ZeroMemory(segments[i]);
        Array.Clear(segments); segments = []; segmentCount = 0; tableStorage = 0;
        budget.Release(held); held = 0; length = position = 0;
    }
    internal void CloseWithPrimary(Exception? primary)
    {
        try { Dispose(); }
        catch (Exception) when (primary is not null) { MarkCleanup(primary); }
    }
    internal async ValueTask CloseWithPrimaryAsync(Exception? primary)
    {
        try { await DisposeAsync().ConfigureAwait(false); }
        catch (Exception) when (primary is not null) { MarkCleanup(primary); }
    }
    private static void MarkCleanup(Exception primary)
    { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
    protected override void Dispose(bool disposing)
    {
        if (!disposing || disposed) return;
        disposed = true;
        var owned = lease; lease = null; external = null;
        try { owned?.Dispose(); }
        finally { ClearMemory(); base.Dispose(disposing); }
    }
    public override async ValueTask DisposeAsync()
    {
        if (disposed) return;
        disposed = true;
        var owned = lease; lease = null; external = null;
        try { if (owned is not null) await owned.DisposeAsync().ConfigureAwait(false); }
        finally { ClearMemory(); GC.SuppressFinalize(this); }
    }
}
