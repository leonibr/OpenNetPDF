using PdfLibrary;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class StructureMultiWidgetTextScaleTests
{
    [Fact]
    public void ExistingSingleWidgetTextAppearanceScalingRemainsSupported()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        using var fontBytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontBytes, new PdfFontOptions { LeaveOpen = true },
            TestContext.Current.CancellationToken);
        var style = new PdfFormTextStyle(font, 12);
        var appearance = new PdfFormAppearanceOptions
            { Styles = [new("single.scale-text") { TextStyle = style }] };
        builder.SetForm(new([new PdfTextFieldDefinition("single.scale-text", style)
        {
            Value = "Before",
            Widgets = [new(0, new(40, 650, 250, 686))]
        }]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormTextUpdate("single.scale-text", "Before")], appearance,
            TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);
        var widget = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>());
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, TestContext.Current.CancellationToken);
        string before = StructureKey(builder.GetStructure(TestContext.Current.CancellationToken));

        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);

        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task ScaleContentPreservesEverySamePageTextWidgetAssociation()
    {
        using var builder = CreateBuilder(out _, out var widgets);
        var initialStructure = builder.GetStructure(TestContext.Current.CancellationToken);
        AssertMappings(initialStructure);
        string before = StructureKey(initialStructure);
        Assert.Equal(2, widgets.Length);

        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);

        var scaledStructure = builder.GetStructure(TestContext.Current.CancellationToken);
        AssertMappings(scaledStructure);
        Assert.Equal(before, StructureKey(scaledStructure));
        var scaledWidgets = builder.GetAnnotations(0, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>().OrderBy(widget => widget.Rectangle.Top).ToArray();
        Assert.Equal(2, scaledWidgets.Length);
        Assert.Equal(new[] { 323d, 343d }, scaledWidgets.Select(widget => widget.Rectangle.Top).Order());
        Assert.NotNull(builder.GetStructure(TestContext.Current.CancellationToken));

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            var reopenedStructure = reopened.GetStructure(TestContext.Current.CancellationToken);
            AssertMappings(reopenedStructure);
            Assert.Equal(before, StructureKey(reopenedStructure));
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
            var reopenedWidgets = reopened.GetAnnotations(0, TestContext.Current.CancellationToken)
                .Items.OfType<PdfWidgetAnnotationInfo>().OrderBy(widget => widget.Rectangle.Top).ToArray();
            Assert.Equal(2, reopenedWidgets.Length);
            Assert.Equal(new[] { 323d, 343d }, reopenedWidgets.Select(widget => widget.Rectangle.Top).Order());
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        var asyncStructure = asyncReopened.GetStructure(TestContext.Current.CancellationToken);
        AssertMappings(asyncStructure);
        Assert.Equal(before, StructureKey(asyncStructure));
        Assert.Empty(asyncReopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task ScaleContentResizesOnlyTheSelectedPageInACrossPageTextField()
    {
        using var builder = CreateBuilder(out _, out _, samePage: false);
        var structure = builder.GetStructure(TestContext.Current.CancellationToken);
        AssertMappings(structure);
        string before = StructureKey(structure);
        var initialBounds = WidgetRectanglesAcrossPages(builder);

        builder.ResizePage(0, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);

        var afterFirstPage = WidgetRectanglesAcrossPages(builder);
        Assert.Equal((20d, 325d, 125d, 343d), afterFirstPage[0]);
        Assert.Equal(initialBounds[1], afterFirstPage[1]);
        Assert.Equal(before, StructureKey(builder.GetStructure(TestContext.Current.CancellationToken)));

        builder.ResizePage(1, new(306, 396), PdfPageResizeMode.ScaleContent,
            TestContext.Current.CancellationToken);

        var afterBothPages = WidgetRectanglesAcrossPages(builder);
        Assert.Equal((20d, 305d, 125d, 323d), afterBothPages[1]);
        var scaledStructure = builder.GetStructure(TestContext.Current.CancellationToken);
        AssertMappings(scaledStructure);
        Assert.Equal(before, StructureKey(scaledStructure));

        using var synchronous = new MemoryStream();
        builder.Save(synchronous, cancellationToken: TestContext.Current.CancellationToken);
        synchronous.Position = 0;
        using (var reopened = PdfDocument.Open(synchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            AssertMappings(reopened.GetStructure(TestContext.Current.CancellationToken));
            Assert.Equal(before, StructureKey(reopened.GetStructure(TestContext.Current.CancellationToken)));
            Assert.Equal(afterBothPages, DocumentWidgetRectanglesAcrossPages(reopened));
            Assert.Empty(reopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
        }

        using var asynchronous = new MemoryStream();
        await builder.SaveAsync(asynchronous, cancellationToken: TestContext.Current.CancellationToken);
        asynchronous.Position = 0;
        using var asyncReopened = await PdfDocument.OpenAsync(asynchronous,
            new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertMappings(asyncReopened.GetStructure(TestContext.Current.CancellationToken));
        Assert.Equal(afterBothPages, DocumentWidgetRectanglesAcrossPages(asyncReopened));
        Assert.Empty(asyncReopened.ValidateStructure(TestContext.Current.CancellationToken).Issues);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void IncompleteWidgetGroupsRefuseWithoutMutation()
    {
        using (var incomplete = CreateBuilder(out _, out _, associateSecond: false, samePage: false))
        {
            string before = StructureKey(incomplete.GetStructure(TestContext.Current.CancellationToken));
            var beforeWidgets = WidgetRectanglesAcrossPages(incomplete);
            var error = Assert.Throws<PdfException>(() => incomplete.ResizePage(0, new(306, 396),
                PdfPageResizeMode.ScaleContent, TestContext.Current.CancellationToken));
            Assert.Equal("UnsupportedFeature", error.Code);
            Assert.Equal("PDF-041", error.FeatureId);
            Assert.Equal(before, StructureKey(incomplete.GetStructure(TestContext.Current.CancellationToken)));
            Assert.Equal(beforeWidgets, WidgetRectanglesAcrossPages(incomplete));
        }
    }

    private static PdfDocumentBuilder CreateBuilder(out PdfStructureElement form,
        out PdfWidgetAnnotationInfo[] widgets, bool associateSecond = true, bool samePage = true)
    {
        var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        if (!samePage) builder.AddPage(new(612, 792));
        using var fontBytes = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontBytes, new PdfFontOptions { LeaveOpen = true },
            TestContext.Current.CancellationToken);
        const string fieldName = "scale.multi-text";
        var style = new PdfFormTextStyle(font, 12);
        var appearance = new PdfFormAppearanceOptions { Styles = [new(fieldName) { TextStyle = style }] };
        var secondPage = samePage ? 0 : 1;
        builder.SetForm(new([new PdfTextFieldDefinition(fieldName, style)
        {
            Value = "Before",
            Widgets = [new(0, new(40, 650, 250, 686)), new(secondPage, new(40, 610, 250, 646))]
        }]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormTextUpdate(fieldName, "Before")], appearance,
            TestContext.Current.CancellationToken);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);

        var pageZeroWidgets = builder.GetAnnotations(0, TestContext.Current.CancellationToken)
            .Items.OfType<PdfWidgetAnnotationInfo>().OrderBy(widget => widget.Rectangle.Bottom).ToArray();
        var first = pageZeroWidgets[0];
        var second = samePage ? pageZeroWidgets[1] : Assert.Single(builder.GetAnnotations(secondPage,
            TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        widgets = [first, second];
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null,
            TestContext.Current.CancellationToken);
        form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, first.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, first.Index, TestContext.Current.CancellationToken);
        if (associateSecond)
        {
            builder.AssociateStructureAnnotation(form, secondPage, second.Index, TestContext.Current.CancellationToken);
            builder.AssociateStructureWidgetNormalAppearance(form, secondPage, second.Index,
                TestContext.Current.CancellationToken);
        }
        return builder;
    }

    private static string StructureKey(PdfStructure? structure)
        => string.Join("|", Flatten(structure).Select(element => element.Role + ":" + string.Join(",",
            element.Children.Select(child => child switch
            {
                PdfStructureObjectReferenceInfo obj => $"O{obj.PageIndex}:{obj.AnnotationIndex}:{obj.Kind}",
                PdfStructureMarkedContentInfo marked => $"M{marked.PageIndex}:{marked.AnnotationIndex}:{marked.AppearanceKind}:{marked.AppearanceStateName}",
                _ => child.GetType().Name
            }))));

    private static void AssertMappings(PdfStructure? structure)
    {
        var form = Flatten(structure).Single(element => element.Role == "Form");
        var objects = form.Children.OfType<PdfStructureObjectReferenceInfo>().ToArray();
        var appearances = form.Children.OfType<PdfStructureMarkedContentInfo>()
            .Where(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance
                && item.AppearanceKind == PdfStructureAppearanceKind.Normal).ToArray();
        Assert.Equal(2, objects.Length);
        Assert.Equal(2, appearances.Length);
        Assert.All(appearances, item => Assert.Null(item.AppearanceStateName));
        Assert.Equal(2, appearances.Select(item => item.StreamIndex).Distinct().Count());
        Assert.All(objects, widget => Assert.Single(appearances.Where(item =>
            item.PageIndex == widget.PageIndex && item.AnnotationIndex == widget.AnnotationIndex)));
    }

    private static (double Left, double Bottom, double Right, double Top)[] WidgetRectanglesAcrossPages(
        PdfDocumentBuilder builder)
        => Enumerable.Range(0, 2).SelectMany(page => builder.GetAnnotations(page,
                TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>()
            .OrderBy(widget => widget.Rectangle.Bottom)
            .Select(widget => (widget.Rectangle.Left, widget.Rectangle.Bottom,
                widget.Rectangle.Right, widget.Rectangle.Top))).ToArray();

    private static (double Left, double Bottom, double Right, double Top)[] DocumentWidgetRectanglesAcrossPages(
        PdfDocument document)
        => Enumerable.Range(0, 2).SelectMany(page => document.GetAnnotations(page,
                TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>()
            .OrderBy(widget => widget.Rectangle.Bottom)
            .Select(widget => (widget.Rectangle.Left, widget.Rectangle.Bottom,
                widget.Rectangle.Right, widget.Rectangle.Top))).ToArray();

    private static IEnumerable<PdfStructureElementInfo> Flatten(PdfStructure? structure)
    {
        if (structure is null) yield break;
        var pending = new Stack<PdfStructureElementInfo>(structure.RootElements.Reverse());
        while (pending.Count != 0)
        {
            var current = pending.Pop();
            yield return current;
            foreach (var child in current.Children.Reverse())
                if (child is PdfStructureElementInfo nested) pending.Push(nested);
        }
    }
}
