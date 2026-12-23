using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class MultipageReaderTests
{
    [Theory]
    [InlineData("duplicate-descendant.pdf")]
    [InlineData("intermediate-count.pdf")]
    [InlineData("wrong-immediate-parent.pdf")]
    public void RejectsIndependentHierarchicalInvariantViolations(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.True(error.SourceOffset is null || error.SourceOffset >= 0 && error.SourceOffset < source.Length);
    }

    [Fact]
    public void PagesWithoutResourceDeclarationsRetainInheritedGeometry()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "missing-all-resources.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 300, 400), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 200, 250), reader.GetPageInfo(1, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(2, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void NullInheritableDictionaryEntriesDoNotOverrideNearestAncestor()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "null-inheritance.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("MaxPages")]
    [InlineData("MaxCollectionEntries")]
    [InlineData("MaxAccountedStorageBytes")]
    [InlineData("MaxWorkPerOperation")]
    public void IndependentThousandLeavesHonorFinitePublicQuotas(string limit)
    {
        var options = limit switch
        {
            "MaxPages" => new PdfOpenOptions { MaxPages = 999 },
            "MaxCollectionEntries" => new PdfOpenOptions { MaxCollectionEntries = 999 },
            "MaxAccountedStorageBytes" => new PdfOpenOptions { MaxAccountedStorageBytes = 65_536 },
            "MaxWorkPerOperation" => new PdfOpenOptions { MaxWorkPerOperation = 1000 },
            _ => throw new InvalidOperationException()
        };
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "thousand-literal-pages.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(limit, error.LimitName);
    }

    [Fact]
    public void ReadsIndependentThousandLeavesInOrderUnderFiniteDefaults()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "thousand-literal-pages.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(1000, independent.NumberOfPages);
        Assert.Equal(612, independent.GetPage(1000).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1000).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1000, reader.PageCount);
        for (var i = 0; i < 1000; i++)
        {
            var info = reader.GetPageInfo(i, TestContext.Current.CancellationToken);
            Assert.Equal(i, info.PageIndex);
            Assert.Equal(new PdfPageBox(0, 0, 612, 792), info.MediaBox);
        }
    }

    [Fact]
    public void ReadsNearestIndependentInheritanceInKidsOrderWithLegalOverrides()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "nearest-inheritance.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(3, independent.NumberOfPages);
        Assert.Equal(300, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(400, independent.GetPage(1).MediaBox.Bounds.Top);
        Assert.Equal(200, independent.GetPage(2).MediaBox.Bounds.Right);
        Assert.Equal(250, independent.GetPage(2).MediaBox.Bounds.Top);
        Assert.Equal(612, independent.GetPage(3).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(3).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 300, 400), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 200, 250), reader.GetPageInfo(1, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(2, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("invalid-leaf-rotate.pdf")]
    [InlineData("invalid-overridden-rotate.pdf")]
    public void InvalidRotationDeclarationIsMalformedEvenWhenOverridden(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void PreviouslyUnsupportedTwoDistinctLeavesNowHaveTwoLetterPages()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "two-leaves.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(1, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void InvalidIndexOnTwoPagesPrecedesCancellationWithoutInvalidatingReader(int index)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "two-distinct-pages.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Equal("pageIndex", Assert.Throws<ArgumentOutOfRangeException>(() => reader.GetPageInfo(index, cancellation.Token)).ParamName);
        Assert.Equal(2, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 300, 400), reader.GetPageInfo(1, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void ReadsExistingLiteralRootInheritedLetterBox()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "inherited-box.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Fact]
    public void OpensIndependentTwoPageFixtureWithDetachedOrderedGeometry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "two-distinct-pages.pdf"));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal(2, independent.NumberOfPages);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
        Assert.Equal(300, independent.GetPage(2).MediaBox.Bounds.Right);
        Assert.Equal(400, independent.GetPage(2).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        PdfPageInfo first;
        PdfPageInfo second;
        using (var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
        {
            Assert.Equal(2, reader.PageCount);
            first = reader.GetPageInfo(0, TestContext.Current.CancellationToken);
            second = reader.GetPageInfo(1, TestContext.Current.CancellationToken);
        }
        Assert.Equal(0, first.PageIndex);
        Assert.Equal(1, second.PageIndex);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), first.MediaBox);
        Assert.Equal(new PdfPageBox(0, 0, 300, 400), second.MediaBox);
    }
}
