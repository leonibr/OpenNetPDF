using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetTextRemovalTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task RemovingCrossPageTextWidgetsRetiresEveryAppearanceAndObjectAssociation()
    {
        using var builder = CreateBuilder(out _);
        var before = builder.GetStructure(TestContext.Current.CancellationToken);
        AssertRelationships(before, expectWidgets: true);

        builder.SetForm(null, TestContext.Current.CancellationToken);

        Assert.Null(builder.GetForm(TestContext.Current.CancellationToken));
        AssertRelationships(builder.GetStructure(TestContext.Current.CancellationToken), expectWidgets: false);
        Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        Assert.Empty(builder.GetAnnotations(1, TestContext.Current.CancellationToken).Items);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            Assert.Null(reopened.GetForm(TestContext.Current.CancellationToken));
            AssertRelationships(reopened.GetStructure(TestContext.Current.CancellationToken), expectWidgets: false);
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        Assert.Null(await asyncReopened.GetFormAsync(TestContext.Current.CancellationToken));
        AssertRelationships(await asyncReopened.GetStructureAsync(TestContext.Current.CancellationToken),
            expectWidgets: false);
        Assert.Empty((await asyncReopened.ValidateStructureAsync(TestContext.Current.CancellationToken)).Issues);
    }

    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(0)]
    [InlineData(1)]
    public void IncompleteMultiWidgetAppearanceGroupRefusesFormRemovalAtomically(int appearanceAssociationCount)
    {
        using var builder = CreateBuilder(out _, appearanceAssociationCount);
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        var beforeBounds = WidgetBounds(builder);

        var error = Assert.Throws<PdfException>(() => builder.SetForm(null,
            TestContext.Current.CancellationToken));

        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-041", error.FeatureId);
        Assert.NotNull(builder.GetForm(TestContext.Current.CancellationToken));
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Equal(beforeBounds, WidgetBounds(builder));
        Assert.Equal(2, builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>().Count());
        Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void MixedMultiWidgetFormOwnersRefuseFormRemovalAtomically()
    {
        using var builder = CreateBuilder(out _, mixedOwners: true);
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

    private static PdfDocumentBuilder CreateBuilder(out PdfStructureElement form,
        int appearanceAssociationCount = 2, bool mixedOwners = false)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        using var fontStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontStream, new PdfFontOptions { LeaveOpen = true },
            TestContext.Current.CancellationToken);
        var style = new PdfFormTextStyle(font, 12);
        const string fieldName = "remove.multi-text";
        var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
        builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "Retire",
            Widgets = [new(0, new(40, 650, 260, 686)), new(1, new(40, 610, 260, 646))]
        }]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormTextUpdate(fieldName, "Retire")], appearance,
            TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(320, 650, 344, 674))
        { Name = "surviving-note", Contents = "This unrelated note stays" }, TestContext.Current.CancellationToken);

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        var secondForm = mixedOwners
            ? builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken)
            : form;
        var note = builder.AddStructureElement(new("Annot"), root, TestContext.Current.CancellationToken);
        var first = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());
        var second = Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken).Items
            .OfType<PdfWidgetAnnotationInfo>());
        var noteAnnotation = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items
            .OfType<PdfTextAnnotationInfo>());
        builder.AssociateStructureAnnotation(form, 0, first.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(secondForm, 1, second.Index, TestContext.Current.CancellationToken);
        if (appearanceAssociationCount > 0)
            builder.AssociateStructureWidgetNormalAppearance(form, 0, first.Index,
                TestContext.Current.CancellationToken);
        if (appearanceAssociationCount > 1)
            builder.AssociateStructureWidgetNormalAppearance(secondForm, 1, second.Index,
                TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(note, 0, noteAnnotation.Index, TestContext.Current.CancellationToken);
        return builder;
    }

    private static void AssertRelationships(PdfStructure? structure, bool expectWidgets)
    {
        var elements = Flatten(structure).ToArray();
        var form = Assert.Single(elements.Where(element => element.Role == "Form"));
        var note = Assert.Single(elements.Where(element => element.Role == "Annot"));
        Assert.Equal(expectWidgets ? 2 : 0,
            form.Children.OfType<PdfStructureObjectReferenceInfo>().Count());
        Assert.Equal(expectWidgets ? 2 : 0,
            form.Children.OfType<PdfStructureMarkedContentInfo>().Count(item =>
                item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal));
        Assert.Single(note.Children.OfType<PdfStructureObjectReferenceInfo>());
    }

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{marked.PageIndex}:{marked.AnnotationIndex}:{marked.StreamIndex}",
                _ => child.GetType().Name
            }))));

    private static (int Page, int Count, double Left, double Top)[] WidgetBounds(PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).Select(page => (Page: page,
            Items: builder.GetAnnotations(page, TestContext.Current.CancellationToken).Items
                .OfType<PdfWidgetAnnotationInfo>().ToArray()))
            .SelectMany(item => item.Items.Select(widget =>
                (item.Page, item.Items.Length, widget.Rectangle.Left, widget.Rectangle.Top))).ToArray();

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
