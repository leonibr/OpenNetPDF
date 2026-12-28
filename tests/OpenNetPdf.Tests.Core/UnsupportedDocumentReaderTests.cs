using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;
using UglyToad.PdfPig.Tokens;

namespace OpenNetPdf.Tests.Core;

public sealed class UnsupportedDocumentReaderTests
{
    [Theory]
    [InlineData("nonempty-resources", 0)]
    [InlineData("rotate", 90)]
    public void SupportedResourcesAndRotationRetainIndependentPageFacts(string fixture, int rotation)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new MemoryStream(bytes);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        Assert.Equal(rotation, reader.GetPageInfo(0, TestContext.Current.CancellationToken).Rotation);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        for (var i = 1; i <= oracle.NumberOfPages; i++)
        {
            var box = Assert.IsType<ArrayToken>(oracle.GetPage(i).Dictionary.Data["MediaBox"]);
            Assert.Equal(4, box.Data.Count);
            Assert.Equal(0d, Assert.IsType<NumericToken>(box.Data[0]).Data);
            Assert.Equal(0d, Assert.IsType<NumericToken>(box.Data[1]).Data);
            Assert.Equal(612d, Assert.IsType<NumericToken>(box.Data[2]).Data);
            Assert.Equal(792d, Assert.IsType<NumericToken>(box.Data[3]).Data);
        }
    }

    [Fact]
    public void EncryptedDocumentWithoutCredentialsRetainsSecurityDiagnostic()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "encrypted-rc4.pdf"));
        using var source = new MemoryStream(bytes);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-050", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        using var oracle = OracleDocument.Open(bytes, new UglyToad.PdfPig.ParsingOptions { Password = "fixture-user" });
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(612d, oracle.GetPage(1).Width);
        Assert.Equal(792d, oracle.GetPage(1).Height);
    }
}
