using System.Text;
using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetButtonTailReplacementTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TaggedButtonReplacementRetainsOldPrefixAndLeavesNewTailUntagged(bool radio)
    {
        using var builder = CreateBuilder(radio, out var form);
        AssertMappings(builder.GetStructure(TestContext.Current.CancellationToken), radio, replacement: false);

        builder.SetForm(new([Replacement(radio, widgetCount: 3)]), TestContext.Current.CancellationToken);
        var afterReplacement = FormRelationships(builder.GetStructure(TestContext.Current.CancellationToken));
        Assert.Equal(2, afterReplacement.Objects.Length);
        Assert.Empty(afterReplacement.Appearances);
        AssertRetainedPrefix(builder, afterReplacement.Objects);

        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        foreach (var (page, widget) in RetainedWidgets(builder))
            builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index,
                TestContext.Current.CancellationToken);
        AssertMappings(builder.GetStructure(TestContext.Current.CancellationToken), radio, replacement: true);
        AssertTailHasNoStructureAssociation(builder.GetStructure(TestContext.Current.CancellationToken), builder);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            var reopenedStructure = reopened.GetStructure(TestContext.Current.CancellationToken);
            AssertMappings(reopenedStructure, radio, replacement: true);
            Assert.Equal(3, reopened.GetForm(TestContext.Current.CancellationToken)!.Fields.Single().Widgets.Count);
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertMappings(await asyncReopened.GetStructureAsync(TestContext.Current.CancellationToken), radio,
            replacement: true);
        Assert.Equal(3, (await asyncReopened.GetFormAsync(TestContext.Current.CancellationToken))!
            .Fields.Single().Widgets.Count);
        Assert.Empty((await asyncReopened.ValidateStructureAsync(TestContext.Current.CancellationToken)).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void TailReplacementRefusesToDropOrMoveTheTaggedWidgetPrefix()
    {
        using var builder = CreateBuilder(radio: false, out _);
        AssertReplacementRefusesWithoutMutation(builder, Replacement(radio: false, widgetCount: 1));
        AssertReplacementRefusesWithoutMutation(builder, Replacement(radio: false, widgetCount: 2, swappedPages: true));
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, out PdfStructureElement form)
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
        foreach (int page in new[] { 0, 1 })
        {
            var widget = Assert.Single(builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>());
            builder.AssociateStructureAnnotation(form, page, widget.Index, TestContext.Current.CancellationToken);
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
            ? new PdfRadioFieldDefinition("tail.radio", [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 610, 80, 650)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("tail.checkbox", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 610, 80, 650)), "Enabled")]) { Value = "Off" };

    private static PdfFormFieldDefinition Replacement(bool radio, int widgetCount, bool swappedPages = false)
    {
        if (radio)
        {
            var widgets = new List<PdfFormButtonWidgetDefinition>
            {
                new(new(swappedPages ? 1 : 0, new(50, 640, 90, 680)), "Primary"),
                new(new(swappedPages ? 0 : 1, new(50, 600, 90, 640)), "Secondary")
            };
            if (widgetCount > 2)
                widgets.Add(new(new(0, new(250, 640, 290, 680)), "Tertiary"));
            return new PdfRadioFieldDefinition("tail.radio", widgets) { Value = "Off" };
        }
        var checkboxWidgets = new List<PdfFormButtonWidgetDefinition>
        {
            new(new(swappedPages ? 1 : 0, new(50, 640, 90, 680)), "Active"),
            new(new(swappedPages ? 0 : 1, new(50, 600, 90, 640)), "Active")
        };
        if (widgetCount > 2)
            checkboxWidgets.Add(new(new(0, new(250, 640, 290, 680)), "Active"));
        return new PdfCheckBoxFieldDefinition("tail.checkbox", checkboxWidgets) { Value = "Off" };
    }

    private static void AssertReplacementRefusesWithoutMutation(PdfDocumentBuilder builder,
        PdfFormFieldDefinition replacement)
    {
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        var bounds = WidgetBounds(builder);
        var error = Assert.Throws<PdfException>(() => builder.SetForm(new([replacement]),
            TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Equal(bounds, WidgetBounds(builder));
        Assert.Equal(2, builder.GetForm(TestContext.Current.CancellationToken)!.Fields.Single().Widgets.Count);
    }

    private static void AssertMappings(PdfStructure? structure, bool radio, bool replacement)
    {
        var relationships = FormRelationships(structure);
        Assert.Equal(2, relationships.Objects.Length);
        Assert.Equal(4, relationships.Appearances.Length);
        Assert.Equal(4, relationships.Appearances.Select(item => item.StreamIndex).Distinct().Count());
        var expected = radio
            ? replacement
                ? new[] { "0:0:Off", "0:0:Primary", "1:0:Off", "1:0:Secondary" }
                : new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" }
            : replacement
                ? new[] { "0:0:Off", "0:0:Active", "1:0:Off", "1:0:Active" }
                : new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" };
        Assert.Equal(expected, relationships.Appearances.Select(StateKey));
    }

    private static void AssertRetainedPrefix(PdfDocumentBuilder builder,
        PdfStructureObjectReferenceInfo[] references)
    {
        var mapped = references.Select(reference =>
        {
            var widget = builder.GetAnnotations(reference.PageIndex, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>().Single(item => item.Index == reference.AnnotationIndex);
            return (reference.PageIndex, widget.Rectangle.Left, widget.Rectangle.Top);
        }).OrderBy(item => item.PageIndex).ToArray();
        Assert.Equal(new[] { (0, 50d, 680d), (1, 50d, 640d) }, mapped);
    }

    private static IEnumerable<(int Page, PdfWidgetAnnotationInfo Widget)> RetainedWidgets(PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>().Where(widget => widget.Rectangle.Left == 50)
            .Select(widget => (page, widget))).OrderBy(item => item.page);

    private static void AssertTailHasNoStructureAssociation(PdfStructure? structure, PdfDocumentBuilder builder)
    {
        var tail = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().Where(widget => widget.Rectangle.Left == 250));
        var form = Flatten(structure).Single(element => element.Role == "Form");
        Assert.DoesNotContain(form.Children.OfType<PdfStructureObjectReferenceInfo>(),
            item => item.PageIndex == 0 && item.AnnotationIndex == tail.Index);
        Assert.DoesNotContain(form.Children.OfType<PdfStructureMarkedContentInfo>(),
            item => item.AnnotationIndex == tail.Index);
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

    private static (int Page, double Left, double Top)[] WidgetBounds(PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left, widget.Rectangle.Top)))
            .ToArray();

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{StateKey(marked)}:{marked.StreamIndex}",
                _ => child.GetType().Name
            }))));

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
