using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class AccountingSecurityTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(64)]
    public void NestingExistingAdmissionBoundariesRemain(int nesting)
    {
        using var source = new ObservedSource();
        var options = new PdfOpenOptions { MaxDirectNesting = nesting };
        if (nesting == 64)
        {
            using var reader = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        else
        {
            Assert.Equal("options.MaxDirectNesting", Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken)).ParamName);
            Assert.Empty(source.Events);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void CleanupPreservesPrimaryWithWritableOrHostileSetterData(bool save, bool hostileSetter)
    {
        IOException primary = hostileSetter ? new HostileSetterError() : new IOException("controlled primary");
        if (save)
        {
            using var builder = PdfDocumentBuilder.Create();
            builder.AddPage(new PdfPageSize(612, 792));
            using var destination = new FaultDestination(primary);
            Assert.Same(primary, Record.Exception(() => builder.Save(destination, new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken)));
            Assert.Equal(1, destination.DisposeAttempts);
            using var retry = new MemoryStream();
            Assert.Equal(346, builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken).BytesWritten);
        }
        else
        {
            using var source = new ObservedSource { LengthFailure = primary, CleanupFailure = true };
            try
            {
                Assert.Same(primary, Record.Exception(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken)));
                Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
            }
            finally { source.CleanupFailure = false; }
        }
        if (!hostileSetter) Assert.Equal(true, primary.Data["PdfLibrary.CleanupFailed"]);
    }

    [Fact]
    public void SavePreservesPrimaryWhenCleanupDiagnosticGetterThrowsAndCanRetry()
    {
        var primary = new HostileDataError();
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        using var destination = new FaultDestination(primary);
        var actual = Record.Exception(() => builder.Save(destination,
            new PdfSaveOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        Assert.Equal(1, destination.DisposeAttempts);
        using var retry = new MemoryStream();
        Assert.Equal(346, builder.Save(retry, cancellationToken: TestContext.Current.CancellationToken).BytesWritten);
    }

    [Fact]
    public void OpenPreservesPrimaryWhenCleanupDiagnosticGetterThrows()
    {
        var primary = new HostileDataError();
        using var source = new ObservedSource { LengthFailure = primary, CleanupFailure = true };
        try
        {
            var actual = Record.Exception(() => PdfDocument.Open(source,
                new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
            Assert.Same(primary, actual);
            Assert.Equal(1, source.Events.Count(e => e == "Dispose"));
        }
        finally { source.CleanupFailure = false; }
    }

    [Fact]
    public void Nesting65IsRejectedBeforeSourceAccessOrOwnership()
    {
        using var source = new ObservedSource();
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            using var document = PdfDocument.Open(source,
                new PdfOpenOptions { MaxDirectNesting = 65, LeaveOpen = false },
                TestContext.Current.CancellationToken);
        });
        Assert.Equal("MaxDirectNesting", error.ParamName);
        Assert.Empty(source.Events);
    }

    private sealed class ObservedSource() : MemoryStream(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf")))
    {
        public List<string> Events { get; } = [];
        public Exception? LengthFailure { get; init; }
        public bool CleanupFailure { get; set; }
        public override bool CanRead { get { Events.Add("CanRead"); return base.CanRead; } }
        public override bool CanSeek { get { Events.Add("CanSeek"); return base.CanSeek; } }
        public override long Position
        {
            get { Events.Add("Position"); return base.Position; }
            set { Events.Add("PositionSet"); base.Position = value; }
        }
        public override long Length { get { Events.Add("Length"); if (LengthFailure is not null) throw LengthFailure; return base.Length; } }
        public override int Read(Span<byte> buffer) { Events.Add("Read"); return base.Read(buffer); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Events.Add("Dispose");
            base.Dispose(disposing);
            if (disposing && CleanupFailure) throw new IOException("controlled cleanup failure");
        }
    }

    private sealed class HostileDataError : IOException
    {
        public override System.Collections.IDictionary Data => throw new InvalidOperationException("controlled diagnostic failure");
    }

    private sealed class HostileSetterError : IOException
    {
        private readonly System.Collections.IDictionary data = new HostileDictionary();
        public override System.Collections.IDictionary Data => data;
    }

    private sealed class HostileDictionary : System.Collections.Hashtable
    {
        public override object? this[object key]
        {
            get => base[key];
            set => throw new InvalidOperationException("controlled diagnostic setter failure");
        }
    }

    private sealed class FaultDestination(Exception primary) : Stream
    {
        public int DisposeAttempts { get; private set; }
        public override bool CanWrite => true;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Write(ReadOnlySpan<byte> buffer) => throw primary;
        public override void Write(byte[] buffer, int offset, int count) => throw primary;
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing && ++DisposeAttempts == 1) throw new IOException("controlled cleanup failure");
            base.Dispose(disposing);
        }
    }
}
