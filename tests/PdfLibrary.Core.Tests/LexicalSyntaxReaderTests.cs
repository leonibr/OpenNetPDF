using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class LexicalSyntaxReaderTests
{
    [Theory]
    [InlineData("dot-only")]
    [InlineData("two-dots")]
    [InlineData("missing-array-close")]
    [InlineData("missing-dictionary-close")]
    [InlineData("count-overflow")]
    public void MalformedSyntaxIsRejectedAtOpen(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("layout-lf", 0d, 0d)]
    [InlineData("layout-cr", 0d, 0d)]
    [InlineData("layout-crlf", 0d, 0d)]
    [InlineData("decimal-forms", -0.5d, 0.25d)]
    public void LegalSyntaxRetainsLiteralPageGeometry(string fixture, double left, double bottom)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(left, bottom, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        TestContext.Current.TestOutputHelper!.WriteLine(oracle.GetPage(1).Dictionary.ToString());
        // Use PdfPig's documented raw dictionary for source coordinates; its
        // display MediaBox reports a different origin for decimal-forms.
        var box = Assert.IsType<UglyToad.PdfPig.Tokens.ArrayToken>(oracle.GetPage(1).Dictionary.Data["MediaBox"]);
        Assert.Equal(4, box.Data.Count);
        Assert.Equal(left, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[0]).Data);
        Assert.Equal(bottom, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[1]).Data);
        Assert.Equal(612d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[2]).Data);
        Assert.Equal(792d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[3]).Data);
    }
}
