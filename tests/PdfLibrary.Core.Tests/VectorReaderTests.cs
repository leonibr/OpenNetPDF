using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class VectorReaderTests
{
    [Theory]
    [InlineData("padded-number.pdf")]
    [InlineData("range-edge.pdf")]
    public void PaddedAndExactBoundaryOperandsPreserveLiteralPage(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("range-outside.pdf", "UnsupportedFeature", "PDF-010")]
    [InlineData("exponent-number.pdf", "MalformedInput", "PDF-001")]
    [InlineData("state-underflow.pdf", "MalformedInput", "PDF-001")]
    [InlineData("filtered-content.pdf", "MalformedInput", "PDF-001")]
    public void IndependentRicherSyntaxAndNumericRefusalsRemainDistinct(string name, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData("in-path-transform.pdf")]
    [InlineData("contents-array.pdf")]
    public void SupportedTransformAndContentArrayKeepLiteralGeometry(string name)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }

    [Theory]
    [InlineData("nested-nonzero.pdf", 100)]
    [InlineData("nested-evenodd.pdf", 100)]
    [InlineData("clip-restored.pdf", 100)]
    [InlineData("composed-transform.pdf", 150)]
    public void IndependentFillClipAndCompositionKeepLiteralGeometry(string name, int height)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));
        using var oracle = OracleDocument.Open(bytes); Assert.Equal(height, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, height), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Fact]
    public void PreviouslyRefusedI02EmptyUnfilteredStreamIsNowSupported()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "contents-stream.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Null(reader.GetDocumentInfo(TestContext.Current.CancellationToken));
    }
    [Fact]
    public void IndependentClipAndEndPathAreBoundedUnfilteredContent()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "clipped-fill.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Fact]
    public void IndependentBalancedTransformHasDeclaredPageGeometry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "transformed-triangle.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(400, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 400, 400), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Fact]
    public void IndependentCubicStrokeHasLiteralPageGeometry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "cubic-stroke.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Theory]
    [InlineData("wrong-arity.pdf", "MalformedInput", "PDF-001")]
    [InlineData("missing-point.pdf", "MalformedInput", "PDF-001")]
    [InlineData("unfinished-path.pdf", "MalformedInput", "PDF-001")]
    [InlineData("outside-grid.pdf", "UnsupportedFeature", "PDF-010")]
    [InlineData("stream-cr.pdf", "MalformedInput", "PDF-001")]
    [InlineData("length-truncation.pdf", "MalformedInput", "PDF-001")]
    public void IndependentContentFailuresRetainPublicClassification(string fixture, string code, string feature)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void CrLfInitialAndOptionalDelimiterPreserveExactDataLength()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rectangle-crlf.pdf"));
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    [Fact]
    public void IndependentRectangleIncludesFinalDataLfWithoutExtraDelimiter()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "rectangle.pdf"));
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
}
