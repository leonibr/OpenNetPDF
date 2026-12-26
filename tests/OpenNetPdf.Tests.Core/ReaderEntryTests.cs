using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class ReaderEntryTests(ITestOutputHelper output)
{
    [Fact]
    public void NullSourceIsArgumentError()
    {
        var error = Assert.Throws<ArgumentNullException>(() => PdfDocument.Open(null!, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("source", error.ParamName);
    }

    [Fact]
    public void InvalidOptionsPrecedeCancellationAndOwnership()
    {
        using var source = new EntrySource();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxInputBytes = 0, LeaveOpen = false }, cancellation.Token));
        Assert.Empty(source.Events);
        Trace(source);
    }

    [Fact]
    public void UnreadableOwnedSourceIsDisposedWithoutRead()
    {
        using var source = new EntrySource { Readable = false };
        Assert.Throws<ArgumentException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertOwnedNoRead(source);
        Trace(source);
    }

    [Fact]
    public void NonseekableOwnedSourceIsRefusedWithoutSpooling()
    {
        using var source = new EntrySource { Seekable = false };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertPdf(error, "UnsupportedFeature", "PDF-001");
        AssertOwnedNoRead(source);
        Assert.DoesNotContain("Position", source.Events);
        Assert.DoesNotContain("Length", source.Events);
        Assert.DoesNotContain(source.Events, e => e.StartsWith("Seek", StringComparison.Ordinal));
        Trace(source);
    }

    [Fact]
    public void OwnedNonzeroInitialPositionIsArgumentErrorWithoutRead()
    {
        using var source = new EntrySource { InitialPosition = 1 };
        Assert.Throws<ArgumentException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertOwnedNoRead(source);
        Trace(source);
    }

    [Fact]
    public void OwnedLengthFailurePreservesCallerException()
    {
        var primary = new IOException("synthetic length failure");
        using var source = new EntrySource { LengthFailure = primary };
        var actual = Assert.Throws<IOException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        AssertOwnedNoRead(source);
        Trace(source);
    }

    [Fact]
    public void Literal346ByteInputIsAdmittedAt346()
    {
        using var source = new EntrySource();
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 346 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Contains(source.Events, e => e.StartsWith("Read(", StringComparison.Ordinal));
        Trace(source);
    }

    [Fact]
    public void Owned346ByteInputRejects345BeforeRead()
    {
        using var source = new EntrySource();
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 345, LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertPdf(error, "ResourceLimitExceeded", "PDF-080", "MaxInputBytes");
        AssertOwnedNoRead(source);
        Trace(source);
    }

    [Fact]
    public void LengthMutationAfterSuccessfulReadIsMalformed()
    {
        using var source = new EntrySource { ChangeLengthAfterRead = true };
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        AssertPdf(error, "MalformedInput", "PDF-001");
        var mutation = source.Events.IndexOf("LengthChanged");
        Assert.True(mutation > 0);
        Assert.StartsWith("Read(", source.Events[mutation - 1]);
        Assert.NotEqual("Read(0)", source.Events[mutation - 1]);
        Assert.Contains("Length", source.Events.Skip(mutation + 1));
        Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
        Trace(source);
    }

    [Fact]
    public void OwnedPrecancelledEntryPreservesTokenBeforeSourceQueries()
    {
        using var source = new EntrySource();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(new[] { "Dispose" }, source.Events);
        Trace(source);
    }

    private void Trace(EntrySource source) => output.WriteLine($"Length queries={source.Events.Count(e => e == "Length")}; other events: {string.Join(" → ", source.Events.Where(e => e != "Length"))}");
    private static void AssertOwnedNoRead(EntrySource source)
    {
        Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
        Assert.DoesNotContain(source.Events, e => e.StartsWith("Read", StringComparison.Ordinal));
    }
    private static void AssertPdf(PdfException error, string code, string feature, string? limit = null)
    {
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(limit, error.LimitName);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, 345);
    }

    // Controlled caller Stream seam: public effects only, no parser collaborators.
    private sealed class EntrySource : Stream
    {
        private readonly MemoryStream inner = new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf")));
        private bool changed;
        internal List<string> Events { get; } = [];
        internal bool Readable { get; init; } = true;
        internal bool Seekable { get; init; } = true;
        internal IOException? LengthFailure { get; init; }
        internal bool ChangeLengthAfterRead { get; init; }
        internal long InitialPosition { init => inner.Position = value; }
        public override bool CanRead { get { Events.Add("CanRead"); return Readable; } }
        public override bool CanSeek { get { Events.Add("CanSeek"); return Seekable; } }
        public override bool CanWrite => false;
        public override long Length
        {
            get
            {
                Events.Add("Length");
                if (LengthFailure is not null) throw LengthFailure;
                return inner.Length + (changed ? 1 : 0);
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
            var count = inner.Read(buffer);
            Events.Add($"Read({count})");
            if (count > 0 && ChangeLengthAfterRead) { changed = true; Events.Add("LengthChanged"); }
            return count;
        }
        public override long Seek(long offset, SeekOrigin origin)
        {
            Events.Add($"Seek({offset},{origin})");
            return inner.Seek(offset, origin);
        }
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { Events.Add("Dispose"); inner.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
