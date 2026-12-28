namespace OpenNetPdf;

// Unbounded suppliers provide one byte at a time so the trailer ends at the source cursor.
internal sealed class PortableZlibDecoderStream : Stream
{
    private Stream? source;
    private PortableZlibInflater? inflater;
    private Action? checkpoint;
    private readonly bool leaveOpen;
    private readonly byte[] encoded;
    private int position, available;
    internal int BufferedInput => available;
    private bool finished, disposed;

    internal PortableZlibDecoderStream(Stream source, bool leaveOpen, Action checkpoint, int inputCapacity = 1)
    {
        encoded = new byte[inputCapacity];
        this.leaveOpen = leaveOpen;
        Initialize(source, checkpoint);
    }

    internal void Reopen(Stream source, Action checkpoint)
    {
        if (!disposed) throw new InvalidOperationException("The decoder is still in use.");
        Initialize(source, checkpoint);
    }

    private void Initialize(Stream source, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (!source.CanRead) throw new ArgumentException("The source must be readable.", nameof(source));
        inflater = PortableZlibInflater.Rent(checkpoint);
        this.source = source;
        this.checkpoint = checkpoint;
        finished = disposed = false;
    }

    public override bool CanRead => !disposed;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

    public override int Read(byte[] buffer, int offset, int count)
    {
        ValidateBufferArguments(buffer, offset, count);
        return Read(buffer.AsSpan(offset, count));
    }

    public override int Read(Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (buffer.Length == 0) return 0;
        buffer = buffer[..Math.Min(buffer.Length, 1024)];
        var total = 0;
        while (!finished)
        {
            var status = Process(buffer[total..], out var written);
            total += written;
            if (status == PortableZlibStatus.Finished) { finished = true; break; }
            if (status == PortableZlibStatus.NeedOutput || total != 0) break;
            checkpoint!();
            // Supplier exceptions may represent a resumable filter-chain demand.
            // They must leave the engine and its partial bit fields intact.
            position = 0;
            available = source!.Read(encoded, 0, 1);
            checkpoint!();
            if (available == 0) throw Truncated();
        }
        return total;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
    {
        ValidateBufferArguments(buffer, offset, count);
        return ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        => ReadCoreAsync(buffer, cancellationToken, 1);

    internal ValueTask<int> ReadBufferedAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        => ReadCoreAsync(buffer, cancellationToken, encoded.Length);

    private async ValueTask<int> ReadCoreAsync(Memory<byte> buffer, CancellationToken cancellationToken, int readLength)
    {
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.Length == 0) return 0;
            buffer = buffer[..Math.Min(buffer.Length, 1024)];
            var total = 0;
            while (!finished)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var status = Process(buffer.Span[total..], out var written);
                total += written;
                if (status == PortableZlibStatus.Finished) { finished = true; break; }
                if (status == PortableZlibStatus.NeedOutput || total != 0) break;
                checkpoint!();
                position = 0;
                Memory<byte> borrowed = encoded.AsMemory(0, readLength);
                try { available = await source!.ReadAsync(borrowed, cancellationToken).ConfigureAwait(false); }
                finally { borrowed = default; }
                checkpoint!();
                if (available == 0) throw Truncated();
            }
            return total;
        }
        finally { buffer = default; }
    }

    private PortableZlibStatus Process(Span<byte> output, out int written)
    {
        var bytes = encoded.AsSpan(position, available);
        var status = inflater!.Process(bytes, output, out var consumed, out written);
        bytes[..consumed].Clear();
        position += consumed;
        available -= consumed;
        return status;
    }

    public override void Flush() => ObjectDisposedException.ThrowIf(disposed, this);
    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException();
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        => ValueTask.FromException(new NotSupportedException());

    protected override void Dispose(bool disposing)
    {
        if (!disposing || disposed) { base.Dispose(disposing); return; }
        var retiredSource = Retire();
        try { if (!leaveOpen) retiredSource?.Dispose(); }
        finally { base.Dispose(disposing); }
    }

    public override async ValueTask DisposeAsync()
    {
        if (disposed) return;
        Stream? retiredSource = Retire();
        try
        {
            if (!leaveOpen && retiredSource is not null) await retiredSource.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            retiredSource = null;
            GC.SuppressFinalize(this);
        }
    }

    private Stream? Retire()
    {
        disposed = true;
        var retiredSource = source;
        source = null;
        checkpoint = null;
        var retiredInflater = inflater;
        inflater = null;
        retiredInflater?.Return();
        Array.Clear(encoded);
        position = available = 0;
        return retiredSource;
    }

    private static InvalidDataException Truncated() => new("Truncated zlib data.");
}
