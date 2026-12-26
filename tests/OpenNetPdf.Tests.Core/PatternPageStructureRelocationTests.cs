using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class PatternPageStructureRelocationTests
{
    [Fact]
    public void SaveRelocatesTaggedPageMcidsToGeneratedPatternFormAndRepeatsWithoutMutation()
    {
        using var builder = PdfDocumentBuilder.Create();
        var token = TestContext.Current.CancellationToken;
        var page = builder.AddPage(new(612, 792));
        var patternBuilder = builder.BeginTilingPattern(new() { Bounds = new(0, 0, 12, 12), XStep = 12, YStep = 12 }, token);
        patternBuilder.SetFillRgb(.1m, .35m, .8m, token);
        patternBuilder.MoveTo(0, 0, token); patternBuilder.LineTo(12, 12, token); patternBuilder.Stroke(token);
        var pattern = patternBuilder.Complete(token);
        page.SetFillPattern(pattern, cancellationToken: token);
        page.MoveTo(20, 20, token); page.LineTo(90, 90, token); page.Stroke(token);
        builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token);

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var first = builder.AddStructureElement(new("P"), root, token);
        var second = builder.AddStructureElement(new("P"), root, token);
        page.BeginStructure(first, token);
        page.MoveTo(30, 30, token); page.LineTo(110, 30, token); page.Stroke(token);
        page.EndStructure(token);
        page.BeginStructure(second, token);
        page.MoveTo(30, 50, token); page.LineTo(110, 50, token); page.Stroke(token);
        page.EndStructure(token);

        var authored = Relationships(builder.GetStructure(token)!);
        Assert.Equal(new[] { 0, 1 }, authored.Select(item => item.Mcid));
        Assert.Equal(2, authored.Select(item => item.Element).Distinct().Count());
        Assert.All(authored, item => { Assert.Equal(0, item.Page); Assert.Equal(PdfStructureStreamScope.Page, item.Scope); });
        using var firstOutput = new MemoryStream();
        using var secondOutput = new MemoryStream();
        builder.Save(firstOutput, cancellationToken: token);
        builder.Save(secondOutput, cancellationToken: token);
        Assert.Equal(authored, Relationships(builder.GetStructure(token)!));

        var firstReopened = ReopenedRelationships(firstOutput, token);
        var secondReopened = ReopenedRelationships(secondOutput, token);
        Assert.Equal(authored.Select(item => (item.Element, item.Mcid, item.Page, Scope: PdfStructureStreamScope.FormXObject)), firstReopened);
        Assert.Equal(firstReopened, secondReopened);
    }

    [Fact]
    public void LateFrameAndLatePatternRemainRefusedAfterPageStructureAuthoring()
    {
        var token = TestContext.Current.CancellationToken;
        using (var builder = PdfDocumentBuilder.Create())
        {
            var page = builder.AddPage(new(612, 792));
            _ = builder.BeginTilingPattern(new(), token).Complete(token);
            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var paragraph = builder.AddStructureElement(new("P"), root, token);
            page.BeginStructure(paragraph, token); page.MoveTo(1, 1, token); page.LineTo(2, 2, token);
            page.Stroke(token); page.EndStructure(token);
            var error = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token));
            Assert.Equal("PDF-055", error.FeatureId);
        }

        using (var builder = PdfDocumentBuilder.Create())
        {
            var page = builder.AddPage(new(612, 792));
            builder.ResizePage(0, new(620, 800), PdfPageResizeMode.ScaleContent, token);
            var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
            var paragraph = builder.AddStructureElement(new("P"), root, token);
            page.BeginStructure(paragraph, token); page.MoveTo(1, 1, token); page.LineTo(2, 2, token);
            page.Stroke(token); page.EndStructure(token);
            var error = Assert.Throws<PdfException>(() => builder.BeginTilingPattern(new(), token));
            Assert.Equal("PDF-055", error.FeatureId);
        }
    }

    private static (int Element, int Mcid, int Page, PdfStructureStreamScope Scope)[] ReopenedRelationships(MemoryStream output,
        CancellationToken token)
    {
        output.Position = 0;
        using var document = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Null(document.ValidateStructure(token).Issue);
        return Relationships(document.GetStructure(token)!);
    }

    private static (int Element, int Mcid, int Page, PdfStructureStreamScope Scope)[] Relationships(PdfStructure structure)
        => structure.RootElements.SelectMany(Marked).Select(item => (item.Element, item.Mcid, item.Page, item.Scope)).ToArray();

    private static IEnumerable<(int Element, int Mcid, int Page, PdfStructureStreamScope Scope)> Marked(PdfStructureElementInfo element)
    {
        foreach (var item in element.Children)
        {
            if (item is PdfStructureMarkedContentInfo marked) yield return (element.Index, marked.MarkedContentId, marked.PageIndex, marked.Scope);
            if (item is PdfStructureElementInfo child)
                foreach (var nested in Marked(child)) yield return nested;
        }
    }
}
