using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureMultiWidgetButtonScaleTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ScaleContentPreservesCrossPageButtonStateRelationships(bool radio)
    {
        using var builder = CreateBuilder(radio, appearanceWidgetCount: 2, out _);
        var structure = builder.GetStructure(TestContext.Current.CancellationToken);
        string before = StructureKey(structure);
        AssertMappings(structure, radio, oldStates: true);
        var originalBounds = WidgetRectangles(builder);

        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);
        var afterFirstPage = WidgetRectangles(builder);
        Assert.Equal(Scaled(originalBounds[0]), afterFirstPage[0]);
        Assert.Equal(originalBounds[1], afterFirstPage[1]);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));

        builder.ResizePage(1, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);
        var afterBothPages = WidgetRectangles(builder);
        Assert.Equal(Scaled(originalBounds[0]), afterBothPages[0]);
        Assert.Equal(Scaled(originalBounds[1]), afterBothPages[1]);
        AssertMappings(builder.GetStructure(TestContext.Current.CancellationToken), radio, oldStates: true);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            var reopenedStructure = reopened.GetStructure(TestContext.Current.CancellationToken);
            AssertMappings(reopenedStructure, radio, oldStates: true);
            Assert.Equal(before, StructureKey(reopenedStructure));
            Assert.Equal(afterBothPages, DocumentWidgetRectangles(reopened));
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        var asyncStructure = await asyncReopened.GetStructureAsync(TestContext.Current.CancellationToken);
        AssertMappings(asyncStructure, radio, oldStates: true);
        Assert.Equal(before, StructureKey(asyncStructure));
        Assert.Equal(afterBothPages, await DocumentWidgetRectanglesAsync(asyncReopened));
        Assert.Empty((await asyncReopened.ValidateStructureAsync(TestContext.Current.CancellationToken)).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void IncompleteMultiWidgetButtonAppearanceGroupRefusesScalingAtomically()
    {
        using var builder = CreateBuilder(radio: false, appearanceWidgetCount: 1, out _);
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        var bounds = WidgetRectangles(builder);
        var error = Assert.Throws<PdfException>(() => builder.ResizePage(0, new(306, 396),
            PdfPageResizeMode.ScaleContent, TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Equal(bounds, WidgetRectangles(builder));
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, int appearanceWidgetCount,
        out PdfStructureElement form)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        builder.SetForm(new([Original(radio)]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
        { Name = "surviving-note", Contents = "This unrelated note stays" }, TestContext.Current.CancellationToken);

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        var note = builder.AddStructureElement(new("Annot"), root, TestContext.Current.CancellationToken);
        for (int page = 0; page < 2; page++)
        {
            var widget = Assert.Single(builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>());
            builder.AssociateStructureAnnotation(form, page, widget.Index, TestContext.Current.CancellationToken);
            if (page < appearanceWidgetCount)
                builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index,
                    TestContext.Current.CancellationToken);
        }
        var annotation = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        builder.AssociateStructureAnnotation(note, 0, annotation.Index, TestContext.Current.CancellationToken);
        return builder;
    }

    private static PdfFormFieldDefinition Original(bool radio)
        => radio
            ? new PdfRadioFieldDefinition("scale.radio", [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 610, 80, 650)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("scale.checkbox", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 610, 80, 650)), "Enabled")]) { Value = "Off" };

    private static void AssertMappings(PdfStructure? structure, bool radio, bool oldStates)
    {
        var relationships = FormRelationships(structure);
        Assert.Equal(2, relationships.Objects.Length);
        Assert.All(relationships.Objects, item => Assert.Equal(PdfStructureObjectKind.Annotation, item.Kind));
        Assert.Equal(new[] { 0, 1 }, relationships.Objects.Select(item => item.PageIndex).Order());
        Assert.Equal(4, relationships.Appearances.Length);
        Assert.Equal(4, relationships.Appearances.Select(item => item.StreamIndex).Distinct().Count());
        var expected = radio
            ? oldStates
                ? new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" }
                : new[] { "0:0:Off", "0:0:Primary", "1:0:Off", "1:0:Secondary" }
            : oldStates
                ? new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" }
                : new[] { "0:0:Off", "0:0:Active", "1:0:Off", "1:0:Active" };
        Assert.Equal(expected, relationships.Appearances.Select(StateKey));
    }

    private static (PdfStructureObjectReferenceInfo[] Objects, PdfStructureMarkedContentInfo[] Appearances)
        FormRelationships(PdfStructure? structure)
    {
        var form = Flatten(structure).Single(element => element.Role == "Form");
        return (form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray(),
            form.Children.OfType<PdfStructureMarkedContentInfo>()
                .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                    && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray());
    }

    private static string StateKey(PdfStructureMarkedContentInfo item)
        => $"{item.PageIndex}:{item.AnnotationIndex}:{Encoding.ASCII.GetString(item.AppearanceStateName!.ToArray())}";

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{StateKey(marked)}:{marked.StreamIndex}",
                _ => child.GetType().Name
            }))));

    private static (int Page, double Left, double Bottom, double Right, double Top)[] WidgetRectangles(
        PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget =>
                (page, widget.Rectangle.Left, widget.Rectangle.Bottom, widget.Rectangle.Right, widget.Rectangle.Top)))
            .ToArray();

    private static (int Page, double Left, double Bottom, double Right, double Top)[] DocumentWidgetRectangles(
        PdfDocument document)
        => Enumerable.Range(0, document.PageCount).SelectMany(page => document.GetAnnotations(page,
            TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>().Select(widget =>
            (page, widget.Rectangle.Left, widget.Rectangle.Bottom, widget.Rectangle.Right, widget.Rectangle.Top)))
            .ToArray();

    private static async Task<(int Page, double Left, double Bottom, double Right, double Top)[]> DocumentWidgetRectanglesAsync(
        PdfDocument document)
    {
        var result = new List<(int Page, double Left, double Bottom, double Right, double Top)>();
        for (int page = 0; page < document.PageCount; page++)
        {
            var annotations = await document.GetAnnotationsAsync(page, TestContext.Current.CancellationToken);
            result.AddRange(annotations.Items.OfType<PdfWidgetAnnotationInfo>().Select(widget =>
                (page, widget.Rectangle.Left, widget.Rectangle.Bottom, widget.Rectangle.Right, widget.Rectangle.Top)));
        }
        return result.ToArray();
    }

    private static (int Page, double Left, double Bottom, double Right, double Top) Scaled(
        (int Page, double Left, double Bottom, double Right, double Top) rectangle)
        => (rectangle.Page, rectangle.Left * 0.5, rectangle.Bottom * 0.5,
            rectangle.Right * 0.5, rectangle.Top * 0.5);

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructure? structure)
    {
        if (structure is null) yield break;
        foreach (var root in structure.RootElements)
            foreach (var element in Flatten(root)) yield return element;
    }

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructureElementInfo element)
    {
        yield return element;
        foreach (var child in element.Children.OfType<PdfStructureElementInfo>())
            foreach (var descendant in Flatten(child)) yield return descendant;
    }
}
