namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPngSample
{
    // A real sample destination that only accepts asynchronous output. The
    // bounded backing store remains private to the server-owned sample journey.
    private sealed class AsyncDestination(MemoryStream output) : Stream
    {
        internal bool AsynchronouslyDisposed { get; private set; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !AsynchronouslyDisposed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => throw new NotSupportedException("This destination accepts asynchronous output only.");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("This destination accepts asynchronous output only.");
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            ObjectDisposedException.ThrowIf(AsynchronouslyDisposed, this);
            return output.WriteAsync(buffer, token);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override Task FlushAsync(CancellationToken token)
        {
            ObjectDisposedException.ThrowIf(AsynchronouslyDisposed, this);
            return output.FlushAsync(token);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) throw new NotSupportedException("Use DisposeAsync for this destination.");
        }
        public override async ValueTask DisposeAsync()
        {
            if (AsynchronouslyDisposed) return;
            AsynchronouslyDisposed = true;
            await output.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }
    }
}
