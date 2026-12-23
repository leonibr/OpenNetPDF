using System.Text;
using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetButtonRemovalTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RemovingCrossPageButtonWidgetsRetiresEveryStateAndObjectAssociation(bool radio)
    {
        using var builder = CreateBuilder(radio, out _);
        AssertRelationships(builder.GetStructure(TestContext.Current.CancellationToken),
            builder.GetAnnotations(0, TestContext.Current.CancellationToken),
            builder.GetAnnotations(1, TestContext.Current.CancellationToken), objects: 2, appearances: 4);
        var expectedMappings = radio
            ? new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" }
            : new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" };
        var mappings = AppearanceMappings(builder.GetStructure(TestContext.Current.CancellationToken));
        Assert.Equal(expectedMappings, mappings.Select(StateKey));
        Assert.Equal(4, mappings.Select(item => item.StreamIndex).Distinct().Count());

        builder.SetForm(null, TestContext.Current.CancellationToken);

        Assert.Null(builder.GetForm(TestContext.Current.CancellationToken));
        AssertRelationships(builder.GetStructure(TestContext.Current.CancellationToken),
            builder.GetAnnotations(0, TestContext.Current.CancellationToken),
            builder.GetAnnotations(1, TestContext.Current.CancellationToken), objects: 0, appearances: 0);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            Assert.Null(reopened.GetForm(TestContext.Current.CancellationToken));
            AssertRelationships(reopened.GetStructure(TestContext.Current.CancellationToken),
                reopened.GetAnnotations(0, TestContext.Current.CancellationToken),
                reopened.GetAnnotations(1, TestContext.Current.CancellationToken), objects: 0, appearances: 0);
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        Assert.Null(await asyncReopened.GetFormAsync(TestContext.Current.CancellationToken));
        AssertRelationships(await asyncReopened.GetStructureAsync(TestContext.Current.CancellationToken),
            await asyncReopened.GetAnnotationsAsync(0, TestContext.Current.CancellationToken),
            await asyncReopened.GetAnnotationsAsync(1, TestContext.Current.CancellationToken), objects: 0, appearances: 0);
        Assert.Empty((await asyncReopened.ValidateStructureAsync(TestContext.Current.CancellationToken)).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void IncompleteMultiWidgetButtonStateGroupRefusesRemovalAtomically()
    {
        using var builder = CreateBuilder(radio: false, out _, appearanceWidgetCount: 1);
        AssertRemovalRefusesWithoutMutation(builder);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void MultiWidgetButtonObjectReferencesWithMixedOwnersRefuseRemovalAtomically()
    {
        using var builder = CreateBuilder(radio: false, out _, appearanceWidgetCount: 0, mixedOwners: true);
        AssertRemovalRefusesWithoutMutation(builder);
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, out PdfStructureElement form,
        int appearanceWidgetCount = 2, bool mixedOwners = false)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        PdfFormFieldDefinition field = radio
            ? new PdfRadioFieldDefinition("remove.radio", [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 650, 80, 690)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition("remove.checkbox", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 650, 80, 690)), "Enabled")]) { Value = "Off" };
        builder.SetForm(new([field]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
        { Name = "surviving-note", Contents = "This unrelated note stays" }, TestContext.Current.CancellationToken);

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        var secondForm = mixedOwners
            ? builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken)
            : form;
        var note = builder.AddStructureElement(new("Annot"), root, TestContext.Current.CancellationToken);
        var widgets = Enumerable.Range(0, 2).Select(page =>
            Assert.Single(builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>())).ToArray();
        for (int page = 0; page < widgets.Length; page++)
            builder.AssociateStructureAnnotation(page == 0 ? form : secondForm, page, widgets[page].Index,
                TestContext.Current.CancellationToken);
        if (!mixedOwners)
            for (int page = 0; page < appearanceWidgetCount; page++)
                builder.AssociateStructureWidgetNormalAppearance(form, page, widgets[page].Index,
                    TestContext.Current.CancellationToken);
        var annotation = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        builder.AssociateStructureAnnotation(note, 0, annotation.Index, TestContext.Current.CancellationToken);
        return builder;
    }

    private static void AssertRelationships(PdfStructure? structure, PdfPageAnnotations pageZero,
        PdfPageAnnotations pageOne, int objects, int appearances)
    {
        var elements = Flatten(structure).ToArray();
        var form = Assert.Single(elements.Where(element => element.Role == "Form"));
        var note = Assert.Single(elements.Where(element => element.Role == "Annot"));
        Assert.Equal(objects, form.Children.OfType<PdfStructureObjectReferenceInfo>().Count());
        Assert.Equal(appearances, form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Count(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal));
        Assert.Single(note.Children.OfType<PdfStructureObjectReferenceInfo>());
        Assert.Single(pageZero.Items.OfType<PdfTextAnnotationInfo>());
        Assert.Empty(pageOne.Items.OfType<PdfTextAnnotationInfo>());
    }

    private static PdfStructureMarkedContentInfo[] AppearanceMappings(PdfStructure? structure)
        => Flatten(structure).SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>())
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();

    private static string StateKey(PdfStructureMarkedContentInfo item)
        => $"{item.PageIndex}:{item.AnnotationIndex}:{Encoding.ASCII.GetString(item.AppearanceStateName!.ToArray())}";

    private static void AssertRemovalRefusesWithoutMutation(PdfDocumentBuilder builder)
    {
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        var beforeBounds = WidgetBounds(builder);
        var error = Assert.Throws<PdfException>(() => builder.SetForm(null,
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
