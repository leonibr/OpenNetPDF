using System.Text;
using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetButtonAppearanceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthoredButtonWidgetsKeepExactStateOwnersAcrossFillRegenerationAndRoundTrips(bool radio)
    {
        using var builder = CreateBuilder(radio, out var form, out var widgets, out var name);
        var expectedStates = radio ? new[] { "Off", "First", "Off", "Second" }
            : new[] { "Off", "Enabled", "Off", "Enabled" };
        var expectedPages = new[] { 0, 0, 1, 1 };

        AssertButtonMappings(builder.GetStructure(TestContext.Current.CancellationToken), expectedStates, expectedPages);
        builder.FillForm(radio
                ? [new PdfFormRadioUpdate(name, 1)]
                : [new PdfFormCheckBoxUpdate(name, "Enabled")],
            cancellationToken: TestContext.Current.CancellationToken);
        AssertButtonMappings(builder.GetStructure(TestContext.Current.CancellationToken), expectedStates, expectedPages);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        AssertButtonMappings(builder.GetStructure(TestContext.Current.CancellationToken), expectedStates, expectedPages);

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous, new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
            AssertButtonMappings(reopened.GetStructure(TestContext.Current.CancellationToken), expectedStates, expectedPages);

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous, new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertButtonMappings(asyncReopened.GetStructure(TestContext.Current.CancellationToken), expectedStates, expectedPages);
    }

    [Fact]
    public void IncompleteDuplicateAndMixedFieldMembershipFailWithoutChangingStructure()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        builder.SetForm(new([
            new PdfCheckBoxFieldDefinition("check", [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 650, 80, 690)), "Enabled")]),
            new PdfPushButtonFieldDefinition("push")
            { Widgets = [new(0, new(100, 650, 180, 690))] }
        ]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormCheckBoxUpdate("check", "Enabled")], cancellationToken: TestContext.Current.CancellationToken);
        var widgets = builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>().ToArray();
        var secondPageWidget = Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        var pushWidget = widgets.Single(item => item.Rectangle.Left == 100);
        var checkboxFirst = widgets.Single(item => item.Rectangle.Left == 40);
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, checkboxFirst.Index, TestContext.Current.CancellationToken);
        var before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));

        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetNormalAppearance(
            form, 0, checkboxFirst.Index, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureAnnotation(
            form, 0, pushWidget.Index, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureAnnotation(
            form, 0, checkboxFirst.Index, TestContext.Current.CancellationToken));
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));

        builder.AssociateStructureAnnotation(form, 1, secondPageWidget.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, checkboxFirst.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 1, secondPageWidget.Index, TestContext.Current.CancellationToken);
        Assert.Equal(4, AppearanceMappings(builder.GetStructure(TestContext.Current.CancellationToken)).Length);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void MultiWidgetAppearanceQuotaRefusesWithoutAppendingAnyStateMcr()
    {
        using var builder = CreateBuilder(false, out var form, out var widgets, out _,
            new PdfBuildOptions { MaxStructureContentItems = 3 });
        var before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));

        var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetNormalAppearance(
            form, 0, widgets[0].Index, TestContext.Current.CancellationToken));

        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxStructureContentItems", error.LimitName);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
        Assert.Empty(AppearanceMappings(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    private static PdfDocumentBuilder CreateBuilder(bool radio, out PdfStructureElement form,
        out PdfWidgetAnnotationInfo[] widgets, out string name, PdfBuildOptions? options = null)
    {
        var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(612, 792));
        builder.AddPage(new(612, 792));
        name = radio ? "multi.radio" : "multi.checkbox";
        PdfFormFieldDefinition definition = radio
            ? new PdfRadioFieldDefinition(name, [
                new(new(0, new(40, 650, 80, 690)), "First"),
                new(new(1, new(40, 650, 80, 690)), "Second")]) { Value = "Off" }
            : new PdfCheckBoxFieldDefinition(name, [
                new(new(0, new(40, 650, 80, 690)), "Enabled"),
                new(new(1, new(40, 650, 80, 690)), "Enabled")]) { Value = "Off" };
        builder.SetForm(new([definition]), TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        var first = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        var second = Assert.Single(builder.GetAnnotations(1, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        widgets = [first, second];
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, first.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 1, second.Index, TestContext.Current.CancellationToken);
        for(int i=0;i<widgets.Length;i++)
        {
            builder.AssociateStructureWidgetNormalAppearance(form, i, widgets[i].Index, TestContext.Current.CancellationToken);
        }
        return builder;
    }

    private static void AssertButtonMappings(PdfStructure? structure, string[] expectedStates, int[] expectedPages)
    {
        var form = Flatten(structure).Single(element => element.Role == "Form");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        Assert.Equal(2, objects.Length);
        Assert.Equal(new[] { 0, 1 }, objects.Select(item => item.PageIndex).Order());
        Assert.All(objects, item => Assert.Equal(PdfStructureObjectKind.Annotation, item.Kind));
        Assert.Equal(2, objects.Select(item => item.ObjectIndex).Distinct().Count());

        var appearances = AppearanceMappings(structure);
        Assert.Equal(expectedStates.Length, appearances.Length);
        Assert.Equal(expectedStates, appearances.Select(item => Encoding.ASCII.GetString(item.AppearanceStateName!.ToArray())));
        Assert.Equal(expectedPages, appearances.Select(item => item.PageIndex));
        Assert.All(appearances, item => Assert.Equal(0, item.AnnotationIndex));
        Assert.Equal(expectedStates.Length, appearances.Select(item => item.StreamIndex).Distinct().Count());
    }

    private static PdfStructureMarkedContentInfo[] AppearanceMappings(PdfStructure? structure)
        => Flatten(structure).SelectMany(element => element.Children.OfType<PdfStructureMarkedContentInfo>())
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();

    private static string StateKey(PdfStructureMarkedContentInfo item)
        => $"{item.PageIndex}:{item.AnnotationIndex}:{Convert.ToHexString(item.AppearanceStateName!.ToArray())}:{item.StreamIndex}";

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.ObjectIndex}",
                PdfStructureMarkedContentInfo marked => $"M{StateKey(marked)}",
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
