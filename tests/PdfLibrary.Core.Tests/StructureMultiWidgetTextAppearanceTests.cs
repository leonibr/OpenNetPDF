using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetTextAppearanceTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task AuthoredTextWidgetsKeepDirectAppearanceOwnersAcrossFillRegenerationAndRoundTrips()
    {
        using var builder = CreateBuilder(out var form, out var widgets, out var appearance);
        AssertTextMappings(builder.GetStructure(TestContext.Current.CancellationToken), [0, 1]);

        builder.FillForm([new PdfFormTextUpdate("multi.text", "Changed value")], appearance,
            TestContext.Current.CancellationToken);
        AssertTextMappings(builder.GetStructure(TestContext.Current.CancellationToken), [0, 1]);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);
        AssertTextMappings(builder.GetStructure(TestContext.Current.CancellationToken), [0, 1]);
        Assert.Equal("Changed value", Assert.IsType<PdfTextFieldInfo>(
            builder.GetForm(TestContext.Current.CancellationToken)!.Fields.Single()).Value);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            AssertTextMappings(reopened.GetStructure(TestContext.Current.CancellationToken), [0, 1]);
            Assert.Equal("Changed value", Assert.IsType<PdfTextFieldInfo>(
                reopened.GetForm(TestContext.Current.CancellationToken)!.Fields.Single()).Value);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertTextMappings(asyncReopened.GetStructure(TestContext.Current.CancellationToken), [0, 1]);
        Assert.Equal("Changed value", Assert.IsType<PdfTextFieldInfo>(
            (await asyncReopened.GetFormAsync(TestContext.Current.CancellationToken))!.Fields.Single()).Value);
    }

    [Fact]
    public void IncompleteAndMixedTextFieldMembershipRefuseWithoutChangingStructure()
    {
        using var builder = CreateBuilder(out var form, out var widgets, out _,
            includeSecondField: true);
        builder.AssociateStructureAnnotation(form, 0, widgets[0].Index, TestContext.Current.CancellationToken);
        var beforeIncomplete = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetNormalAppearance(
            form, 0, widgets[0].Index, TestContext.Current.CancellationToken));
        Assert.Equal(beforeIncomplete, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));

        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureAnnotation(
            form, 0, widgets[2].Index, TestContext.Current.CancellationToken));
        Assert.Equal(beforeIncomplete, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));

        builder.AssociateStructureAnnotation(form, 1, widgets[1].Index, TestContext.Current.CancellationToken);
        var beforeComplete = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widgets[0].Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 1, widgets[1].Index, TestContext.Current.CancellationToken);
        Assert.Equal(2, AppearanceMappings(builder.GetStructure(TestContext.Current.CancellationToken)).Length);
        Assert.NotEqual(beforeComplete, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void AppearanceQuotaRefusesTextAssociationAtomically()
    {
        using var builder = CreateBuilder(out var form, out var widgets, out _,
            options: new PdfBuildOptions { MaxStructureContentItems = 2 });
        var before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));

        var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetNormalAppearance(
            form, 0, widgets[0].Index, TestContext.Current.CancellationToken));

        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxStructureContentItems", error.LimitName);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Empty(AppearanceMappings(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    private static PdfDocumentBuilder CreateBuilder(out PdfStructureElement form,
        out PdfWidgetAnnotationInfo[] widgets, out PdfFormAppearanceOptions appearance,
        bool includeSecondField = false, PdfBuildOptions? options = null)
    {
        var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        using var fontStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontStream, new PdfFontOptions { LeaveOpen = true });
        var style = new PdfFormTextStyle(font, 12);
        var primary = new PdfTextFieldDefinition("multi.text", style)
        {
            Value = "Before",
            Widgets = [new(0, new(40, 650, 320, 690)), new(1, new(40, 650, 320, 690))]
        };
        PdfFormFieldDefinition[] definitions = includeSecondField
            ? [primary, new PdfTextFieldDefinition("other.text", style)
                { Value = "Other", Widgets = [new(0, new(350, 650, 600, 690)), new(1, new(350, 650, 600, 690))] }]
            : [primary];
        builder.SetForm(new(definitions), TestContext.Current.CancellationToken);
        appearance = new PdfFormAppearanceOptions { Styles = [new("multi.text") { TextStyle = style }] };
        builder.FillForm([new PdfFormTextUpdate("multi.text", "Before")], appearance,
            TestContext.Current.CancellationToken);
        var first = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>().Where(item => item.Rectangle.Left == 40));
        var second = Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>().Where(item => item.Rectangle.Left == 40));
        if (includeSecondField)
        {
            builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
            var otherFirst = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken)
                .Items.OfType<PdfWidgetAnnotationInfo>().Where(item => item.Rectangle.Left == 350));
            var otherSecond = Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken)
                .Items.OfType<PdfWidgetAnnotationInfo>().Where(item => item.Rectangle.Left == 350));
            widgets = [first, second, otherFirst, otherSecond];
        }
        else widgets = [first, second];

        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        return builder;
    }

    private static void AssertTextMappings(PdfStructure? structure, int[] expectedPages)
    {
        var form = Flatten(structure).Single(element => element.Role == "Form");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        Assert.Equal(2, objects.Length);
        Assert.Equal(expectedPages, objects.Select(item => item.PageIndex).Order());
        Assert.All(objects, item => Assert.Equal(PdfStructureObjectKind.Annotation, item.Kind));

        var appearances = AppearanceMappings(structure);
        Assert.Equal(2, appearances.Length);
        Assert.All(appearances, item => Assert.Null(item.AppearanceStateName));
        Assert.Equal(expectedPages, appearances.Select(item => item.PageIndex).Order());
        Assert.Equal(2, appearances.Select(item => item.StreamIndex).Distinct().Count());
    }

    private static PdfStructureMarkedContentInfo[] AppearanceMappings(PdfStructure? structure)
        => Flatten(structure).SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>())
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();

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
