using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class GraphGeometryReaderTests
{
    [Theory]
    [InlineData("nonpositive-box")]
    [InlineData("reversed-box")]
    public void FiniteBoxOutsideOrderedPositiveSubsetIsUnsupported(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, source.Length - 1);
    }

    [Fact]
    public void ValidPositiveBoxOutsideCoordinateSubsetIsUnsupported()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "box-outside-subset.pdf"));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, bytes.LongLength - 1);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var box = Assert.IsType<UglyToad.PdfPig.Tokens.ArrayToken>(oracle.GetPage(1).Dictionary.Data["MediaBox"]);
        Assert.Equal(4, box.Data.Count);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[0]).Data);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[1]).Data);
        Assert.Equal(14401d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[2]).Data);
        Assert.Equal(792d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[3]).Data);
    }

    [Theory]
    [InlineData("missing-parent")]
    [InlineData("parent-is-catalog")]
    [InlineData("count-kids-mismatch")]
    [InlineData("duplicate-leaf-kid")]
    [InlineData("root-is-own-kid")]
    [InlineData("leaf-type-catalog")]
    public void InvalidRequiredGraphOrBoxIsMalformedAtOpen(string fixture)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, source.Length - 1);
    }
}
