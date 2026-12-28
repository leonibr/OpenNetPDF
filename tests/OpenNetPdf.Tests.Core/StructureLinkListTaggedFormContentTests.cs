using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureLinkListTaggedFormContentTests
{
    [Fact]
    public void SetPageLinksPreservesTaggedFormMcrAndRetainedLinkRelationships()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new(612, 792));
        var token = TestContext.Current.CancellationToken;
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, token);
        var paragraph = builder.AddStructureElement(new("P"), root, token);
        var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 80, 50) }, token);
        recording.BeginStructure(paragraph, 0, token);
        recording.MoveTo(0, 0, token); recording.LineTo(80, 0, token); recording.Stroke(token);
        recording.EndStructure(token);
        var form = recording.Complete(token);
        page.DrawTransparencyGroup(form, 1, 0, 0, 1, 20, 300, token);

        var first = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new PdfLinkAnnotation(
            new(60, 540, 360, 590), new PdfUriTarget("https://example.org/first"), "First Link")), token);
        var second = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(new PdfLinkAnnotation(
            new(60, 470, 360, 520), new PdfUriTarget("https://example.org/second"), "Second Link")), token);
        var firstElement = builder.AddStructureElement(new("Link"), root, token);
        var secondElement = builder.AddStructureElement(new("Link"), root, token);
        builder.AssociateStructureAnnotation(firstElement, 0, first, token);
        builder.AssociateStructureLinkNormalAppearance(firstElement, 0, first, token);
        builder.AssociateStructureAnnotation(secondElement, 0, second, token);
        builder.AssociateStructureLinkNormalAppearance(secondElement, 0, second, token);

        builder.SetPageLinks(0,
        [
            new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/replaced-first"), "First replacement"),
            new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/replaced-second"), "Second replacement"),
            new PdfLinkAnnotation(new(380, 540, 560, 590), new PdfUriTarget("https://example.org/added"), "Unassociated trailing Link")
        ], token);
        AssertRelationshipProfile(builder.GetStructure(token));

        builder.SetPageLinks(0,
        [
            new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/shrunk-first"), "First retained"),
            new PdfLinkAnnotation(new(60, 470, 360, 520), new PdfUriTarget("https://example.org/shrunk-second"), "Second retained")
        ], token);
        var beforeRefusal = AssertRelationshipProfile(builder.GetStructure(token));
        var error = Assert.Throws<PdfException>(() => builder.SetPageLinks(0,
            [new PdfLinkAnnotation(new(60, 540, 360, 590), new PdfUriTarget("https://example.org/held"), "Would drop a tagged Link")], token));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-043", error.FeatureId);
        Assert.Equal(beforeRefusal, AssertRelationshipProfile(builder.GetStructure(token)));

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: token);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, token);
        Assert.Equal(beforeRefusal, AssertRelationshipProfile(reopened.GetStructure(token)));
    }

    private static (int FormMcrs, int AppearanceMcrs, int LinkObjects) AssertRelationshipProfile(PdfStructure? structure)
    {
        Assert.NotNull(structure);
        var marked = structure.RootElements.SelectMany(Marked).ToArray();
        var objects = structure.RootElements.SelectMany(Items).OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var form = marked.Count(item => item.Scope == PdfStructureStreamScope.FormXObject);
        var appearances = marked.Count(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance);
        var links = objects.Count(item => item.Kind == PdfStructureObjectKind.Annotation);
        Assert.Equal(1, form);
        Assert.Equal(2, appearances);
        Assert.Equal(2, links);
        return (form, appearances, links);
    }

    private static IEnumerable<PdfStructureMarkedContentInfo> Marked(PdfStructureElementInfo element)
    {
        foreach (var item in element.Children)
        {
            if (item is PdfStructureMarkedContentInfo marked) yield return marked;
            if (item is PdfStructureElementInfo child)
                foreach (var nested in Marked(child)) yield return nested;
        }
    }

    private static IEnumerable<PdfStructureItem> Items(PdfStructureElementInfo element)
    {
        foreach (var item in element.Children)
        {
            yield return item;
            if (item is PdfStructureElementInfo child)
                foreach (var nested in Items(child)) yield return nested;
        }
    }
}
