namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    // This is an explicitly supplied memory-backed external lease, not a disk
    // provider. Its async mode rejects synchronous payload I/O and disposal.
    private sealed class ScratchFactory(string mode = "normal", CancellationTokenSource? cancellation = null)
        : IPdfScratchFactory, IPdfAsyncScratchFactory
    {
        private readonly List<ScratchLease> leases = [];
        internal int SyncCreates, AsyncCreates;
        internal readonly IOException Failure = new("Fixed linearization scratch failure.");
        public IPdfScratchLease Create(PdfScratchRequest request, CancellationToken cancellationToken) {
            SyncCreates++; return CreateOwned(request, cancellationToken, false);
        }
        public async ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken cancellationToken) {
            await Task.Yield(); AsyncCreates++; return CreateOwned(request, cancellationToken, true);
        }
        private IPdfScratchLease CreateOwned(PdfScratchRequest request, CancellationToken token, bool asynchronous) {
            token.ThrowIfCancellationRequested();
            if (mode == "factory-failure") throw Failure;
            if (request.MaximumBytes is < 1 or > OutputLimit) throw new InvalidOperationException("The fixed scratch grant exceeds1MiB.");
            var lease = new ScratchLease((int)request.MaximumBytes, asynchronous, mode, Failure, cancellation);
            leases.Add(lease); return lease;
        }
        internal object Facts() => new { SyncCreates, AsyncCreates, leases = leases.Select(lease => lease.Facts()).ToArray(),
            implementation = "Explicit memory-backed external lease; no filesystem/network access or erasure guarantee." };
        internal async ValueTask Close(bool asynchronous) {
            foreach (var lease in leases) if (!lease.Closed) {
                if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false); else lease.Dispose();
            }
        }
    }
    private sealed class SyncOnlyFactory(ScratchFactory factory) : IPdfScratchFactory
    {
        public IPdfScratchLease Create(PdfScratchRequest request, CancellationToken cancellationToken)
            => factory.Create(request, cancellationToken);
    }
    private sealed class ScratchLease : IPdfScratchLease
    {
        private readonly ScratchStream stream;
        private readonly string mode;
        internal int DisposeCalls, AsyncDisposeCalls;
        internal ScratchLease(int capacity, bool asynchronous, string mode, IOException failure, CancellationTokenSource? cancellation) {
            this.mode = mode; MaximumBytes = mode == "zero-grant" ? 0 : capacity;
            stream = new(capacity, asynchronous, mode, failure, cancellation);
        }
        public Stream Stream => stream;
        internal bool Closed => stream.Closed;
        public long MaximumBytes { get; }
        public void Dispose() { DisposeCalls++; stream.Dispose(); }
        public async ValueTask DisposeAsync() { AsyncDisposeCalls++; await stream.DisposeAsync().ConfigureAwait(false); }
        internal object Facts() => new { MaximumBytes, mode, DisposeCalls, AsyncDisposeCalls, stream.Closed,
            stream.ReadBytes, stream.WrittenBytes, stream.Seeks, stream.AsyncReads, stream.AsyncWrites, stream.AsyncFlushes };
    }
    private sealed class ScratchStream : Stream
    {
        private byte[]? owned;
        private MemoryStream? memory;
        private readonly bool asynchronous;
        private readonly string mode;
        private readonly IOException failure;
        private readonly CancellationTokenSource? cancellation;
        internal bool Closed => memory is null;
        internal long ReadBytes, WrittenBytes, Seeks;
        internal int AsyncReads, AsyncWrites, AsyncFlushes;
        internal ScratchStream(int capacity, bool asynchronous, string mode, IOException failure, CancellationTokenSource? cancellation) {
            this.asynchronous = asynchronous; this.mode = mode; this.failure = failure; this.cancellation = cancellation;
            owned = new byte[capacity]; memory = new MemoryStream(owned, true); memory.SetLength(mode == "nonempty-scratch" ? 1 : 0);
        }
        private MemoryStream Live => memory ?? throw new ObjectDisposedException(nameof(ScratchStream));
        public override bool CanRead => !Closed && mode != "unreadable-scratch";
        public override bool CanWrite => !Closed && mode != "unwritable-scratch";
        public override bool CanSeek => !Closed && mode != "nonseekable-scratch";
        public override long Length => Live.Length;
        public override long Position { get => Live.Position; set { Seek(value, SeekOrigin.Begin); } }
        private void Sync() { if (asynchronous) throw new InvalidOperationException("Async scratch forbids synchronous byte I/O/disposal."); }
        private void Fault(string expected) {
            if (mode == expected || mode == "scratch-primary-cleanup" && (expected is "scratch-write-failure" or "scratch-dispose-failure")) throw failure;
        }
        public override long Seek(long offset, SeekOrigin origin) {
            Fault("scratch-seek-failure"); if (!CanSeek) throw new NotSupportedException(); Seeks++;
            long at = checked(offset + (origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => Live.Position,
                SeekOrigin.End => Live.Length, _ => throw new ArgumentOutOfRangeException(nameof(origin)) }));
            if (at < 0 || at > owned!.Length) throw failure; Live.Position = at; return at;
        }
        public override void SetLength(long value) { if (value < 0 || value > owned!.Length) throw failure; Live.SetLength(value); }
        private int ReadOwned(Span<byte> buffer) {
            Fault("scratch-read-failure"); if (!CanRead) throw new NotSupportedException();
            int n = Live.Read(buffer[..Math.Min(buffer.Length, 43)]); ReadBytes += n; return n;
        }
        private void WriteOwned(ReadOnlySpan<byte> buffer) {
            Fault("scratch-write-failure"); if (!CanWrite) throw new NotSupportedException();
            if (buffer.Length > owned!.Length - Live.Position) throw failure;
            Live.Write(buffer); WrittenBytes += buffer.Length;
            if (mode == "scratch-cancel") cancellation!.Cancel();
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer) { Sync(); return ReadOwned(buffer); }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer) { Sync(); WriteOwned(buffer); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncReads++; return ReadOwned(buffer.Span);
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => ReadAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncWrites++; WriteOwned(buffer.Span);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override void Flush() { Sync(); Fault("scratch-flush-failure"); }
        public override async Task FlushAsync(CancellationToken cancellationToken) {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncFlushes++; Fault("scratch-flush-failure");
        }
        private void CloseOwned() {
            var closing = memory; memory = null;
            try { closing?.Dispose(); } finally { if (owned is { } bytes) Array.Clear(bytes); owned = null; }
            Fault("scratch-dispose-failure");
        }
        protected override void Dispose(bool disposing) { if (disposing && !Closed) { Sync(); CloseOwned(); } base.Dispose(disposing); }
        public override ValueTask DisposeAsync() {
            if (!Closed) CloseOwned(); GC.SuppressFinalize(this); return ValueTask.CompletedTask;
        }
    }
}
