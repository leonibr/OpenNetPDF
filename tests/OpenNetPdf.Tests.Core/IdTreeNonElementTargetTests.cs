using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class IdTreeNonElementTargetTests
{
    [Theory]
    [InlineData("null")]
    [InlineData("42")]
    public async Task MatchingIdWithIndirectNullOrScalarTargetReportsOnlyExpectedIndex(string target)
    {
        byte[] pdf = IdTreePdf(firstTreeValue: "9 0 R", firstTarget: target);
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("IdTreeValueNotElement", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
        Assert.Null(result.Issue?.PageIndex);
        Assert.Null(result.Issue?.MarkedContentId);
        Assert.Null(asyncResult.Structure);
        Assert.Equal(result.TotalIssueCount, asyncResult.TotalIssueCount);
        Assert.Equal("IdTreeValueNotElement", asyncResult.Issue?.Code);
        Assert.Equal<int?>(0, asyncResult.Issue?.ExpectedElementIndex);
        Assert.Null(asyncResult.Issue?.ActualElementIndex);

        using var strictSource = new MemoryStream(pdf, writable: false);
        using var strictDocument = PdfDocument.Open(strictSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictError = Assert.Throws<PdfException>(() => strictDocument.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictError.Code);
        Assert.Equal("PDF-055", strictError.FeatureId);

        using var strictAsyncSource = new MemoryStream(pdf, writable: false);
        using var strictAsyncDocument = PdfDocument.Open(strictAsyncSource, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var strictAsyncError = await Assert.ThrowsAsync<PdfException>(() => strictAsyncDocument.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", strictAsyncError.Code);
        Assert.Equal("PDF-055", strictAsyncError.FeatureId);
    }

    [Fact]
    public void MatchingNonDictionaryTargetsRespectIssueCapAndRetainOrderedPrefix()
    {
        using var source = new MemoryStream(IdTreePdf(
            firstTreeValue: "9 0 R", secondTreeValue: "10 0 R", firstTarget: "null", secondTarget: "false"),
            writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions {
            LeaveOpen = true, MaxStructureInspectionIssues = 1
        }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal(2, result.TotalIssueCount);
        Assert.True(result.IsTruncated);
        Assert.Single(result.Issues);
        Assert.Equal("IdTreeValueNotElement", result.Issue?.Code);
        Assert.Equal<int?>(0, result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Theory]
    [InlineData("99 0 R", "42", false, false)]
    [InlineData("9 0 R", "42", true, false)]
    [InlineData("9 0 R", "<< /Type /Other >>", false, false)]
    [InlineData("9 0 R", "[]", false, false)]
    [InlineData("9 0 R", "42", false, true)]
    public void UnmatchedUnsafeOrUnequalCardinalityTargetsRemainGeneric(
        string value, string target, bool omitSecondEntry, bool useUnmatchedKey)
    {
        using var source = new MemoryStream(IdTreePdf(
            firstTreeValue: value,
            firstTarget: target,
            omitSecondEntry: omitSecondEntry,
            firstTreeKey: useUnmatchedKey ? "aardvark" : "alpha"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    [Fact]
    public void LaterUnsafeIdTreeTargetDiscardsEarlierNonElementFinding()
    {
        using var source = new MemoryStream(IdTreePdf(
            firstTreeValue: "9 0 R", secondTreeValue: "99 0 R", firstTarget: "null"), writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.Single(result.Issues);
        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.ExpectedElementIndex);
        Assert.Null(result.Issue?.ActualElementIndex);
    }

    private static byte[] IdTreePdf(string firstTreeValue, string secondTreeValue = "7 0 R",
        string firstTarget = "null", string secondTarget = "null", string firstTreeKey = "alpha",
        bool omitSecondEntry = false)
    {
        const string content = "/Figure <</MCID 0>> BDC 10 10 m 20 10 l 15 20 l h f EMC\n";
        string secondEntry = omitSecondEntry ? string.Empty : " (beta) " + secondTreeValue;
        return WritePdf([
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            "<< /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 8 0 R /ParentTreeNextKey 1 /IDTree << /Names [("
                + firstTreeKey + ") " + firstTreeValue + secondEntry + "] >> >>",
            "<< /Type /StructElem /S /Document /ID (alpha) /P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /Figure /ID (beta) /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Nums [0 [7 0 R]] >>",
            firstTarget,
            secondTarget
        ]);
    }

    private static byte[] WritePdf(string[] objects)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++)
        {
            offsets[index + 1] = text.Length;
            text.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
