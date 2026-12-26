using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TaggedPageTextEditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnassociatedTextCanBeReplacedOrRemovedWithoutChangingStructure(bool remove)
    {
        using var builder = TaggedPageBuilder();
        var before = builder.GetStructure(TestContext.Current.CancellationToken)!;
        var page = builder.GetPageContent(0, TestContext.Current.CancellationToken);
        var selection = Assert.Single(page.Elements, element => element.Kind == PdfContentElementKind.Text
            && element.Text == "Loose");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Free", TestContext.Current.CancellationToken);

        var after = builder.GetStructure(TestContext.Current.CancellationToken)!;
        Assert.Equal(StructureRelationships(before), StructureRelationships(after));
        Assert.Contains(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements,
            element => element.Kind == PdfContentElementKind.Text && element.Text == "Tagged");

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(StructureRelationships(before), StructureRelationships(reopened.GetStructure(TestContext.Current.CancellationToken)!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingleMcidTextCanBeReplacedOrRemovedWithoutChangingItsOwner(bool remove)
    {
        using var builder = TaggedPageBuilder();
        var before = builder.GetStructure(TestContext.Current.CancellationToken)!;
        var page = builder.GetPageContent(0, TestContext.Current.CancellationToken);
        var selection = Assert.Single(page.Elements, element => element.Kind == PdfContentElementKind.Text
            && element.Text == "Tagged");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Changed", TestContext.Current.CancellationToken);

        Assert.Equal(StructureRelationships(before), StructureRelationships(builder.GetStructure(TestContext.Current.CancellationToken)!));
        Assert.Contains(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements,
            element => element.Kind == PdfContentElementKind.Text && element.Text == "Loose");
        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(StructureRelationships(before), StructureRelationships(reopened.GetStructure(TestContext.Current.CancellationToken)!));
        Assert.Contains(remove ? "Loose" : "Changed",
            reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TextInsideActualTextScopeRemainsRefused()
    {
        using var builder = TaggedPageBuilder(actualText: true);
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "A");

        var error = Assert.Throws<PdfException>(() => builder.ReplaceText(selection, "B",
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
        Assert.Equal("ReplaceText", error.Operation);
    }

    [Fact]
    public void NestedTextOnStructurePageRemainsRefused()
    {
        using var builder = TaggedPageWithNestedText();
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "Nested");

        var error = Assert.Throws<PdfException>(() => builder.ReplaceText(selection, "Changed",
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-055", error.FeatureId);
        Assert.Equal("ReplaceText", error.Operation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopiedUnassociatedRootTextRewritePreservesTaggedRelationships(bool remove)
    {
        using var builder = CopiedTaggedPageBuilder();
        var before = builder.GetStructure(TestContext.Current.CancellationToken)!;
        var page = builder.GetPageContent(0, TestContext.Current.CancellationToken);
        var selection = Assert.Single(page.Elements, element => element.Kind == PdfContentElementKind.Text
            && element.Text == "Loose");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Free", TestContext.Current.CancellationToken);

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(StructureRelationships(before), StructureRelationships(reopened.GetStructure(TestContext.Current.CancellationToken)!));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CopiedSingleMcidTextRewritePreservesTaggedRelationships(bool remove)
    {
        using var builder = CopiedTaggedPageBuilder();
        var before = builder.GetStructure(TestContext.Current.CancellationToken)!;
        var selection = Assert.Single(builder.GetPageContent(0, TestContext.Current.CancellationToken).Elements, element => element.Kind == PdfContentElementKind.Text && element.Text == "Tagged");

        if (remove) builder.RemoveText(selection, TestContext.Current.CancellationToken);
        else builder.ReplaceText(selection, "Changed", TestContext.Current.CancellationToken);

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(StructureRelationships(before), StructureRelationships(reopened.GetStructure(TestContext.Current.CancellationToken)!));
        var text = reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text;
        Assert.Contains(remove ? "Loose" : "Changed", text, StringComparison.Ordinal);
    }

    private static PdfDocumentBuilder TaggedPageBuilder(bool nested = false, bool actualText = false)
    {
        var builder = PdfDocumentBuilder.Create();
        try
        {
            using var fontSource = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
            var font = builder.EmbedTrueTypeFont(fontSource, cancellationToken: TestContext.Current.CancellationToken);
            var page = builder.AddPage(new(300, 200));
            var document = builder.AddStructureElement(new("Document") { Language = "en-GB" });
            var paragraph = builder.AddStructureElement(new("P"), document);
            page.BeginStructure(paragraph, TestContext.Current.CancellationToken);
            page.DrawText(font, "Tagged", 10, 160, 12, TestContext.Current.CancellationToken);
            if (actualText)
            {
                using var shaped = builder.ShapeParagraph("Actual", [new PdfParagraphFontSpan
                    { Utf16Start = 0, Utf16Length = 6, Font = font, Profile = PdfParagraphTextProfile.Latin }],
                    new PdfParagraphShapingOptions { MaxFontSpans = 2, MaxLines = 2, MaxRuns = 4,
                        MaxFontTrials = 8, MaxOutputGlyphs = 32, MaxWork = 10000000, MaxAccountedStorageBytes = 16777216,
                        Deadline = TimeSpan.FromSeconds(5) }, TestContext.Current.CancellationToken);
                page.DrawShapedParagraph(shaped, 10, 130, 12, 24, TestContext.Current.CancellationToken);
            }
            page.EndStructure(TestContext.Current.CancellationToken);
            page.DrawText(font, "Loose", 10, 130, 12, TestContext.Current.CancellationToken);
            if (nested)
            {
                var group = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 40) }, TestContext.Current.CancellationToken);
                group.DrawText(font, "Nested", 5, 20, 12, TestContext.Current.CancellationToken);
                var completed = group.Complete(TestContext.Current.CancellationToken);
                page.DrawTransparencyGroup(completed, 1, 0, 0, 1, 10, 80, TestContext.Current.CancellationToken);
            }
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static PdfDocumentBuilder TaggedPageWithNestedText()
        => TaggedPageBuilder(nested: true);

    private static PdfDocumentBuilder CopiedTaggedPageBuilder()
    {
        using var sourceBuilder = TaggedPageBuilder();
        using var sourceBytes = new MemoryStream();
        sourceBuilder.Save(sourceBytes, cancellationToken: TestContext.Current.CancellationToken);
        sourceBytes.Position = 0;
        using var source = PdfDocument.Open(sourceBytes, new PdfOpenOptions { LeaveOpen = true });
        var builder = PdfDocumentBuilder.Create();
        try
        {
            builder.ImportPages(source, [0], new PdfImportOptions {
                Structure = PdfStructureImportMode.RequireClosedComponents,
                MaxPagesPerImport = 1
            }, TestContext.Current.CancellationToken);
            return builder;
        }
        catch { builder.Dispose(); throw; }
    }

    private static string[] StructureRelationships(PdfStructure structure)
        => structure.RootElements.SelectMany(root => new[] { root }.Concat(root.Children.OfType<PdfStructureElementInfo>()))
            .SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>()
                .Select(marked => $"{element.Role}:{marked.PageIndex}:{marked.MarkedContentId}:{marked.Scope}"))
            .ToArray();
}
