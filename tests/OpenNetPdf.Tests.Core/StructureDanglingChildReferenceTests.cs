using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureDanglingChildReferenceTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task InspectionAggregatesOnlyDanglingIndirectKChildrenWithStableCoordinates()
    {
        var bytes = DanglingChildrenPdf();
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 4 }, cancellationToken: TestContext.Current.CancellationToken);

        var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        var asyncResult = await document.ValidateStructureAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(result.Structure);
        Assert.True(result.TotalIssueCount == 3, $"Expected three dangling-child findings; got {result.TotalIssueCount}: "
            + string.Join(", ", result.Issues.Select(issue => $"{issue.Code}@{issue.SourceOffset}:{issue.StructureChildIndex}")));
        Assert.False(result.IsTruncated);
        Assert.Equal(new[] { "BrokenStructureChildReference", "BrokenStructureChildReference", "BrokenStructureChildReference" },
            result.Issues.Select(issue => issue.Code));
        Assert.Equal(new int?[] { null, 0, null }, result.Issues.Select(issue => issue.StructureParentElementIndex));
        Assert.Equal(new int?[] { 0, 0, 3 }, result.Issues.Select(issue => issue.StructureChildIndex));
        Assert.Equal(result.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex, issue.StructureChildIndex)),
            asyncResult.Issues.Select(issue => (issue.Code, issue.StructureParentElementIndex, issue.StructureChildIndex)));

        using var cappedSource = new MemoryStream(bytes, writable: false);
        using var cappedDocument = PdfDocument.Open(cappedSource, new PdfOpenOptions { LeaveOpen = true, MaxStructureInspectionIssues = 2 }, cancellationToken: TestContext.Current.CancellationToken);
        var capped = cappedDocument.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(3, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Equal(new int?[] { 0, 0 }, capped.Issues.Select(issue => issue.StructureChildIndex));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task StrictAcquisitionRejectsFirstDanglingChildAndUnsafeLaterSiblingDiscardsFindings()
    {
        using (var source = new MemoryStream(DanglingChildrenPdf(), writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken))
        {
            var error = Assert.Throws<PdfException>(() => document.GetStructure(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("MalformedInput", error.Code);
            Assert.Equal("PDF-055", error.FeatureId);
        }

        using (var source = new MemoryStream(DanglingChildrenPdf(), writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken))
        {
            var error = await Assert.ThrowsAsync<PdfException>(() => document.GetStructureAsync(cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("MalformedInput", error.Code);
            Assert.Equal("PDF-055", error.FeatureId);
        }

        using (var source = new MemoryStream(DanglingChildrenPdf(malformedLaterSibling: true), writable: false))
        using (var document = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken))
        {
            var result = document.ValidateStructure(cancellationToken: TestContext.Current.CancellationToken);
            Assert.Null(result.Structure);
            Assert.Equal(1, result.TotalIssueCount);
            Assert.False(result.IsTruncated);
            Assert.Equal("MalformedStructure", result.Issue?.Code);
            Assert.Null(result.Issue?.StructureParentElementIndex);
            Assert.Null(result.Issue?.StructureChildIndex);
        }
    }

    private static byte[] DanglingChildrenPdf(bool malformedLaterSibling = false)
    {
        var objects = new string?[15];
        objects[1] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R >>";
        objects[2] = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
        objects[3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>";
        objects[5] = "<< /Type /StructTreeRoot /K 8 0 R >>";
        objects[6] = "<< /Type /StructElem /S /Document /P 5 0 R /K 9 0 R >>";
        objects[7] = "<< /Type /StructElem /S /P /P 6 0 R >>";
        objects[8] = "[10 0 R null 6 0 R 11 0 R" + (malformedLaterSibling ? " 14 0 R" : "") + "]";
        objects[9] = "[12 0 R null 7 0 R]";
        objects[10] = "null";
        objects[11] = "null";
        objects[12] = "null";
        if (malformedLaterSibling) objects[14] = "true";

        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (var number = 1; number < objects.Length; number++)
        {
            if (objects[number] is not { } body) continue;
            offsets[number] = text.Length;
            text.Append(number.ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(body).Append("\nendobj\n");
        }
        var start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append("\n0000000000 65535 f \n");
        for (var number = 1; number < offsets.Length; number++)
            text.Append(offsets[number] == 0 ? "0000000000 00000 f \n"
                : offsets[number].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
