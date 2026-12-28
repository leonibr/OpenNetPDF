using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ReaderOwnershipTests(ITestOutputHelper output)
{
    [Fact]
    public void DefaultSuccessfulReaderLeavesSourceOpen()
    {
        using var source = new OwnershipSource();
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        AssertLetter(document);
        document.Dispose();
        Assert.Equal(0, DisposalAttempts(source));
        Assert.True(source.CanRead);
        Trace(source);
    }

    [Fact]
    public void OwnedSuccessfulReaderRetainsSourceThenClosesOnce()
    {
        using var source = new OwnershipSource();
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken);
        AssertLetter(document);
        Assert.Equal(0, DisposalAttempts(source));
        Assert.True(source.CanRead);
        document.Dispose();
        document.Dispose();
        Assert.Equal(1, DisposalAttempts(source));
        Assert.False(source.CanRead);
        Trace(source);
    }

    [Fact]
    public void OwnedMalformedOpenClosesSourceOnce()
    {
        using var source = new OwnershipSource("truncated-trailer");
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertMalformed(error);
        Assert.Equal(1, DisposalAttempts(source));
        Assert.False(source.CanRead);
        Trace(source);
    }

    [Fact]
    public void BorrowedMalformedOpenLeavesSourceOpen()
    {
        using var source = new OwnershipSource("truncated-trailer");
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        AssertMalformed(error);
        Assert.Equal(0, DisposalAttempts(source));
        Assert.True(source.CanRead);
        Trace(source);
    }

    [Fact]
    public void OwnedReadFailurePreservesPrimaryAndClosesOnce()
    {
        var primary = new IOException("synthetic primary read");
        using var source = new OwnershipSource { ReadFailure = primary };
        var error = Assert.Throws<IOException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, error);
        Assert.Contains("Read", source.Events);
        Assert.Equal(1, DisposalAttempts(source));
        Trace(source);
    }

    [Fact]
    public void SyncReaderRejectsAnOversizedReadCount()
    {
        using var source = new OwnershipSource { OverrideReadCount = requested => requested + 1 };
        Assert.Throws<IOException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void SyncReaderObservesCancellationImmediatelyAfterARead()
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new OwnershipSource { OverrideReadCount = _ => { cancellation.Cancel(); return 0; } };
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source, cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    [Fact]
    public void CleanupFailurePreservesReadPrimaryWithOnlySafeMarker()
    {
        var primary = new IOException("synthetic primary read");
        var cleanup = new IOException("synthetic-cleanup-private-path");
        using var source = new OwnershipSource { ReadFailure = primary, DisposeFailure = cleanup };
        try
        {
            Assert.Empty(primary.Data);
            var error = Assert.Throws<IOException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Same(primary, error);
            Assert.True(Assert.IsType<bool>(error.Data["PdfLibrary.CleanupFailed"]));
            Assert.Single(error.Data);
            Assert.DoesNotContain(cleanup.Message, error.Message);
            Assert.Contains("Read", source.Events);
            Assert.Equal(1, DisposalAttempts(source));
            Trace(source);
        }
        finally { source.DisposeFailure = null; }
    }

    [Fact]
    public void BorrowedReadFailurePreservesPrimaryWithoutDisposal()
    {
        var primary = new IOException("synthetic primary read");
        using var source = new OwnershipSource { ReadFailure = primary };
        var error = Assert.Throws<IOException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Same(primary, error);
        Assert.Contains("Read", source.Events);
        Assert.Equal(0, DisposalAttempts(source));
        Assert.True(source.CanRead);
        Trace(source);
    }

    [Fact]
    public void OwnedDisposeFailureInvalidatesOwnerWithoutRetry()
    {
        var cleanup = new IOException("synthetic dispose failure");
        using var source = new OwnershipSource { DisposeFailure = cleanup };
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken);
        try
        {
            AssertLetter(document);
            Assert.Equal(0, DisposalAttempts(source));
            Assert.Same(cleanup, Assert.Throws<IOException>(() => document.Dispose()));
            Assert.Throws<ObjectDisposedException>(() => document.PageCount);
            document.Dispose();
            Assert.Equal(1, DisposalAttempts(source));
            Trace(source);
        }
        finally { source.DisposeFailure = null; }
    }

    [Fact]
    public void BorrowedLifecyclePreservesBytesAndCallerPositionWithoutWrites()
    {
        using var source = new OwnershipSource();
        var before = source.Snapshot();
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        AssertLetter(document);
        var finalPosition = source.Position;
        var beforeDispose = source.Events.Count;
        document.Dispose();
        Assert.Equal(finalPosition, source.Position);
        Assert.DoesNotContain(source.Events.Skip(beforeDispose), e => e.StartsWith("Seek", StringComparison.Ordinal) || e == "SetPosition");
        Assert.Equal(before, source.Snapshot());
        Assert.DoesNotContain("Write", source.Events);
        Assert.DoesNotContain("SetLength", source.Events);
        Assert.Equal(0, DisposalAttempts(source));
        Trace(source);
    }

    private static void AssertLetter(PdfDocument document)
    {
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    private static int DisposalAttempts(OwnershipSource source) => source.Events.Count(e => e == "Dispose");
    private void Trace(OwnershipSource source) => output.WriteLine($"Length queries={source.Events.Count(e => e == "Length")}; other events: {string.Join(" → ", source.Events.Where(e => e != "Length"))}");
    private static void AssertMalformed(PdfException error)
    {
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, 299);
    }

    private sealed class OwnershipSource : Stream
    {
        private readonly MemoryStream inner;
        internal OwnershipSource(string fixture = "blank-letter")
            => inner = new MemoryStream(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf")), writable: false);
        internal List<string> Events { get; } = [];
        internal IOException? ReadFailure { get; init; }
        internal Func<int, int>? OverrideReadCount { get; init; }
        internal IOException? DisposeFailure { get; set; }
        internal byte[] Snapshot() => inner.ToArray();
        public override bool CanRead { get { Events.Add("CanRead"); return inner.CanRead; } }
        public override bool CanSeek { get { Events.Add("CanSeek"); return inner.CanSeek; } }
        public override bool CanWrite => false;
        public override long Length { get { Events.Add("Length"); return inner.Length; } }
        public override long Position
        {
            get { Events.Add("Position"); return inner.Position; }
            set { Events.Add("SetPosition"); inner.Position = value; }
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            Events.Add("Read");
            if (ReadFailure is not null) throw ReadFailure;
            if (OverrideReadCount is not null) return OverrideReadCount(buffer.Length);
            return inner.Read(buffer);
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            Events.Add($"Seek({offset},{origin})");
            return inner.Seek(offset, origin);
        }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) { Events.Add("SetLength"); throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { Events.Add("Write"); throw new NotSupportedException(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Events.Add("Dispose");
                inner.Dispose();
                if (DisposeFailure is not null) throw DisposeFailure;
            }
            base.Dispose(disposing);
        }
    }
}
