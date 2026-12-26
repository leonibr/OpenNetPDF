using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class RepeatedStructureElementReferenceTests
{
    [Fact]
    public void RepeatedRootChildReportsFirstIndexAndRootEdgeCoordinates()
    {
        using var document = Open(StructurePdf("[5 0 R 5 0 R]", Element(4)));

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("RepeatedStructureElementReference", issue.Code);
        Assert.Equal(0, issue.ExpectedElementIndex);
        Assert.Null(issue.StructureParentElementIndex);
        Assert.Equal(1, issue.StructureChildIndex);
        Assert.Equal(1, result.TotalIssueCount);
    }

    [Fact]
    public void DuplicateSiblingReportsTheFirstPreorderIndexAndDuplicateOrdinal()
    {
        using var document = Open(StructurePdf("5 0 R", Element(4, "[6 0 R 6 0 R]"), Element(5)));

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("RepeatedStructureElementReference", issue.Code);
        Assert.Equal(1, issue.ExpectedElementIndex);
        Assert.Equal(0, issue.StructureParentElementIndex);
        Assert.Equal(1, issue.StructureChildIndex);
    }

    [Fact]
    public void RepeatedElementUnderAnotherParentReportsThatRepeatedEdge()
    {
        using var document = Open(StructurePdf("[5 0 R 6 0 R]",
            Element(4, "7 0 R"), Element(4, "7 0 R"), Element(5)));

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("RepeatedStructureElementReference", issue.Code);
        Assert.Equal(1, issue.ExpectedElementIndex);
        Assert.Equal(2, issue.StructureParentElementIndex);
        Assert.Equal(0, issue.StructureChildIndex);
    }

    [Fact]
    public void AncestorCycleReportsTheRepeatedAncestorAndStopsTraversal()
    {
        using var document = Open(StructurePdf("5 0 R", Element(4, "6 0 R"), Element(5, "5 0 R")));

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        var issue = Assert.Single(result.Issues);
        Assert.Equal("RepeatedStructureElementReference", issue.Code);
        Assert.Equal(0, issue.ExpectedElementIndex);
        Assert.Equal(1, issue.StructureParentElementIndex);
        Assert.Equal(0, issue.StructureChildIndex);
    }

    [Fact]
    public void DistinctElementIdentitiesWithMatchingDictionariesRemainDistinct()
    {
        using var document = Open(StructurePdf("[5 0 R 6 0 R]", Element(4), Element(4)));

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void StrictAcquisitionRejectsFirstRepeatedReference()
    {
        using var document = Open(StructurePdf("[5 0 R 5 0 R]", Element(4)));

        var error = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void IssueLimitRetainsOnlyTheFirstRepeatedEdgeAndLaterUnsafeInputDiscardsIt()
    {
        using (var capped = Open(StructurePdf("[5 0 R 5 0 R 5 0 R]", Element(4)), maxIssues: 1))
        {
            var result = capped.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(2, result.TotalIssueCount);
            Assert.True(result.IsTruncated);
            Assert.Equal(1, result.Issue?.StructureChildIndex);
        }

        using (var unsafeDocument = Open(StructurePdf("[5 0 R 5 0 R true]", Element(4))))
        {
            var result = unsafeDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(1, result.TotalIssueCount);
            Assert.False(result.IsTruncated);
            Assert.Equal("MalformedStructure", result.Issue?.Code);
            Assert.Null(result.Issue?.ExpectedElementIndex);
            Assert.Null(result.Issue?.StructureParentElementIndex);
            Assert.Null(result.Issue?.StructureChildIndex);
        }
    }

    private static PdfDocument Open(byte[] bytes, int maxIssues = 256)
    {
        var source = new MemoryStream(bytes, writable: false);
        try { return PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = false, MaxStructureInspectionIssues = maxIssues }); }
        catch { source.Dispose(); throw; }
    }

    private static string Element(int parent, string? kids = null)
        => "<< /Type /StructElem /S /Part /P " + parent.ToString(CultureInfo.InvariantCulture) + " 0 R"
            + (kids is null ? string.Empty : " /K " + kids) + " >>";

    private static byte[] StructurePdf(string rootKids, params string[] elements)
    {
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>",
            "<< /Type /StructTreeRoot /K " + rootKids + " >>"
        };
        objects.AddRange(elements);

        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Count + 1];
        for (int index = 0; index < objects.Count; index++)
        {
            offsets[index + 1] = text.Length;
            text.Append((index + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[index]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append("\n0000000000 65535 f \n");
        for (int index = 1; index < offsets.Length; index++)
            text.Append(offsets[index].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
