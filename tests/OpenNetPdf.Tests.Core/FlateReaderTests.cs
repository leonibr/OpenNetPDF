using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class FlateReaderTests
{
    [Fact]
    public void CallerLengthInvalidDataDuringRangePrecheckKeepsExactIdentityAndCleanup()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-long-comment.pdf"));
        var primary = new InvalidDataException("controlled caller length");
        var source = new LengthFaultSource(bytes, primary);
        var actual = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        Assert.True(source.Fired);
        Assert.Equal(6, source.LengthChecksAfterRefill);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, actual.Data["PdfLibrary.CleanupFailed"]);
    }

    private sealed class LengthFaultSource(byte[] bytes, Exception primary) : MemoryStream(bytes)
    {
        private int blockVisits;
        private bool refilled;
        internal int LengthChecksAfterRefill;
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (origin == SeekOrigin.Begin && offset == 4096) blockVisits++;
            return base.Seek(offset, origin);
        }
        public override int Read(byte[] buffer, int offset, int count)
        {
            var returned = base.Read(buffer, offset, count);
            if (blockVisits == 2) refilled = true;
            return returned;
        }
        public override long Length
        {
            get
            {
                var result = base.Length;
                // Externally observed second block4096 refill: the sixth Length
                // callback under the current one-byte supply trace targets precheck.
                // Qualified current buffering trace, not a strategy-independent hook.
                if (refilled && ++LengthChecksAfterRefill == 6) { Fired = true; throw primary; }
                return result;
            }
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++; base.Dispose(disposing);
            throw new IOException("controlled caller cleanup");
        }
    }
    [Fact]
    public void FormerUnsupportedSingleFlateArrayReopensItsValidLiteralSquare()
    {
        // Original I06 bytes/provenance remain unchanged; I07 now admits this ordered array.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-filter-array.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes)) Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        { MaxContentOperatorsPerPage = 6, MaxContentBytesPerStream = 36, MaxLifetimeContentBytes = 36 }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        using var limited = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(limited,
            new PdfOpenOptions { MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }
    [Fact]
    public void FormerUnsupportedAsciiHexDeclarationWithZlibPayloadIsMalformed()
    {
        // Historical fixture deliberately retains zlib bytes, not hexadecimal.
        // After ASCIIHex activation the invalid first digit is malformed content.
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-other-filter.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId);
    }
    [Theory]
    [InlineData("params-empty")]
    [InlineData("params-one")]
    [InlineData("params-two")]
    public void PlainOrDefaultSingleByteRowsKeepLiteralRectangleValid(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"flate-{fixture}.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MidEncodedCancellationPreservesCallerTokenAndTransferredOwnership(bool leaveOpen)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-long-comment.pdf"));
        using var cancellation = new CancellationTokenSource();
        var source = new RevisitedBlockSource(bytes, cancellation.Cancel);
        var error = Assert.Throws<OperationCanceledException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = leaveOpen }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.True(source.Fired);
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        if (leaveOpen) source.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SuccessfulFlateOwnerReleasesOriginalSourceOnlyWhenTransferred(bool leaveOpen)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        var source = new RevisitedBlockSource(bytes, () => throw new Exception("Unexpected block revisitation"));
        var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = leaveOpen }, TestContext.Current.CancellationToken);
        var page = reader.GetPageInfo(0, TestContext.Current.CancellationToken);
        Assert.Equal(0, source.DisposeCalls);
        reader.Dispose(); reader.Dispose();
        Assert.Equal(leaveOpen ? 0 : 1, source.DisposeCalls);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), page.MediaBox);
        if (leaveOpen) source.Dispose();
    }

    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    public void DecodedLifetimeUsesPlainBytesRatherThanEncodedLength(int maximum, bool accepted)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        if (accepted)
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = maximum }, TestContext.Current.CancellationToken);
            Assert.Equal(1, reader.PageCount);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
                new PdfOpenOptions { MaxLifetimeContentBytes = maximum }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        }
    }

    [Fact]
    public void DecoderWorkspaceCannotFitBelowItsOwnReservation()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { MaxAccountedStorageBytes = 61_439 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
    }
    [Fact]
    public void CallerInvalidDataIoDuringEncodedProcessingPreservesExactPrimaryAndCleanupMarker()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-long-comment.pdf"));
        var primary = new InvalidDataException("controlled caller I/O");
        var cleanup = new IOException("controlled caller cleanup");
        var source = new RevisitedBlockSource(bytes, () => throw primary, cleanup);
        var actual = Assert.Throws<InvalidDataException>(() => PdfDocument.Open(source,
            new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Same(primary, actual);
        Assert.True(source.Fired);
        Assert.Equal(1, source.DisposeCalls);
        Assert.Equal(true, actual.Data["PdfLibrary.CleanupFailed"]);
    }

    private sealed class RevisitedBlockSource(byte[] bytes, Action callback, Exception? cleanup = null) : MemoryStream(bytes)
    {
        private int blockVisits;
        internal bool Fired;
        internal int DisposeCalls;
        public override long Seek(long offset, SeekOrigin origin)
        {
            if (origin == SeekOrigin.Begin && offset == 4096 && ++blockVisits == 2)
            {
                Fired = true; callback();
            }
            return base.Seek(offset, origin);
        }
        protected override void Dispose(bool disposing)
        {
            DisposeCalls++;
            base.Dispose(disposing);
            if (cleanup is not null) throw cleanup;
        }
    }
    [Theory]
    [InlineData("bad-adler", "MalformedInput", "PDF-001")]
    [InlineData("truncated-adler", "MalformedInput", "PDF-001")]
    [InlineData("trailing", "UnsupportedFeature", "PDF-002")]
    [InlineData("second-member", "UnsupportedFeature", "PDF-002")]
    [InlineData("fdict", "UnsupportedFeature", "PDF-002")]
    public void IndependentMemberFaultsHaveSafeDistinctPublicFailures(string fixture, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"flate-{fixture}.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal("Open", error.Operation);
        Assert.True(error.SourceOffset is null || error.SourceOffset >= 0 && error.SourceOffset < source.Length);
    }
    [Theory]
    [InlineData("fixed")]
    [InlineData("dynamic")]
    [InlineData("empty")]
    public void IndependentFixedDynamicAndEmptyMembersPreserveLiteralGeometry(string encoding)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"flate-{encoding}.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Fact]
    public void IndependentStoredBlockRectangleKeepsDetachedLiteralGeometry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        PdfPageInfo page;
        using (var source = new MemoryStream(bytes))
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(1, reader.PageCount);
            page = reader.GetPageInfo(0, TestContext.Current.CancellationToken);
        }
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), page.MediaBox);
    }

    [Theory]
    [InlineData(36, true)]
    [InlineData(35, false)]
    public void LiteralDecodedLengthIsAdmittedWithoutForwardingQuarantine(int maximum, bool accepted)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "flate-stored-vector.pdf"));
        if (accepted)
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxContentBytesPerStream = maximum }, TestContext.Current.CancellationToken);
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
                new PdfOpenOptions { MaxContentBytesPerStream = maximum }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("Open", error.Operation);
            Assert.Equal("MaxContentBytesPerStream", error.LimitName);
            Assert.True(error.SourceOffset is null || error.SourceOffset < source.Length);
        }
    }
}
