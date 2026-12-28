using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureRootContentDiagnosticTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task InspectionAggregatesRootContentChildrenWithOriginalOrdinals()
    {
        var bytes = RootContentPdf("[0 null << /Type /MCR >> << /Type /OBJR >> 5 0 R]");
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, OpenOptions(), TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.True(result.TotalIssueCount == 3, $"Expected three root findings; got {result.TotalIssueCount}: "
            + string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.SourceOffset}:{issue.StructureChildIndex}")));
        Assert.False(result.IsTruncated);
        Assert.All(result.Issues, issue => Assert.Equal("RootStructureContentChild", issue.Code));
        Assert.All(result.Issues, issue => Assert.Null(issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 2, 3 }, result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex, issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex, issue.StructureChildIndex)));
    }

    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData("0")]
    [InlineData("<< /Type /MCR >>")]
    [InlineData("<< /Type /OBJR >>")]
    public void ASingleRootContentChildHasOrdinalZeroAndStrictAcquisitionStillFails(string child)
    {
        using var source = new MemoryStream(RootContentPdf(child), writable: false);
        using var document = PdfDocument.Open(source, OpenOptions(), cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("RootStructureContentChild", result.Issue?.Code);
        Assert.Null(result.Issue?.StructureParentElementIndex);
        Assert.Equal(0, result.Issue?.StructureChildIndex);
        var error = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
    }

    [Fact]
    public void IssueLimitRetainsOnlyTheDeterministicRootSequencePrefix()
    {
        using var source = new MemoryStream(RootContentPdf("[0 << /Type /MCR >> << /Type /OBJR >> 5 0 R]"), writable: false);
        using var document = PdfDocument.Open(source, OpenOptions(maxInspectionIssues: 2), cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.TotalIssueCount == 3, $"Expected three root findings; got {result.TotalIssueCount}: "
            + string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.SourceOffset}:{issue.StructureChildIndex}")));
        Assert.True(result.IsTruncated);
        Assert.Equal(new int?[] { 0, 1 }, result.Issues.Select(issue => issue.StructureChildIndex));
    }

    [Fact]
    public void LaterUnsafeRootChildDiscardsEarlierFindings()
    {
        using var source = new MemoryStream(RootContentPdf("[0 << /Type /MCR >> true]"), writable: false);
        using var document = PdfDocument.Open(source, OpenOptions(), cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, result.TotalIssueCount);
        Assert.False(result.IsTruncated);
        Assert.Equal("MalformedStructure", result.Issue?.Code);
        Assert.Null(result.Issue?.StructureParentElementIndex);
        Assert.Null(result.Issue?.StructureChildIndex);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("<< /Type /MCR /Pg 3 0 R /MCID 0 >>")]
    public async Task StructElemAndNestedContentItemsRemainSupportedControls(string nestedChild)
    {
        using var source = new MemoryStream(RootContentPdf("5 0 R", nestedChild), writable: false);
        using var document = PdfDocument.Open(source, OpenOptions(), TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(TestContext.Current.CancellationToken);

        Assert.NotNull(result.Structure);
        Assert.Empty(result.Issues);
        Assert.NotNull(asyncResult.Structure);
        Assert.Empty(asyncResult.Issues);
    }

    private static PdfOpenOptions OpenOptions(int maxInspectionIssues = 256) => new()
    {
        LeaveOpen = true,
        MaxPages = 1,
        MaxIndirectObjects = 16,
        MaxStructureElements = 4,
        MaxStructureNodes = 8192,
        MaxStructureDepth = 4,
        MaxStructureContentItems = 8,
        MaxStructureParentTreeEntries = 4,
        MaxStructureInspectionIssues = maxInspectionIssues,
        MaxContentOperatorsPerPage = 32,
        MaxContentBytesPerStream = 256,
        MaxAccountedStorageBytes = 1024 * 1024,
        MaxWorkPerOperation = 100_000,
        MaxLifetimeWork = 200_000,
        Deadline = TimeSpan.FromSeconds(10)
    };

    private static byte[] RootContentPdf(string rootKids, string nestedChild = "<< /Type /MCR /Pg 3 0 R /MCID 0 >>")
    {
        const string pageContent = "/Span <</MCID 0>> BDC EMC\n";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 8 0 R /StructParents 0 >>",
            "<< /Type /StructTreeRoot /K " + rootKids + " /ParentTree 7 0 R /ParentTreeNextKey 1 >>",
            "<< /Type /StructElem /S /Document /P 4 0 R /Pg 3 0 R /K " + nestedChild + " >>",
            "<< >>",
            "<< /Nums [0 [5 0 R]] >>",
            "<< /Length " + pageContent.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + pageContent + "endstream"
        ];
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (int index = 0; index < objects.Length; index++)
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
