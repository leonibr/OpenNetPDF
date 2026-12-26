using System.Globalization;
using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureSemanticValidationTests
{
    [Fact]
    public void ReportsDocumentLanguageThenContentLanguageAndFigureAlternativeInPreorder()
    {
        var structure = ImportedStructure("", 8,
            "<< /Type /StructElem /S /Document /P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /Div /P 6 0 R /K 8 0 R >>",
            "<< /Type /StructElem /S /Figure /P 7 0 R /Lang ( \\t) /Alt (  ) /Pg 3 0 R /K 0 >>");
        var figureIndex = structure.RootElements.Single().Children.OfType<PdfStructureElementInfo>().Single()
            .Children.OfType<PdfStructureElementInfo>().Single().Index;

        var report = structure.ValidateSemantics(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, report.TotalIssueCount);
        Assert.False(report.IsTruncated);
        Assert.Collection(report.Issues,
            issue => Assert.Equal(("MissingDocumentLanguage", (int?)null), (issue.Code, issue.ElementIndex)),
            issue => Assert.Equal(("MissingContentLanguage", (int?)figureIndex), (issue.Code, issue.ElementIndex)),
            issue => Assert.Equal(("MissingAlternativeText", (int?)figureIndex), (issue.Code, issue.ElementIndex)));
    }

    [Fact]
    public void NonmissingAncestorLanguageSuppressesBlankOverridesForContent()
    {
        var structure = ImportedStructure("/Lang (en-GB)", 7,
            "<< /Type /StructElem /S /Document /P 5 0 R /Lang ( ) /K 7 0 R >>",
            "<< /Type /StructElem /S /Formula /P 6 0 R /Lang (\\t) /ActualText (+) /Pg 3 0 R /K 0 >>");

        var report = structure.ValidateSemantics(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(report.Issues);
        Assert.Equal(0, report.TotalIssueCount);
        Assert.False(report.IsTruncated);
    }

    [Fact]
    public void RequiresAlternativesOnFigureAndFormulaButDoesNotInferContentLanguageFromDescendants()
    {
        var structure = ImportedStructure("", 8,
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 9 0 R] >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /T (Title is not alternative text) /K 8 0 R >>",
            "<< /Type /StructElem /S /P /P 7 0 R /Alt (Descendant value does not satisfy Figure) /Pg 3 0 R /K 0 >>",
            "<< /Type /StructElem /S /Formula /P 6 0 R /ActualText (+) >>");
        var documentElement = structure.RootElements.Single();
        var figureElement = Assert.IsType<PdfStructureElementInfo>(documentElement.Children[0]);
        var paragraphElement = Assert.IsType<PdfStructureElementInfo>(figureElement.Children[0]);

        var report = structure.ValidateSemantics(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Collection(report.Issues,
            issue => Assert.Equal(("MissingDocumentLanguage", (int?)null), (issue.Code, issue.ElementIndex)),
            issue => Assert.Equal(("MissingAlternativeText", (int?)figureElement.Index), (issue.Code, issue.ElementIndex)),
            issue => Assert.Equal(("MissingContentLanguage", (int?)paragraphElement.Index), (issue.Code, issue.ElementIndex)));
    }

    [Fact]
    public void IssueCapPreservesTotalCountAndZeroCapRetainsNoIssues()
    {
        var structure = MissingLanguageFigure();

        var capped = structure.ValidateSemantics(new PdfStructureValidationOptions { MaxReportedIssues = 1 }, cancellationToken: TestContext.Current.CancellationToken);
        var countOnly = structure.ValidateSemantics(new PdfStructureValidationOptions { MaxReportedIssues = 0 }, cancellationToken: TestContext.Current.CancellationToken);
        var exactTraversal = structure.ValidateSemantics(new PdfStructureValidationOptions { MaxTraversalItems = 3, MaxDepth = 2 }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Single(capped.Issues);
        Assert.Equal(3, capped.TotalIssueCount);
        Assert.True(capped.IsTruncated);
        Assert.Empty(countOnly.Issues);
        Assert.Equal(3, countOnly.TotalIssueCount);
        Assert.True(countOnly.IsTruncated);
        Assert.Equal(3, exactTraversal.TotalIssueCount);
    }

    [Fact]
    public void EnforcesTraversalDepthWorkStorageAndOptionLimits()
    {
        var structure = MissingLanguageFigure();

        AssertLimit(structure, new() { MaxTraversalItems = 1 }, nameof(PdfStructureValidationOptions.MaxTraversalItems));
        AssertLimit(structure, new() { MaxDepth = 1 }, nameof(PdfStructureValidationOptions.MaxDepth));
        AssertLimit(structure, new() { MaxWorkUnits = 1 }, nameof(PdfStructureValidationOptions.MaxWorkUnits));
        AssertLimit(structure, new() { MaxAccountedStorageBytes = 1 }, nameof(PdfStructureValidationOptions.MaxAccountedStorageBytes));

        var error = Assert.Throws<ArgumentOutOfRangeException>(() => structure.ValidateSemantics(new() { MaxReportedIssues = -1 }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(nameof(PdfStructureValidationOptions.MaxReportedIssues), error.ParamName);
    }

    [Fact]
    public void CancellationCarriesCallerTokenAndSnapshotSurvivesBuilderDisposal()
    {
        var structure = MissingLanguageFigure();

        using var source = new CancellationTokenSource();
        source.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => structure.ValidateSemantics(cancellationToken: source.Token));

        Assert.Equal(source.Token, error.CancellationToken);
        Assert.Equal("MissingDocumentLanguage", structure.ValidateSemantics(cancellationToken: TestContext.Current.CancellationToken).Issues[0].Code);
    }

    private static PdfStructure MissingLanguageFigure()
    {
        return ImportedStructure("", 7,
            "<< /Type /StructElem /S /Document /P 5 0 R /K 7 0 R >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /K 0 >>");
    }

    private static PdfStructure ImportedStructure(string catalogMetadata, int contentOwner, params string[] elements)
    {
        // Import permits incomplete source metadata that new authoring deliberately rejects.
        const string content = "/Figure << /MCID 0 >> BDC 10 10 m 20 10 l S EMC\n";
        string[] objects = [
            $"<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R {catalogMetadata} >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R /StructParents 0 >>",
            $"<< /Length {content.Length} >>\nstream\n{content}endstream",
            "<< /Type /StructTreeRoot /K 6 0 R /ParentTree 10 0 R /ParentTreeNextKey 1 >>",
            .. elements,
            .. Enumerable.Repeat("null", 4 - elements.Length),
            $"<< /Nums [0 [{contentOwner} 0 R]] >>"
        ];
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = text.Length;
            text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[i]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append("\n0000000000 65535 f \n");
        foreach (int offset in offsets.Skip(1))
            text.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");

        using var bytes = new MemoryStream(Encoding.ASCII.GetBytes(text.ToString()));
        using var source = PdfDocument.Open(bytes);
        using var builder = PdfDocumentBuilder.Create();
        builder.ImportPages(source, [0], new PdfImportOptions { Structure = PdfStructureImportMode.RequireClosedComponents });
        return builder.GetStructure()!;
    }

    private static void AssertLimit(PdfStructure structure, PdfStructureValidationOptions options, string property)
    {
        var error = Assert.Throws<PdfException>(() => structure.ValidateSemantics(options));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("ValidateSemantics", error.Operation);
        Assert.Equal(property, error.LimitName);
        Assert.Null(error.SourceOffset);
    }
}
