using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R1AsyncStreamTests
{
    [Theory]
    [InlineData(false, PdfFontEmbeddingMode.Full)]
    [InlineData(false, PdfFontEmbeddingMode.Subset)]
    [InlineData(true, PdfFontEmbeddingMode.Full)]
    [InlineData(true, PdfFontEmbeddingMode.Subset)]
    public async Task FontSaveOpenAndTextExtractionUseAwaitedByteIoAndReleaseOwnedSources(
        bool nonseekable, PdfFontEmbeddingMode embedding)
    {
        var token = TestContext.Current.CancellationToken;
        await using var fontInput = new AsyncBytes(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf")), true, false);
        await using var builder = PdfDocumentBuilder.Create();
        var font = await builder.EmbedTrueTypeFontAsync(fontInput,
            new PdfFontOptions { EmbeddingMode = embedding, LeaveOpen = false }, token);
        Assert.True(fontInput.AsyncReads > 0);
        Assert.Equal(1, fontInput.AsyncDisposals);
        Assert.Equal(0, fontInput.SyncDisposals);
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = "R1 awaited IO" }, token);
        builder.AddPage(new PdfPageSize(100, 100)).DrawText(font, "R1 async", 10, 70, 12, token);
        await using var output = new AsyncBytes([], false, true);
        var report = await builder.SaveAsync(output, new PdfSaveOptions
        { LeaveOpen = true, MaxOutputBytes = 131072, ContentCompression = PdfContentCompression.Flate }, token);
        var pdf = output.Snapshot();
        Assert.Equal(pdf.Length, report.BytesWritten);
        Assert.True(output.AsyncWrites > 0);
        Assert.Equal(0, output.AsyncDisposals);
        await using var input = new AsyncBytes(pdf, !nonseekable, false);
        var scratch = new ScratchFactory();
        await using (var reader = await PdfDocument.OpenAsync(input, new PdfOpenOptions
        {
            LeaveOpen = false, MaxInputBytes = 131072, MaxScratchBytes = 131072,
            AsyncScratchFactory = scratch
        }, token))
        {
            Assert.Equal(1, reader.PageCount);
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, token).MediaBox);
            Assert.Equal("R1 awaited IO", reader.GetDocumentInfo(token)?.Title);
            var text = await reader.GetPageTextAsync(0, cancellationToken: token);
            Assert.Equal("R1 async", text.Text);
            Assert.Equal(8, text.Glyphs.Count);
            Assert.True(input.AsyncReads > 0);
            Assert.Equal(0, input.AsyncDisposals);
            Assert.Equal(nonseekable ? 1 : 0, scratch.Creates);
            if (nonseekable)
            {
                Assert.Equal(131072, scratch.Lease!.MaximumBytes);
                Assert.True(scratch.Lease.Bytes.AsyncWrites > 0);
                Assert.True(scratch.Lease.Bytes.AsyncReads > 0);
                Assert.Equal(0, scratch.Lease.AsyncDisposals);
            }
        }
        Assert.Equal(1, input.AsyncDisposals);
        Assert.Equal(0, input.SyncDisposals);
        if (nonseekable)
        {
            Assert.Equal(1, scratch.Lease!.AsyncDisposals);
            Assert.Equal(1, scratch.Lease.Bytes.AsyncDisposals);
            Assert.Equal(0, scratch.Lease.Bytes.SyncDisposals);
        }
    }

    private sealed class ScratchFactory : IPdfAsyncScratchFactory
    {
        internal int Creates;
        internal ScratchLease? Lease;
        public async ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            Creates++;
            return Lease = new ScratchLease(request.MaximumBytes);
        }
    }

    private sealed class ScratchLease(long maximum) : IPdfScratchLease
    {
        internal readonly AsyncBytes Bytes = new([], true, true, checked((int)maximum));
        internal int AsyncDisposals;
        public Stream Stream => Bytes;
        public long MaximumBytes => maximum;
        public void Dispose() => throw new InvalidOperationException("Lease requires asynchronous disposal in this workflow.");
        public async ValueTask DisposeAsync()
        {
            AsyncDisposals++;
            await Bytes.DisposeAsync();
        }
    }

    // External stream boundary: every byte operation must cross an actual await.
    // Seek/Position metadata remains synchronous under the existing Stream contract.
    private sealed class AsyncBytes : Stream
    {
        private readonly MemoryStream bytes;
        private readonly bool seekable, writable;
        private bool disposed;
        internal int AsyncReads, AsyncWrites, AsyncDisposals, SyncDisposals;
        internal AsyncBytes(byte[] source, bool seekable, bool writable, int capacity = 131072)
        {
            this.seekable = seekable; this.writable = writable;
            bytes = writable ? new MemoryStream(new byte[capacity], writable: true) : new MemoryStream(source, writable: false);
            if (writable) bytes.SetLength(0);
        }
        internal byte[] Snapshot() => bytes.ToArray();
        public override bool CanRead => !disposed;
        public override bool CanWrite => !disposed && writable;
        public override bool CanSeek => !disposed && seekable;
        public override long Length => seekable ? bytes.Length : throw new NotSupportedException();
        public override long Position { get => seekable ? bytes.Position : throw new NotSupportedException();
            set { if (!seekable) throw new NotSupportedException(); bytes.Position = value; } }
        public override long Seek(long offset, SeekOrigin origin) => seekable ? bytes.Seek(offset, origin) : throw new NotSupportedException();
        public override void SetLength(long value) { if (!seekable) throw new NotSupportedException(); bytes.SetLength(value); }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous byte read.");
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Synchronous byte read.");
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous byte write.");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new InvalidOperationException("Synchronous byte write.");
        public override void Flush() => throw new InvalidOperationException("Synchronous flush.");
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncReads++;
            return bytes.Read(buffer.Span);
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncWrites++;
            if (!writable) throw new NotSupportedException(); bytes.Write(buffer.Span);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override async Task FlushAsync(CancellationToken cancellationToken)
        { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); }
        protected override void Dispose(bool disposing)
        { if (disposing) { SyncDisposals++; disposed = true; bytes.Dispose(); } base.Dispose(disposing); }
        public override async ValueTask DisposeAsync()
        { await Task.Yield(); AsyncDisposals++; disposed = true; await bytes.DisposeAsync(); GC.SuppressFinalize(this); }
    }
}
