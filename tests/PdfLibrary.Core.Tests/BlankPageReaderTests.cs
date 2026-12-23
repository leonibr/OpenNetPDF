using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class BlankPageReaderTests
{
    [Fact]
    public void CatalogPagesSelfReferenceIsMalformedInsteadOfUnsupported()
    {
        // Equal-width substitution preserves every independently worked xref offset.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));
        var text = System.Text.Encoding.ASCII.GetString(bytes);
        Assert.Contains("/Pages 2 0 R", text);
        var malformed = System.Text.Encoding.ASCII.GetBytes(text.Replace("/Pages 2 0 R", "/Pages 1 0 R", StringComparison.Ordinal));
        Assert.Equal(bytes.Length, malformed.Length);
        Assert.Equal("xref", System.Text.Encoding.ASCII.GetString(malformed, 203, 4));
        using var source = new MemoryStream(malformed);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
    }

    [Fact]
    public void PageInformationHasLiteralLetterBoxAndSurvivesOwnerDisposal()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var page = document.GetPageInfo(0, TestContext.Current.CancellationToken);
        Assert.Equal(0, page.PageIndex);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), page.MediaBox);
        document.Dispose();
        Assert.Equal(0, page.PageIndex);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), page.MediaBox);
    }

    [Fact]
    public void OpensPinnedBlankLetterWithOnePage()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
    }
}
