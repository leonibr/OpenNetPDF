using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class DocumentInfoReaderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AcceptsInlineCatalogProducerAsAWriterMarker(bool producerOnly)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "mupdf-inline-producer.pdf"));
        if (!producerOnly)
        {
            var keyOffset = bytes.AsSpan().IndexOf("/Producer"u8);
            Assert.True(keyOffset >= 0);
            "/Keywords"u8.CopyTo(bytes.AsSpan(keyOffset));
        }

        var token = TestContext.Current.CancellationToken;
        using var source = new MemoryStream(bytes);
        using var asyncSource = new MemoryStream(bytes);
        if (producerOnly)
        {
            using var document = PdfDocument.Open(source, cancellationToken: token);
            await using var asyncDocument = await PdfDocument.OpenAsync(asyncSource, cancellationToken: token);
            Assert.Equal(2, document.PageCount);
            Assert.Equal(2, asyncDocument.PageCount);
            Assert.Null(document.GetDocumentInfo(token));
            Assert.Null(asyncDocument.GetDocumentInfo(token));
        }
        else
        {
            var syncError = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: token));
            var asyncError = await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(asyncSource, cancellationToken: token));
            Assert.Equal("UnsupportedFeature", syncError.Code);
            Assert.Equal(syncError.Code, asyncError.Code);
        }
    }

    [Fact]
    public void ThrowingOwnedSourceCleanupInvalidatesReaderButNotDetachedInfo()
    {
        var source = new ObservedSource(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf")));
        var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false }, TestContext.Current.CancellationToken);
        var info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        source.CleanupError = new IOException("Controlled cleanup failure.");
        try
        {
            Assert.Same(source.CleanupError, Assert.Throws<IOException>(() => reader.Dispose()));
            Assert.Throws<ObjectDisposedException>(() => reader.GetDocumentInfo(TestContext.Current.CancellationToken));
            Assert.Throws<ObjectDisposedException>(() => reader.PageCount);
            Assert.Equal("AΩ😀", info!.Title);
            Assert.Equal(1, source.Disposals);
            reader.Dispose();
            Assert.Equal(1, source.Disposals);
        }
        finally { source.CleanupError = null; source.Dispose(); }
    }

    [Fact]
    public void DirectNullExtensionsAndRootParentHaveNoSemanticPresence()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "null-extensions.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        var info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        Assert.NotNull(info); Assert.Null(info.Title); Assert.Equal("", info.Author);
    }

    [Theory]
    [InlineData("odd-nibble-info.pdf", "@")]
    [InlineData("escaped-literal-info.pdf", "()\n\\")]
    public void PreservesHexPaddingAndEscapedLiteralSyntax(string fixture, string expected)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(expected, independent.Information.Title);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxDirectNesting = 2 }, TestContext.Current.CancellationToken);
        Assert.Equal(expected, reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Title);
    }

    [Fact]
    public void NullInfoFieldIsAbsentWhileBomOnlyFieldIsEmpty()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "null-field-info.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        Assert.NotNull(info); Assert.Null(info.Title); Assert.Equal("", info.Author);
    }

    [Fact]
    public void BooleanInfoFieldIsMalformedWrongType()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "boolean-info.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void CachedInfoCancellationRecoveryDoesNotReadOrSeekSource()
    {
        using var source = new ObservedSource(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf")));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var reads = source.Reads; var seeks = source.Seeks;
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => reader.GetDocumentInfo(cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal("AΩ😀", reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Title);
        Assert.Equal(reads, source.Reads); Assert.Equal(seeks, source.Seeks);
    }

    [Fact]
    public void InvalidInfoQuotaPrecedesReaderOwnershipTransfer()
    {
        using var source = new ObservedSource(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf")));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocumentBuilder.Create(new PdfBuildOptions { MaxDocumentInfoBytes = 0 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxDocumentInfoBytes = 0, LeaveOpen = false }, TestContext.Current.CancellationToken));
        Assert.Equal(0, source.Disposals);
        Assert.Equal(0, source.Reads); Assert.Equal(0, source.Seeks);
    }

    private sealed class ObservedSource(byte[] bytes) : MemoryStream(bytes)
    {
        internal int Reads; internal int Seeks; internal int Disposals;
        internal IOException? CleanupError;
        public override int Read(byte[] buffer, int offset, int count) { Reads++; return base.Read(buffer, offset, count); }
        public override long Seek(long offset, SeekOrigin origin) { Seeks++; return base.Seek(offset, origin); }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Disposals++;
            base.Dispose(disposing);
            if (disposing && CleanupError is not null) throw CleanupError;
        }
    }

    [Fact]
    public void LiteralParenthesisNestingHonorsLowerConfiguredLimit()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nested-literal-info.pdf"));
        using (var independent = OracleDocument.Open(bytes)) Assert.Equal("(())", independent.Information.Title);
        using (var control = new MemoryStream(bytes))
        using (var reader = PdfDocument.Open(control, new PdfOpenOptions { MaxDirectNesting = 3 }, TestContext.Current.CancellationToken))
            Assert.Equal("(())", reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Title);
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxDirectNesting = 2 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxDirectNesting", error.LimitName);
    }

    [Theory]
    [InlineData("odd-payload.pdf", "MalformedInput", "PDF-006")]
    [InlineData("unpaired-high.pdf", "MalformedInput", "PDF-006")]
    [InlineData("unpaired-low.pdf", "MalformedInput", "PDF-006")]
    [InlineData("non-utf16.pdf", "UnsupportedFeature", "PDF-006")]
    [InlineData("language-escape.pdf", "UnsupportedFeature", "PDF-006")]
    [InlineData("unknown-info-field.pdf", "UnsupportedFeature", "PDF-022")]
    public void RefusesIndependentMalformedOrUnsupportedInfo(string fixture, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void EmptyXmpPacketIsMalformedMetadata()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "xmp-declaration.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-022", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData(62, true)]
    [InlineData(61, false)]
    public void AggregateInfoQuotaCountsSixBomsAndAllCodeUnits(long limit, bool succeeds)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf"));
        if (succeeds)
        {
            using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxDocumentInfoBytes = limit }, TestContext.Current.CancellationToken);
            Assert.Equal("作者", reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Author);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxDocumentInfoBytes = limit }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("Open", error.Operation);
            Assert.Equal("MaxDocumentInfoBytes", error.LimitName);
        }
    }

    [Fact]
    public void InfoGetterReturnsDetachedValueButRejectsDisposedOwner()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf"));
        var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        reader.Dispose();
        Assert.Equal("AΩ😀", info!.Title);
        Assert.Throws<ObjectDisposedException>(() => reader.GetDocumentInfo(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ReadsLiteralOctalUtf16TitleWithEscapedLineContinuation()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "literal-info.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal("AΩ😀", independent.Information.Title);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("AΩ😀", reader.GetDocumentInfo(TestContext.Current.CancellationToken)!.Title);
    }

    [Fact]
    public void ReadsIndependentSixFieldHexInfoDetachedAfterDisposal()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "six-info-hex.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal("AΩ😀", independent.Information.Title);
        Assert.Equal("作者", independent.Information.Author);
        using var source = new MemoryStream(bytes);
        PdfDocumentInfo? info;
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        Assert.NotNull(info);
        Assert.Equal("AΩ😀", info.Title);
        Assert.Equal("作者", info.Author);
        Assert.Equal("Sujet", info.Subject);
        Assert.Equal("one,two", info.Keywords);
        Assert.Equal("AM tool", info.Creator);
        Assert.Equal("", info.Producer);
    }
}
