using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class ReaderOwnerOperationTests(ITestOutputHelper output)
{
    [Fact]
    public void DisposedPageCountRejectsAccess()
    {
        using var source = new MemoryStream(FixtureBytes());
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        document.Dispose();
        Assert.Throws<ObjectDisposedException>(() => document.PageCount);
        output.WriteLine("Disposed PageCount rejected.");
    }

    [Fact]
    public void DisposedGetPageInfoRejectsAccess()
    {
        using var source = new MemoryStream(FixtureBytes());
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        document.Dispose();
        Assert.Throws<ObjectDisposedException>(() => document.GetPageInfo(0, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void InvalidIndexPrecedesCancellation(int index)
    {
        using var source = new MemoryStream(FixtureBytes());
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(index, TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<ArgumentOutOfRangeException>(() => document.GetPageInfo(index, cancellation.Token));
    }

    private void Trace(OperationSource source) => output.WriteLine($"Length queries={source.Events.Count(e => e == "Length")}; other events: {string.Join(" → ", source.Events.Where(e => e != "Length"))}");
    [Fact]
    public void MetadataReusePerformsNoDocumentReadsSeeksOrWrites()
    {
        using var source = new OperationSource(FixtureBytes());
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        source.Events.Clear();
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(1, document.PageCount);
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        Assert.DoesNotContain(source.Events, e => e.StartsWith("Read", StringComparison.Ordinal) || e.StartsWith("Seek", StringComparison.Ordinal) || e is "Write" or "SetLength" or "SetPosition");
        Trace(source);
    }

    [Fact]
    public void CancelledMetadataCallPreservesTokenAndOwnerRecovers()
    {
        using var source = new OperationSource(FixtureBytes());
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => document.GetPageInfo(0, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.DoesNotContain("Dispose", source.Events);
        Trace(source);
    }

    [Fact]
    public void ReadCancellationReturnsValidBytesThenRejectsAtBoundary()
    {
        using var cancellation = new CancellationTokenSource();
        using var source = new OperationSource(FixtureBytes()) { AfterRead = cancellation.Cancel };
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Contains(source.Events, e => e.StartsWith("Read(", StringComparison.Ordinal) && e != "Read(0)");
        Assert.Contains("AfterRead", source.Events);
        Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
        Trace(source);
    }

    [Fact(Timeout = 30000)]
    public void ControlledReadPastDeadlineRejectsAtNextBoundary()
    {
        using var source = new OperationSource(FixtureBytes()) { ReadDelay = TimeSpan.FromMilliseconds(2200) };
        var deadline = TimeSpan.FromSeconds(2);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false, Deadline = deadline }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal("Deadline", error.LimitName);
        Assert.Contains("ReadEntered", source.Events);
        Assert.True(source.ReadElapsed >= deadline, "The actual controlled Read must outlast the declared deadline.");
        Assert.Contains(source.Events, e => e.StartsWith("Read(", StringComparison.Ordinal) && e != "Read(0)");
        Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
        output.WriteLine($"Declared deadline={deadline.TotalMilliseconds}ms, controlled delay=2200ms, observed Read elapsed={source.ReadElapsed.TotalMilliseconds:F1}ms.");
        Trace(source);
    }

    [Fact]
    public void ActiveMetadataBoundaryRejectsNestedCallsAndDispose()
    {
        using var source = new OperationSource(FixtureBytes());
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken);
        source.Events.Clear();
        source.OnLength = () =>
        {
            Assert.Throws<InvalidOperationException>(() => document.GetPageInfo(0, TestContext.Current.CancellationToken));
            Assert.Throws<InvalidOperationException>(() => document.Dispose());
            Assert.DoesNotContain("Dispose", source.Events);
            source.Events.Add("NestedCallsRejected");
        };
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Contains("LengthCallback", source.Events);
        Assert.Contains("NestedCallsRejected", source.Events);
        Assert.DoesNotContain("Dispose", source.Events);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Trace(source);
    }

    [Fact]
    public void LibraryMalformedDiagnosticsDoNotCopySyntheticPrivateMarker()
    {
        const string marker = "AM-05C-SYNTHETIC-PRIVATE-MARKER";
        var truncated = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "truncated-trailer.pdf"));
        var bytes = truncated.Concat(System.Text.Encoding.ASCII.GetBytes("\n%" + marker + "\n")).ToArray();
        using var source = new OperationSource(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        foreach (var value in new[] { error.Message, error.Code, error.FeatureId, error.Operation, error.LimitName, error.SourceOffset?.ToString(System.Globalization.CultureInfo.InvariantCulture) })
            if (value is not null) Assert.DoesNotContain(marker, value);
        Assert.Empty(error.Data);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, bytes.LongLength - 1);
        output.WriteLine($"Private-marker fixture bytes={bytes.Length}, SHA256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))}; marker absent from library-created diagnostics.");
        Trace(source);
    }

    private static byte[] FixtureBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));

    private sealed class OperationSource(byte[] bytes) : Stream
    {
        private readonly MemoryStream inner = new(bytes, writable: false);
        internal List<string> Events { get; } = [];
        internal Action? AfterRead { get; init; }
        internal Action? OnLength { get; set; }
        internal TimeSpan ReadDelay { get; init; }
        internal TimeSpan ReadElapsed { get; private set; }
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length
        {
            get
            {
                Events.Add("Length");
                var callback = OnLength;
                OnLength = null;
                if (callback is not null) { Events.Add("LengthCallback"); callback(); }
                return inner.Length;
            }
        }
        public override long Position
        {
            get { Events.Add("Position"); return inner.Position; }
            set { Events.Add("SetPosition"); inner.Position = value; }
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            Events.Add("ReadEntered");
            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            if (ReadDelay > TimeSpan.Zero) Thread.Sleep(ReadDelay);
            var count = inner.Read(buffer);
            ReadElapsed = System.Diagnostics.Stopwatch.GetElapsedTime(started);
            Events.Add($"Read({count})");
            if (AfterRead is not null) { Events.Add("AfterRead"); AfterRead(); }
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin) { Events.Add($"Seek({offset},{origin})"); return inner.Seek(offset, origin); }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) { Events.Add("SetLength"); throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) { Events.Add("Write"); throw new NotSupportedException(); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Events.Add("Dispose"); inner.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
