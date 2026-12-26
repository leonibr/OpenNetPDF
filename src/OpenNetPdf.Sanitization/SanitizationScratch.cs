using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed class SanitizationScratch : Stream
{
    private const int BufferSize = 1024;
    private readonly IPdfScratchLease lease;
    private readonly Stream inner;
    private readonly SanitizationBudget budget;
    private readonly long maximum;
    private readonly bool asynchronous;
    private byte[]? buffer;
    private long extent;
    private bool closed;

    private SanitizationScratch(IPdfScratchLease lease, Stream inner, SanitizationBudget budget,
        long maximum, bool asynchronous, byte[] buffer)
        => (this.lease, this.inner, this.budget, this.maximum, this.asynchronous, this.buffer)
            = (lease, inner, budget, maximum, asynchronous, buffer);

    internal static async ValueTask<SanitizationScratch> Create(PdfSanitizationOptions options,
        SanitizationBudget budget, PdfRedactionCandidate candidate, Stream destination, bool asynchronous)
    {
        budget.Reserve(512 + BufferSize);
        IPdfScratchLease? lease = asynchronous
            ? await options.AsyncScratchFactory!.CreateAsync(new(budget.MaxScratchBytes), budget.Token).ConfigureAwait(false)
            : options.ScratchFactory!.Create(new(budget.MaxScratchBytes), budget.Token);
        SanitizationScratch? scratch = null;
        byte[]? buffer = null;
        Exception? primary = null;
        try
        {
            budget.Check();
            if (lease is null) throw new ArgumentException("Scratch factory returned no lease.", "ScratchFactory");
            var stream = lease.Stream;
            var maximum = lease.MaximumBytes;
            if (stream is not null && (candidate.IsSanitizationScratchAlias(stream) || ReferenceEquals(stream, destination)))
            {
                lease = null;
                throw new ArgumentException("Scratch must not alias source or destination.", "ScratchFactory");
            }
            if (stream is null || !stream.CanRead || !stream.CanWrite || !stream.CanSeek || maximum <= 0
                || maximum > budget.MaxScratchBytes || stream.Length != 0 || stream.Position != 0)
                throw new ArgumentException("Scratch must be empty, readable, writable, seekable and bounded.", "ScratchFactory");

            buffer = new byte[BufferSize];
            budget.Work(BufferSize);
            int read = asynchronous
                ? await stream.ReadAsync(buffer.AsMemory(0, 1), budget.Token).ConfigureAwait(false)
                : stream.Read(buffer, 0, 1);
            budget.Check();
            if (read != 0) throw new ArgumentException("Empty scratch returned content.", "ScratchFactory");
            stream.Position = 0;
            scratch = new(lease, stream, budget, maximum, asynchronous, buffer);
            buffer = null;
            lease = null;
            return scratch;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (primary is not null)
            {
                try
                {
                    if (scratch is not null) await scratch.DisposeAsync().ConfigureAwait(false);
                    else if (lease is not null)
                    {
                        if (buffer is not null) CryptographicOperations.ZeroMemory(buffer);
                        if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false);
                        else lease.Dispose();
                    }
                }
                catch { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
                finally
                {
                    if (scratch is null)
                    {
                        if (buffer is not null) CryptographicOperations.ZeroMemory(buffer);
                        budget.Release(512 + BufferSize);
                    }
                }
            }
        }
    }

    public override bool CanRead => !closed;
    public override bool CanSeek => !closed;
    public override bool CanWrite => !closed;
    public override long Length { get { Active(); return inner.Length; } }
    public override long Position
    {
        get { Active(); return inner.Position; }
        set
        {
            Active(); budget.Work(1);
            if (value < 0 || value > extent) throw new IOException("Scratch seek exceeds staged extent.");
            inner.Position = value;
        }
    }

    public override long Seek(long offset, SeekOrigin origin)
    {
        long basis = origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Position,
            SeekOrigin.End => Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
        Position = checked(basis + offset);
        return Position;
    }

    public override void SetLength(long value)
    {
        Active();
        if (value < 0 || value > maximum) throw budget.Limit("MaxScratchBytes");
        if (value > budget.MaxOutputBytes) throw budget.Limit("MaxOutputBytes");
        if (value > budget.MaxRewrittenBytes) throw budget.Limit("MaxRewrittenBytes");
        budget.Work(1); inner.SetLength(value); extent = Math.Max(extent, value);
    }

    private void AdmitWrite(int count)
    {
        Active();
        long position = inner.Position;
        if (position < 0 || count > maximum - position) throw budget.Limit("MaxScratchBytes");
        if (count > budget.MaxOutputBytes - position) throw budget.Limit("MaxOutputBytes");
        if (count > budget.MaxRewrittenBytes - position) throw budget.Limit("MaxRewrittenBytes");
        budget.Work(checked(3L * count + 1)); // Candidate write and prepaid scratch retirement.
        extent = Math.Max(extent, checked(position + count));
    }

    public override void Write(byte[] bytes, int offset, int count) => Write(bytes.AsSpan(offset, count));
    public override void Write(ReadOnlySpan<byte> bytes)
    { AdmitWrite(bytes.Length); inner.Write(bytes); budget.Check(); }
    public override Task WriteAsync(byte[] bytes, int offset, int count, CancellationToken token)
        => WriteAsync(bytes.AsMemory(offset, count), token).AsTask();
    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken token = default)
    { AdmitWrite(bytes.Length); await inner.WriteAsync(bytes, budget.Token).ConfigureAwait(false); budget.Check(); }

    public override int Read(byte[] bytes, int offset, int count) => Read(bytes.AsSpan(offset, count));
    public override int Read(Span<byte> bytes)
    { Active(); budget.Work(bytes.Length); int count = inner.Read(bytes); budget.Check(); return count; }
    public override async ValueTask<int> ReadAsync(Memory<byte> bytes, CancellationToken token = default)
    { Active(); budget.Work(bytes.Length); int count = await inner.ReadAsync(bytes, budget.Token).ConfigureAwait(false); budget.Check(); return count; }
    public override Task<int> ReadAsync(byte[] bytes, int offset, int count, CancellationToken token)
        => ReadAsync(bytes.AsMemory(offset, count), token).AsTask();
    public override void Flush() { Active(); budget.Check(); inner.Flush(); budget.Check(); }
    public override async Task FlushAsync(CancellationToken token)
    { Active(); budget.Check(); await inner.FlushAsync(budget.Token).ConfigureAwait(false); budget.Check(); }

    internal async ValueTask CopyCandidate(Stream destination)
    {
        long remaining = Length;
        Position = 0;
        var copyBuffer = buffer!;
        while (remaining != 0)
        {
            int take = (int)Math.Min(BufferSize, remaining);
            int count = asynchronous
                ? await ReadAsync(copyBuffer.AsMemory(0, take), budget.Token).ConfigureAwait(false)
                : Read(copyBuffer, 0, take);
            if (count <= 0 || count > take) throw new IOException("Candidate scratch ended before its frozen extent.");
            budget.Work(count);
            if (asynchronous) await destination.WriteAsync(copyBuffer.AsMemory(0, count), budget.Token).ConfigureAwait(false);
            else destination.Write(copyBuffer, 0, count);
            budget.Check(); remaining -= count;
        }
        if (asynchronous) await destination.FlushAsync(budget.Token).ConfigureAwait(false);
        else destination.Flush();
        budget.Check();
    }

    public override async ValueTask DisposeAsync()
    {
        if (closed) return;
        closed = true;
        Exception? failure = null;
        try
        {
            if (extent != 0)
            {
                inner.Position = 0;
                long left = extent;
                while (left != 0)
                {
                    int count = (int)Math.Min(BufferSize, left);
                    if (asynchronous) await inner.WriteAsync(buffer!.AsMemory(0, count), CancellationToken.None).ConfigureAwait(false);
                    else inner.Write(buffer!, 0, count);
                    left -= count;
                }
                inner.SetLength(0);
                if (asynchronous) await inner.FlushAsync(CancellationToken.None).ConfigureAwait(false);
                else inner.Flush();
            }
        }
        catch (Exception error) { failure = error; }
        finally
        {
            if (buffer is not null) CryptographicOperations.ZeroMemory(buffer);
            try
            {
                if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false);
                else lease.Dispose();
            }
            catch (Exception error) { failure ??= error; }
            finally { buffer = null; budget.Release(512 + BufferSize); }
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        GC.SuppressFinalize(this);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var pending = DisposeAsync();
            if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous scratch disposal suspended.");
            pending.GetAwaiter().GetResult();
        }
        base.Dispose(disposing);
    }

    private void Active() => ObjectDisposedException.ThrowIf(closed, this);
}
