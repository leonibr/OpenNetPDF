using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class LexicalQuotaReaderTests
{
    [Fact]
    public void ThirteenByteTokenIsAdmittedAtThirteen()
        => AssertOneLetter("token-thirteen", new PdfOpenOptions { MaxTokenBytes = 13 });

    [Fact]
    public void ThirteenByteTokenIsRejectedAtTwelve()
        => AssertLimit("token-thirteen", new PdfOpenOptions { MaxTokenBytes = 12 }, "MaxTokenBytes");

    [Fact]
    public void TwoDirectContainerLevelsAreAdmittedAtTwo()
        => AssertOneLetter("blank-letter", new PdfOpenOptions { MaxDirectNesting = 2 });

    [Fact]
    public void TwoDirectContainerLevelsAreRejectedAtOne()
        => AssertLimit("blank-letter", new PdfOpenOptions { MaxDirectNesting = 1 }, "MaxDirectNesting");

    [Fact]
    public void FiveLeafEntriesAreAdmittedAtFive()
        => AssertOneLetter("leaf-five-entries", new PdfOpenOptions { MaxCollectionEntries = 5 });

    [Fact]
    public void FiveLeafEntriesAreRejectedAtFour()
        => AssertLimit("leaf-five-entries", new PdfOpenOptions { MaxCollectionEntries = 4 }, "MaxCollectionEntries");

    private static void AssertLimit(string fixture, PdfOpenOptions options, string limitName)
    {
        using var source = OpenFixture(fixture);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation);
        Assert.Equal(limitName, error.LimitName);
    }

    private static void AssertOneLetter(string fixture, PdfOpenOptions options)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
        using var source = new MemoryStream(bytes);
        using var document = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var box = Assert.IsType<UglyToad.PdfPig.Tokens.ArrayToken>(oracle.GetPage(1).Dictionary.Data["MediaBox"]);
        Assert.Equal(4, box.Data.Count);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[0]).Data);
        Assert.Equal(0d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[1]).Data);
        Assert.Equal(612d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[2]).Data);
        Assert.Equal(792d, Assert.IsType<UglyToad.PdfPig.Tokens.NumericToken>(box.Data[3]).Data);
    }

    [Theory]
    [InlineData("invalid-name-hex")]
    [InlineData("decoded-name-zero")]
    public void InvalidNameIsMalformedAtOpen(string fixture)
    {
        using var source = OpenFixture(fixture);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    private static FileStream OpenFixture(string fixture)
        => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture + ".pdf"));
}
