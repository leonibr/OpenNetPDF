using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class RevisionShadowTests
{
    [Theory]
    [InlineData("local-duplicate")]
    [InlineData("required-null-root")]
    public void LocalDuplicateAndCurrentNullRootRemainMalformed(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void UnrelatedShadowedBodyIsNotEagerlyParsedEvenWhenItsTokenExceedsCurrentLimit()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-shadowed-unrelated-body.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal(100, oracle.GetPage(1).Width);
            Assert.Equal(100, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxTokenBytes = 64 }, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("MaxIndirectObjects", 9, 8)]
    [InlineData("MaxLifetimeContentBytes", 779, 778)]
    public void ShadowedContainerRowsAndOlderIndexBytesStillChargeFinitePolicies(string limit, long enough, long shortByOne)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-container-replace.pdf"));
        PdfOpenOptions Limits(long amount) => limit == "MaxIndirectObjects"
            ? new PdfOpenOptions { MaxIndirectObjects = checked((int)amount) }
            : new PdfOpenOptions { MaxLifetimeContentBytes = amount };
        using (var source = new MemoryStream(bytes, writable: false))
        using (var reader = PdfDocument.Open(source, Limits(enough), TestContext.Current.CancellationToken))
        {
            Assert.Equal("Latest container", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
            Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        }
        using var low = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(low, Limits(shortByOne), TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal(limit, error.LimitName);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("length")]
    [InlineData("extends")]
    public void SelectedContainerCanUseAReplacedCurrentOrdinaryLink(string kind)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-" + kind + "-valid.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("object stream", oracle.Information.Title);
            Assert.Equal(100, oracle.GetPage(1).Width);
            Assert.Equal(100, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("length")]
    [InlineData("extends")]
    public void SelectedContainerCannotRepairAnInvalidCurrentLinkFromItsOldDefinition(string kind)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-" + kind + "-invalid.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void ReplacedCurrentContainerSuppliesBothCompressedPageAndInfo()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-container-replace.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            Assert.Equal("Latest container", oracle.Information.Title);
            Assert.Equal(120, oracle.GetPage(1).Width);
            Assert.Equal(140, oracle.GetPage(1).Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Latest container", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("generation")]
    [InlineData("wrong-type")]
    public void CurrentUnavailableOrWrongContainerCannotReuseTheOlderContainer(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-container-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("generation")]
    [InlineData("wrong-type")]
    public void CompressedInfoAloneCannotReuseAnUnavailableCurrentContainer(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-info-container-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("generation")]
    [InlineData("wrong-type")]
    public void CompressedPageAloneCannotReuseAnUnavailableCurrentContainer(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-page-container-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void LatestDescriptorWinsEvenWhenOlderOffsetAndGenerationAreHigher()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-lower-current-descriptor.pdf"));
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes))
        {
            var page = oracle.GetPage(1);
            Assert.Equal(120, page.Width);
            Assert.Equal(140, page.Height);
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("absent")]
    [InlineData("null-key")]
    [InlineData("free")]
    [InlineData("free-matching")]
    [InlineData("missing")]
    [InlineData("out-size")]
    [InlineData("stale")]
    [InlineData("null-entry")]
    public void LatestUnavailableOptionalInfoDoesNotInheritTheOlderTitle(string mode)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "optional-info-" + mode + ".pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(reader.GetDocumentInfo(TestContext.Current.CancellationToken));
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void LatestMatchingLiveInfoWithWrongKnownTypeRemainsMalformed()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "optional-info-wrong-live.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void LatestGenerationOnePageCannotRepairAStaleGenerationZeroReference()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-required-stale-page.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void LatestUnknownTypeNullPageCannotResurrectAnOlderLivePage()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "stream-required-null-page.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void LatestFreePageCannotResurrectAnOlderLivePageEvenWithMatchingReferenceGeneration()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "classic-required-free-page.pdf"));
        using var source = new MemoryStream(bytes, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }
}
