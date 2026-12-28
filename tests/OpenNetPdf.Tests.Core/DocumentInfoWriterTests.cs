using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class DocumentInfoWriterTests
{
    [Fact]
    public void ReplacementStorageAdmissionPreservesPriorLargeTitle()
    {
        // Save peak:4096 owner +584 page/array +20384 retained title +128 cleartext
        // +16384 writer +72 offsets +576 prepared-document formatter =42224.
        // Keeping both titles during replacement instead needs45448, so it must fail.
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAccountedStorageBytes = 42_224 });
        builder.AddPage(new PdfPageSize(612, 792));
        var original = new string('A', 10_000);
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = original }, TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = new string('B', 10_000) }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxAccountedStorageBytes", error.LimitName);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal(original, independent.Information.Title);
    }

    [Fact]
    public void InfoObjectAdmissionFailurePreservesOnePageWithoutInfo()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxIndirectObjects = 3 });
        builder.AddPage(new PdfPageSize(612, 792));
        var error = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = "new" }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxIndirectObjects", error.LimitName);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Info", System.Text.Encoding.ASCII.GetString(output.ToArray()));
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal(1, independent.NumberOfPages);
    }

    [Fact]
    public void EmptySetterVisitsConsumeLifetimeWork()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxLifetimeWork = 3 });
        builder.SetDocumentInfo(new PdfDocumentInfo(), TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(null, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("SetDocumentInfo", error.Operation);
        Assert.Equal("MaxLifetimeWork", error.LimitName);
    }

    [Fact]
    public void NullClearsInfoWhileAllNullValuePreservesPresentEmptyDictionary()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.SetDocumentInfo(new PdfDocumentInfo(), TestContext.Current.CancellationToken);
        using var first = new MemoryStream();
        builder.Save(first, cancellationToken: TestContext.Current.CancellationToken);
        using var firstReader = PdfDocument.Open(new MemoryStream(first.ToArray()), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(new PdfDocumentInfo(), firstReader.GetDocumentInfo(TestContext.Current.CancellationToken));
        builder.SetDocumentInfo(null, TestContext.Current.CancellationToken);
        using var second = new MemoryStream();
        builder.Save(second, cancellationToken: TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Info", System.Text.Encoding.ASCII.GetString(second.ToArray()));
        using var secondReader = PdfDocument.Open(new MemoryStream(second.ToArray()), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(secondReader.GetDocumentInfo(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(0xD800)]
    [InlineData(0xDC00)]
    public void InvalidSurrogateSetterPreservesPreviouslyCommittedInfo(int codeUnit)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = "old" }, TestContext.Current.CancellationToken);
        Assert.Equal("info", Assert.Throws<ArgumentException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = new string((char)codeUnit, 1) }, TestContext.Current.CancellationToken)).ParamName);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal("old", independent.Information.Title);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(9, false)]
    public void SetterTextQuotaIncludesBomAndSupplementaryCodeUnits(long limit, bool succeeds)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxDocumentInfoBytes = limit });
        builder.AddPage(new PdfPageSize(612, 792));
        if (succeeds) builder.SetDocumentInfo(new PdfDocumentInfo { Title = "AΩ😀" }, TestContext.Current.CancellationToken);
        else
        {
            var error = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = "AΩ😀" }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxDocumentInfoBytes", error.LimitName);
        }
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var reader = PdfDocument.Open(new MemoryStream(output.ToArray()), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(succeeds ? "AΩ😀" : null, reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
    }

    [Fact]
    public void CancelledSetterPreservesInfoAndAllowsSubsequentSave()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = "old" }, TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = "new" }, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal("old", independent.Information.Title);
    }

    [Fact]
    public void SetterAdmitsEachSurrogateCodeUnitBeforeExaminingIt()
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 3 });
        var error = Assert.Throws<PdfException>(() => builder.SetDocumentInfo(new PdfDocumentInfo { Title = "A\uD800A" }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxWorkPerOperation", error.LimitName);
        Assert.Equal("SetDocumentInfo", error.Operation);
    }

    [Fact]
    public void WritesAllSixIndependentInfoFieldsWithoutAutomaticValues()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.SetDocumentInfo(new PdfDocumentInfo
        { Title = "AΩ😀", Author = "作者", Subject = "Sujet", Keywords = "one,two", Creator = "AM tool", Producer = "" }, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var independent = OracleDocument.Open(output.ToArray());
        Assert.Equal("AΩ😀", independent.Information.Title);
        Assert.Equal("作者", independent.Information.Author);
        Assert.Equal("Sujet", independent.Information.Subject);
        Assert.Equal("one,two", independent.Information.Keywords);
        Assert.Equal("AM tool", independent.Information.Creator);
        Assert.Equal("", independent.Information.Producer);
        Assert.Contains("/Producer <FEFF>", System.Text.Encoding.ASCII.GetString(output.ToArray()));
    }

    [Fact]
    public void WritesLiteralSupplementaryUnicodeTitleAsUtf16BigEndianHex()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new PdfPageSize(612, 792));
        builder.SetDocumentInfo(new PdfDocumentInfo { Title = "AΩ😀" }, TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        var report = builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        var bytes = output.ToArray();
        Assert.Equal(bytes.Length, report.BytesWritten);
        Assert.Equal(1, report.PageCount);
        Assert.Contains("/Title <FEFF004103A9D83DDE00>", System.Text.Encoding.ASCII.GetString(bytes));
        using var independent = OracleDocument.Open(bytes);
        Assert.Equal("AΩ😀", independent.Information.Title);
        Assert.Equal(1, independent.NumberOfPages);
        Assert.Equal(612, independent.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, independent.GetPage(1).MediaBox.Bounds.Top);
    }
}

