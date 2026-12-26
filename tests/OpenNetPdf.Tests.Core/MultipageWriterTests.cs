using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class MultipageWriterTests
{
    [Theory]
    [InlineData(4, true)]
    [InlineData(3, false)]
    public void ObjectBudgetCountsCatalogRootAndEachPageAtomically(int maximum, bool accepted)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxIndirectObjects = maximum });
        builder.AddPage(new PdfPageSize(612, 792));
        if (accepted) builder.AddPage(new PdfPageSize(300, 400));
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.AddPage(new PdfPageSize(300, 400)));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxIndirectObjects", error.LimitName);
            Assert.Equal("AddPage", error.Operation);
        }
        using var output = new MemoryStream();
        Assert.Equal(accepted ? 2 : 1, builder.Save(output, cancellationToken: TestContext.Current.CancellationToken).PageCount);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal(accepted ? 2 : 1, independent.NumberOfPages);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
    }

    [Fact]
    public void ThirdPageBeyondMaxPagesPreservesTwoAdmittedPages()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxPages = 2 });
        builder.AddPage(new PdfPageSize(612, 792));
        builder.AddPage(new PdfPageSize(300, 400));
        var error = Assert.Throws<PdfException>(() => builder.AddPage(new PdfPageSize(100, 200)));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("AddPage", error.Operation);
        Assert.Equal("MaxPages", error.LimitName);
        using var output = new MemoryStream();
        Assert.Equal(2, builder.Save(output, cancellationToken: TestContext.Current.CancellationToken).PageCount);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal(2, independent.NumberOfPages);
        Assert.Equal(300, independent.GetPage(2).MediaBox.Bounds.Right);
    }

    [Fact]
    public void TwoBlankPagesRetainInsertionOrderAndLiteralGeometry()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.AddPage(new PdfPageSize(300, 400));
        using var output = new MemoryStream();
        var report = builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, report.PageCount);
        Assert.Equal(output.Length, report.BytesWritten);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(2, oracle.NumberOfPages);
        Assert.Equal(612, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, oracle.GetPage(1).MediaBox.Bounds.Top);
        Assert.Equal(300, oracle.GetPage(2).MediaBox.Bounds.Right);
        Assert.Equal(400, oracle.GetPage(2).MediaBox.Bounds.Top);
        Assert.All(new[] { oracle.GetPage(1), oracle.GetPage(2) }, page =>
        {
            Assert.Equal(0, page.MediaBox.Bounds.Left);
            Assert.Equal(0, page.MediaBox.Bounds.Bottom);
        });
    }
}
