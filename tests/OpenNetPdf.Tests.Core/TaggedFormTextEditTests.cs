using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TaggedFormTextEditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleInvokedTaggedFormTextCanBeReplacedOrRemoved(bool remove)
    {
        using var builder = CopiedTaggedFormBuilder(repeated: false);
        string[] before = Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!);
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "Inside Form");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Changed", TestContext.Current.CancellationToken);

        Assert.Equal(before, Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!));
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var structure = reopened.GetStructure(TestContext.Current.CancellationToken)!;
        Assert.Equal(before, Relationships(structure));
        Assert.Contains("P:0:0:FormXObject", before);
        Assert.Equal(0, reopened.ValidateStructure(TestContext.Current.CancellationToken).TotalIssueCount);
        string extracted = reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text;
        Assert.Contains(remove ? "" : "Changed", extracted, StringComparison.Ordinal);
        if (remove) Assert.DoesNotContain("Inside Form", extracted, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Inside Figure", "Changed Figure", false)]
    [InlineData("Inside Figure", null, true)]
    [InlineData("Inside Formula", "Changed Formula", false)]
    [InlineData("Inside Formula", null, true)]
    public void MultipleMcrTaggedFormTextEditPreservesEveryRelationship(string selectedText, string? replacement, bool remove)
    {
        using var builder = CopiedMultipleMcrTaggedFormBuilder();
        string[] before = Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!);
        Assert.Contains("Figure:0:0:FormXObject", before);
        Assert.Contains("Formula:0:1:FormXObject", before);
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == selectedText);

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, replacement!, TestContext.Current.CancellationToken);

        Assert.Equal(before, Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!));
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(before, Relationships(reopened.GetStructure(TestContext.Current.CancellationToken)!));
        Assert.Equal(0, reopened.ValidateStructure(TestContext.Current.CancellationToken).TotalIssueCount);
        string extracted = reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text;
        string unselectedText = selectedText == "Inside Figure" ? "Inside Formula" : "Inside Figure";
        Assert.Contains(unselectedText, extracted, StringComparison.Ordinal);
        if (remove) Assert.DoesNotContain(selectedText, extracted, StringComparison.Ordinal);
        else
        {
            Assert.DoesNotContain(selectedText, extracted, StringComparison.Ordinal);
            Assert.Contains(replacement!, extracted, StringComparison.Ordinal);
        }
    }

    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedTaggedFormTextCanBeReplacedOrRemovedThroughAnUntaggedAncestor(bool remove)
    {
        using var builder = CopiedNestedTaggedFormBuilder();
        string[] before = Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!);
        Assert.Contains("P:0:0:FormXObject", before);
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "Inside Form");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Nested changed", TestContext.Current.CancellationToken);

        Assert.Equal(before, Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!));
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        var structure = reopened.GetStructure(TestContext.Current.CancellationToken)!;
        Assert.Equal(before, Relationships(structure));
        Assert.Equal(0, reopened.ValidateStructure(TestContext.Current.CancellationToken).TotalIssueCount);
        string extracted = reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text;
        if (remove) Assert.DoesNotContain("Inside Form", extracted, StringComparison.Ordinal);
        else
        {
            Assert.DoesNotContain("Inside Form", extracted, StringComparison.Ordinal);
            Assert.Contains("Nested changed", extracted, StringComparison.Ordinal);
        }
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void NestedTaggedFormEditRefusesAFormAncestorWithItsOwnStructureDomain()
    {
        using var builder = CopiedTaggedAncestorFormBuilder();
        string[] before = Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!);
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "Inside Form");

        var error = Assert.Throws<PdfException>(() => builder.ReplaceText(selection, "Changed",
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
        Assert.Equal("ReplaceText", error.Operation);
        Assert.Equal(before, Relationships(builder.GetStructure(TestContext.Current.CancellationToken)!));
        Assert.Contains(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements,
            element => element.Kind == PdfContentElementKind.Text && element.Text == "Inside Form");
    }

    [Fact]
    public void RepeatedTaggedFormInvocationIsExplicitlyRefusedDuringSourceAdmission()
    {
        using var bytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66", "tagged-form-repeated.pdf"));
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(bytes,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
        Assert.Equal("Open", error.Operation);
    }

    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData("duplicate-mcr")]
    [InlineData("ambiguous-mcr")]
    public void DuplicateOrAmbiguousFormMcrAssociationIsRefused(string fixture)
    {
        var error = Assert.IsType<PdfException>(Record.Exception(() =>
        {
            using var bytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66", $"tagged-form-{fixture}.pdf"));
            using var source = PdfDocument.Open(bytes, new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
            using var builder = PdfDocumentBuilder.Create();
            builder.ImportPages(source, [0], new PdfImportOptions
            {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, TestContext.Current.CancellationToken);
            var selection = builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements
                .Single(element => element.Kind == PdfContentElementKind.Text && element.Text == "Inside Figure");
            builder.ReplaceText(selection, "Changed", TestContext.Current.CancellationToken);
        }));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
    }

    private static PdfDocumentBuilder CopiedTaggedFormBuilder(bool repeated)
    {
        using var bytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66",
            $"tagged-form-{(repeated ? "repeated" : "ordinary")}.pdf"));
        using var source = PdfDocument.Open(bytes, new PdfOpenOptions { LeaveOpen = true });
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions
            {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, TestContext.Current.CancellationToken);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static PdfDocumentBuilder CopiedMultipleMcrTaggedFormBuilder()
    {
        using var bytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66", "tagged-form-multiple-mcr.pdf"));
        using var source = PdfDocument.Open(bytes, new PdfOpenOptions { LeaveOpen = true });
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions
            {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, TestContext.Current.CancellationToken);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static PdfDocumentBuilder CopiedNestedTaggedFormBuilder()
        => CopyFixture("tagged-form-nested.pdf");

    private static PdfDocumentBuilder CopiedTaggedAncestorFormBuilder()
        => CopyFixture("tagged-form-nested-tagged-parent.pdf");

    private static PdfDocumentBuilder CopyFixture(string name)
    {
        using var bytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I66", name));
        using var source = PdfDocument.Open(bytes, new PdfOpenOptions { LeaveOpen = true });
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions
            {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, TestContext.Current.CancellationToken);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static string[] Relationships(PdfStructure structure)
        => structure.RootElements.SelectMany(root => new[] { root }.Concat(root.Children.OfType<PdfStructureElementInfo>()))
            .SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Select(marked => $"{element.Role}:{marked.PageIndex}:{marked.MarkedContentId}:{marked.Scope}"))
            .ToArray();
}
