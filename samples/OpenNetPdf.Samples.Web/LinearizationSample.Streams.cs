namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    private sealed class Input(ReadOnlyMemory<byte> bytes, bool asynchronous) : Stream
    {
        private int position;
        internal bool Closed { get; private set; }
        internal bool AsyncDisposed { get; private set; }
        internal int AsyncReads { get; private set; }
        public override bool CanRead => !Closed;
        public override bool CanSeek => !Closed;
        public override bool CanWrite => false;
        public override long Length => bytes.Length;
        public override long Position { get => position; set {
            ObjectDisposedException.ThrowIf(Closed, this);
            if (value < 0 || value > bytes.Length) throw new ArgumentOutOfRangeException(nameof(value)); position = (int)value;
        } }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) {
            if (asynchronous) throw new InvalidOperationException("Async input forbids synchronous reads.");
            ObjectDisposedException.ThrowIf(Closed, this); int n = Math.Min(buffer.Length, bytes.Length - position);
            bytes.Span.Slice(position, n).CopyTo(buffer); position += n; return n;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); ObjectDisposedException.ThrowIf(Closed, this);
            int n = Math.Min(37, Math.Min(buffer.Length, bytes.Length - position));
            bytes.Span.Slice(position, n).CopyTo(buffer.Span); position += n; AsyncReads++; return n;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        protected override void Dispose(bool disposing) {
            if (asynchronous && !Closed) throw new InvalidOperationException("Async input requires DisposeAsync.");
            Closed = true; base.Dispose(disposing);
        }
        public override ValueTask DisposeAsync() { Closed = true; AsyncDisposed = true; GC.SuppressFinalize(this); return ValueTask.CompletedTask; }
        internal new async ValueTask Close() { if (!Closed) { if (asynchronous) await DisposeAsync().ConfigureAwait(false); else Dispose(); } }
        public override long Seek(long offset, SeekOrigin origin) {
            Position = checked(offset + (origin switch { SeekOrigin.Begin => 0L, SeekOrigin.Current => position,
                SeekOrigin.End => bytes.Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) })); return position;
        }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Destination(bool asynchronous, bool failing = false, bool failingDispose = false,
        bool seekable = false, bool initialPrefix = false) : Stream
    {
        private byte[]? owned = new byte[OutputLimit];
        internal byte[] Buffer => owned ?? throw new ObjectDisposedException(nameof(Destination));
        internal int Count { get; private set; } = initialPrefix ? 1 : 0;
        internal int SeekCalls { get; private set; }
        internal bool Closed { get; private set; }
        internal bool AsyncDisposed { get; private set; }
        internal int AsyncWrites { get; private set; }
        internal readonly IOException Failure = new("Fixed sample destination failure.");
        public override bool CanRead => false;
        public override bool CanSeek => seekable;
        public override bool CanWrite => !Closed;
        public override long Length => seekable ? Count : throw new NotSupportedException();
        public override long Position { get => seekable ? Count : throw new NotSupportedException(); set { SeekCalls++; throw Failure; } }
        private void Append(ReadOnlySpan<byte> bytes) {
            ObjectDisposedException.ThrowIf(Closed, this);
            if (failing && bytes.Length > 64 - Count) throw Failure;
            if (bytes.Length > OutputLimit - Count) throw new IOException("The fixed sample output buffer is full.");
            bytes.CopyTo(Buffer.AsSpan(Count)); Count += bytes.Length;
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer) {
            if (asynchronous) throw new InvalidOperationException("Async destination forbids synchronous writes."); Append(buffer);
        }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); Append(buffer.Span); AsyncWrites++;
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override void Flush() { if (asynchronous) throw new InvalidOperationException("Async destination forbids synchronous flush."); }
        public override Task FlushAsync(CancellationToken cancellationToken) { cancellationToken.ThrowIfCancellationRequested(); return Task.CompletedTask; }
        protected override void Dispose(bool disposing) {
            if (asynchronous && !Closed) throw new InvalidOperationException("Async destination requires DisposeAsync.");
            Closed = true; if (failingDispose) throw Failure; base.Dispose(disposing);
        }
        public override ValueTask DisposeAsync() {
            Closed = true; AsyncDisposed = true; GC.SuppressFinalize(this);
            return failingDispose ? ValueTask.FromException(Failure) : ValueTask.CompletedTask;
        }
        internal new async ValueTask Close() { if (!Closed) { if (asynchronous) await DisposeAsync().ConfigureAwait(false); else Dispose(); } }
        internal byte[] Take() { var result = Buffer; owned = null; return result; }
        internal void Clear() { if (owned is { } bytes) { Array.Clear(bytes); owned = null; } }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) { SeekCalls++; throw Failure; }
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
