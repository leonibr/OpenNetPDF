namespace OpenNetPdf.Samples.Web;

// Private sample provider only: fixed memory policy, no production/default provider.
internal static class AsyncScratchSample
{
    internal const int FixtureBytes = 52118;
    private const int MaximumCapacity = 65536;
    internal static IPdfAsyncScratchFactory CreateImportFactory() => new MemoryFactory();
    internal static Stream CreateImportInput(Stream source) => new AsyncOnlyInput(source);
    private sealed class MemoryFactory : IPdfAsyncScratchFactory
    {
        public ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (request.MaximumBytes < 1 || request.MaximumBytes > MaximumCapacity)
                throw new InvalidOperationException("The fixed sample scratch grant exceeds its capacity policy.");
            // Sample-managed policy: B(C,1)+2048 host bookkeeping <=67648.
            var held = checked(((64 + request.MaximumBytes + 7) & ~7L) + 2048);
            if (held > 67648) throw new InvalidOperationException("The sample scratch storage bound was exceeded.");
            return ValueTask.FromResult<IPdfScratchLease>(new MemoryLease((int)request.MaximumBytes));
        }
    }
    private sealed class MemoryLease : IPdfScratchLease
    {
        private MemoryStream? stream;
        public long MaximumBytes { get; }
        public Stream Stream => stream ?? throw new ObjectDisposedException(nameof(MemoryLease));
        internal MemoryLease(int capacity)
        {
            MaximumBytes = capacity;
            stream = new MemoryStream(new byte[capacity], writable: true);
            stream.SetLength(0);
        }
        public void Dispose() { var closing = stream; stream = null; closing?.Dispose(); }
        public ValueTask DisposeAsync()
        { var closing = stream; stream = null; return closing is null ? ValueTask.CompletedTask : closing.DisposeAsync(); }
    }
    private sealed class AsyncOnlyInput(Stream original) : Stream
    {
        private Stream? source = original;
        public override bool CanRead => source?.CanRead ?? false;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async source bytes.");
        public override int Read(Span<byte> buffer) => throw new NotSupportedException("Use async source bytes.");
        public override int ReadByte() => throw new NotSupportedException("Use async source bytes.");
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
            => (source ?? throw new ObjectDisposedException(nameof(AsyncOnlyInput))).ReadAsync(buffer[..Math.Min(1024, buffer.Length)], token);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => throw new NotSupportedException("Use the Memory async path.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override ValueTask DisposeAsync()
        { var closing = source; source = null; return closing is null ? ValueTask.CompletedTask : closing.DisposeAsync(); }
        protected override void Dispose(bool disposing)
        { var closing = source; source = null; if (disposing) closing?.Dispose(); base.Dispose(disposing); }
    }

    internal static async Task<PdfPageText> ReadAsync(CancellationToken token, bool optIn = true,
        long inputLimit = FixtureBytes, long scratchLimit = FixtureBytes, bool leaveOriginalOpen = true)
    {
        token.ThrowIfCancellationRequested();
        Stream? input = new AsyncOnlyInput(typeof(AsyncScratchSample).Assembly.GetManifestResourceStream("sample-image/mixed-filtered.pdf")
            ?? throw new InvalidOperationException("The fixed licensed scratch fixture is missing."));
        try
        {
            var options = new PdfOpenOptions { LeaveOpen = leaveOriginalOpen,
                AsyncScratchFactory = optIn ? new MemoryFactory() : null,
                MaxInputBytes = inputLimit, MaxScratchBytes = scratchLimit, MaxPages = 1,
                MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 2_000_000,
                MaxLifetimeWork = 10_000_000, MaxImageDimension = 64, MaxImagePixels = 4096, MaxImageResources = 1 };
            var opening = PdfDocument.OpenAsync(input, options, token);
            if (!leaveOriginalOpen) input = null; // OpenAsync owns failure cleanup and successful retention on entry.
            PdfPageText text;
            await using (var document = await opening.ConfigureAwait(false))
                text = await document.GetPageTextAsync(0, new PdfTextExtractionOptions { MaxTextCodeUnits = 64, MaxGlyphs = 64 }, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested(); return text;
        }
        finally { if (input is not null) await input.DisposeAsync().ConfigureAwait(false); input = null; }
    }
}
