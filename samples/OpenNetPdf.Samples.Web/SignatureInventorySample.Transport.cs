namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureInventorySample
{
    // These private providers cannot select host paths or spill to disk. The
    // caller owns the fixed fixture bytes; the input only borrows them.
    internal sealed class Input(byte[] bytes, bool asynchronousOnly, bool seekable) : Stream
    {
        private MemoryStream? memory = new(bytes, writable: false);
        internal bool Closed => memory is null;
        internal bool Seekable => seekable;
        internal int SyncReads, AsyncReads;
        internal bool AsyncDisposed;
        private MemoryStream Live => memory ?? throw new ObjectDisposedException(nameof(Input));
        public override bool CanRead => !Closed;
        public override bool CanWrite => false;
        public override bool CanSeek => seekable && !Closed;
        public override long Length => seekable ? Live.Length : throw new NotSupportedException();
        public override long Position { get => seekable ? Live.Position : throw new NotSupportedException(); set { if (!seekable) throw new NotSupportedException(); Live.Position = value; } }
        private void Sync() { if (asynchronousOnly) throw new NotSupportedException("This source requires async reads and disposal."); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) { Sync(); SyncReads++; return Live.Read(buffer[..Math.Min(buffer.Length, 37)]); }
        public override int ReadByte() { Sync(); SyncReads++; return Live.ReadByte(); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { AsyncReads++; return await Live.ReadAsync(buffer[..Math.Min(buffer.Length, 37)], cancellationToken).ConfigureAwait(false); }
        public override long Seek(long offset, SeekOrigin origin) => seekable ? Live.Seek(offset, origin) : throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && memory is { } closing) { Sync(); try { closing.Dispose(); } finally { memory = null; } }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            var closing = memory; memory = null; AsyncDisposed = true;
            if (closing is not null) await closing.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }
    }

    internal sealed class ScratchFactory(bool nonempty, int capacity = SourceLimit) : IPdfScratchFactory, IPdfAsyncScratchFactory
    {
        private readonly int capacityLimit = capacity is >= 1 and <= 262144 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity));
        internal ScratchLease? Last;
        private int syncCreates, asyncCreates;
        private int Grant(PdfScratchRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.MaximumBytes < 1 || request.MaximumBytes > capacityLimit) throw new InvalidOperationException("The fixed scratch grant exceeded its capacity policy.");
            return checked((int)request.MaximumBytes);
        }
        public IPdfScratchLease Create(PdfScratchRequest request, CancellationToken cancellationToken)
        { syncCreates++; return Last = new(Grant(request, cancellationToken), false, nonempty); }
        public ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken cancellationToken)
        { asyncCreates++; return ValueTask.FromResult<IPdfScratchLease>(Last = new(Grant(request, cancellationToken), true, nonempty)); }
        internal async ValueTask Close()
        {
            if (Last is not { } lease) return;
            if (lease.Asynchronous) await lease.DisposeAsync().ConfigureAwait(false); else lease.Dispose();
        }
        internal object Facts() => new { syncCreates, asyncCreates, created = Last is not null, closed = Last?.Closed,
            asynchronous = Last?.Asynchronous, asyncDisposed = Last?.AsyncDisposed, maximumBytes = Last?.MaximumBytes,
            reads = Last?.Owned.Reads, asyncReads = Last?.Owned.AsyncReads, writes = Last?.Owned.Writes,
            asyncWrites = Last?.Owned.AsyncWrites, bytesWritten = Last?.Owned.BytesWritten, seeks = Last?.Owned.Seeks };
    }

    internal sealed class ScratchLease : IPdfScratchLease
    {
        internal readonly bool Asynchronous;
        internal readonly ScratchStream Owned;
        internal bool Closed => Owned.Closed;
        internal bool AsyncDisposed;
        internal ScratchLease(int capacity, bool asynchronous, bool nonempty)
        { MaximumBytes = capacity; Asynchronous = asynchronous; Owned = new(capacity, asynchronous, nonempty); }
        public long MaximumBytes { get; }
        public Stream Stream => Closed ? throw new ObjectDisposedException(nameof(ScratchLease)) : Owned;
        public void Dispose() => Owned.Dispose();
        public async ValueTask DisposeAsync() { AsyncDisposed = true; await Owned.DisposeAsync().ConfigureAwait(false); }
    }

    internal sealed class ScratchStream : Stream
    {
        private MemoryStream? memory;
        private byte[]? bytes;
        private readonly int capacity;
        private readonly bool asynchronousOnly;
        internal int Reads, AsyncReads, Writes, AsyncWrites, Seeks;
        internal long BytesWritten;
        internal bool Closed => memory is null;
        internal ScratchStream(int capacity, bool asynchronousOnly, bool nonempty)
        {
            this.capacity = capacity; this.asynchronousOnly = asynchronousOnly;
            bytes = new byte[capacity]; memory = new(bytes, writable: true); memory.SetLength(nonempty ? 1 : 0);
        }
        private MemoryStream Live => memory ?? throw new ObjectDisposedException(nameof(ScratchStream));
        private void Sync() { if (asynchronousOnly) throw new NotSupportedException("This scratch requires async byte I/O and disposal."); }
        private void Bound(long value) { if (value < 0 || value > capacity) throw new IOException("The fixed scratch capacity was exceeded."); }
        private void WriteBound(int count) => Bound(checked(Live.Position + count));
        public override bool CanRead => !Closed;
        public override bool CanWrite => !Closed;
        public override bool CanSeek => !Closed;
        public override long Length => Live.Length;
        public override long Position { get => Live.Position; set { Bound(value); Seeks++; Live.Position = value; } }
        public override long Seek(long offset, SeekOrigin origin)
        {
            long start = origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Live.Position, SeekOrigin.End => Live.Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) };
            long target = checked(start + offset); Bound(target); Seeks++; Live.Position = target; return target;
        }
        public override void SetLength(long value) { Bound(value); Live.SetLength(value); }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) { Sync(); Reads++; return Live.Read(buffer); }
        public override int ReadByte() { Sync(); Reads++; return Live.ReadByte(); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { AsyncReads++; return await Live.ReadAsync(buffer, cancellationToken).ConfigureAwait(false); }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer) { Sync(); WriteBound(buffer.Length); Writes++; Live.Write(buffer); BytesWritten += buffer.Length; }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { WriteBound(buffer.Length); AsyncWrites++; await Live.WriteAsync(buffer, cancellationToken).ConfigureAwait(false); BytesWritten += buffer.Length; }
        public override void Flush() { Sync(); Live.Flush(); }
        public override async Task FlushAsync(CancellationToken cancellationToken) => await Live.FlushAsync(cancellationToken).ConfigureAwait(false);
        protected override void Dispose(bool disposing)
        {
            if (disposing && memory is { } closing)
            {
                Sync(); try { closing.Dispose(); }
                finally { memory = null; if (bytes is { } owned) Array.Clear(owned); bytes = null; }
            }
            base.Dispose(disposing);
        }
        public override async ValueTask DisposeAsync()
        {
            var closing = memory; memory = null;
            try { if (closing is not null) await closing.DisposeAsync().ConfigureAwait(false); }
            finally { if (bytes is { } owned) Array.Clear(owned); bytes = null; }
            GC.SuppressFinalize(this);
        }
    }
}
