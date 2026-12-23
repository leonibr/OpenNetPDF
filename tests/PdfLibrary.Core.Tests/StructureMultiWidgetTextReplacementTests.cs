using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetTextReplacementTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task ReplacingCrossPageTextWidgetsRemapsObjectReferencesAndRetiresOldAppearances()
    {
        using var builder = CreateBuilder(out var style, out var form);
        AssertRelationships(builder, expectAppearances: true);

        builder.SetForm(Replacement(style, mismatchPages: false), TestContext.Current.CancellationToken);

        Assert.NotNull(builder.GetForm(TestContext.Current.CancellationToken));
        AssertRelationships(builder, expectAppearances: false);
        Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());

        builder.FillForm([new PdfFormTextUpdate("replace.multi-text", "Replacement")],
            Appearance(style), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(Appearance(style), TestContext.Current.CancellationToken);
        AssociateCurrentAppearances(builder, form);
        AssertRelationships(builder, expectAppearances: true);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            AssertRelationships(reopened.GetStructure(TestContext.Current.CancellationToken),
                reopened.GetAnnotations(0, TestContext.Current.CancellationToken),
                reopened.GetAnnotations(1, TestContext.Current.CancellationToken), expectAppearances: true);
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertRelationships(await asyncReopened.GetStructureAsync(TestContext.Current.CancellationToken),
            await asyncReopened.GetAnnotationsAsync(0, TestContext.Current.CancellationToken),
            await asyncReopened.GetAnnotationsAsync(1, TestContext.Current.CancellationToken), expectAppearances: true);
        Assert.Empty((await asyncReopened.ValidateStructureAsync(TestContext.Current.CancellationToken)).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void IncompleteOldAppearanceGroupRefusesReplacementAtomically()
    {
        using var builder = CreateBuilder(out var style, out _, appearanceAssociationCount: 1);
        AssertReplacementRefusesWithoutMutation(builder, Replacement(style, mismatchPages: false));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void ChangedWidgetPageMappingRefusesReplacementAtomically()
    {
        using var builder = CreateBuilder(out var style, out _);
        AssertReplacementRefusesWithoutMutation(builder, Replacement(style, mismatchPages: true));
    }

    private static PdfDocumentBuilder CreateBuilder(out PdfFormTextStyle style, out PdfStructureElement form,
        int appearanceAssociationCount = 2)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        using var fontStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontStream, new PdfFontOptions { LeaveOpen = true },
            TestContext.Current.CancellationToken);
        style = new PdfFormTextStyle(font, 12);
        const string fieldName = "replace.multi-text";
        var appearance = Appearance(style);
        builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "Original",
            Widgets = [new(0, new(40, 650, 260, 686)), new(1, new(40, 610, 260, 646))]
        }]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormTextUpdate(fieldName, "Original")], appearance,
            TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);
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
            if (appearanceAssociationCount > page)
                builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index,
                    TestContext.Current.CancellationToken);
        }
        var noteAnnotation = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        builder.AssociateStructureAnnotation(note, 0, noteAnnotation.Index, TestContext.Current.CancellationToken);
        return builder;
    }

    private static PdfFormAppearanceOptions Appearance(PdfFormTextStyle style)
        => new() { Styles = [new("replace.multi-text") { TextStyle = style }] };

    private static PdfFormDefinition Replacement(PdfFormTextStyle style, bool mismatchPages)
        => new([new PdfTextFieldDefinition("replace.multi-text", style)
        {
            Value = "Replacement",
            Widgets = mismatchPages
                ? [new(0, new(42, 648, 262, 684)), new(0, new(42, 608, 262, 644))]
                : [new(0, new(42, 648, 262, 684)), new(1, new(42, 608, 262, 644))]
        }]);

    private static void AssociateCurrentAppearances(PdfDocumentBuilder builder, PdfStructureElement form)
    {
        for (int page = 0; page < 2; page++)
        {
            var widget = Assert.Single(builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>());
            builder.AssociateStructureWidgetNormalAppearance(form, page, widget.Index,
                TestContext.Current.CancellationToken);
        }
    }

    private static void AssertRelationships(PdfDocumentBuilder builder, bool expectAppearances)
        => AssertRelationships(builder.GetStructure(TestContext.Current.CancellationToken),
            builder.GetAnnotations(0, TestContext.Current.CancellationToken),
            builder.GetAnnotations(1, TestContext.Current.CancellationToken), expectAppearances);

    private static void AssertRelationships(PdfStructure? structure,
        PdfPageAnnotations pageZero, PdfPageAnnotations pageOne, bool expectAppearances)
    {
        var elements = Flatten(structure).ToArray();
        var form = Assert.Single(elements.Where(element => element.Role == "Form"));
        var note = Assert.Single(elements.Where(element => element.Role == "Annot"));
        var widgets = new[] { (Page: 0, Widget: Assert.Single(pageZero.Items.OfType<PdfWidgetAnnotationInfo>())),
            (Page: 1, Widget: Assert.Single(pageOne.Items.OfType<PdfWidgetAnnotationInfo>())) };
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        Assert.Equal(2, objects.Length);
        Assert.All(widgets, item => Assert.Equal(1, objects.Count(reference =>
            reference.PageIndex == item.Page && reference.AnnotationIndex == item.Widget.Index)));
        Assert.Equal(expectAppearances ? 2 : 0, appearances.Length);
        if (expectAppearances)
        {
            Assert.All(widgets, item => Assert.Equal(1, appearances.Count(appearance =>
                appearance.PageIndex == item.Page && appearance.AnnotationIndex == item.Widget.Index
                && appearance.AppearanceStateName is null)));
            Assert.Equal(2, appearances.Select(item => item.StreamIndex).Distinct().Count());
        }
        Assert.Single(note.Children.OfType<PdfStructureObjectReferenceInfo>());
        Assert.Single(pageZero.Items.OfType<PdfTextAnnotationInfo>());
        Assert.Empty(pageOne.Items.OfType<PdfTextAnnotationInfo>());
    }

    private static void AssertReplacementRefusesWithoutMutation(PdfDocumentBuilder builder,
        PdfFormDefinition replacement)
    {
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        var beforeBounds = WidgetBounds(builder);

        var error = Assert.Throws<PdfException>(() => builder.SetForm(replacement,
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.NotNull(builder.GetForm(TestContext.Current.CancellationToken));
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Equal(beforeBounds, WidgetBounds(builder));
    }

    private static (int Page, double Left, double Top)[] WidgetBounds(PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().Select(widget => (page, widget.Rectangle.Left, widget.Rectangle.Top)))
            .ToArray();

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{marked.PageIndex}:{marked.AnnotationIndex}:{marked.StreamIndex}",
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
