using System.Text;
using OpenNetPdf;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class StructureWidgetAppearanceAuthoringTests
{
    [Fact]
    public void GeneratedDirectNormalAppearanceRemainsAssociatedAfterRegenerationAndReopen()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        using var fontStream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(fontStream, new PdfFontOptions { LeaveOpen = true }, cancellationToken: TestContext.Current.CancellationToken);
        const string name = "structure.direct";
        var textStyle = new PdfFormTextStyle(font, 12);
        builder.SetForm(new([new PdfTextFieldDefinition(name, textStyle)
        {
            Value = "I", Widgets = [new(0, new(40, 650, 320, 690))]
        }]), TestContext.Current.CancellationToken);
        var appearance = new PdfFormAppearanceOptions { Styles = [new(name) { TextStyle = textStyle }] };
        builder.FillForm([new PdfFormTextUpdate(name, "I")], appearance, TestContext.Current.CancellationToken);
        var widget = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, TestContext.Current.CancellationToken);

        AssertMcr(builder.GetStructure(TestContext.Current.CancellationToken), PdfStructureAppearanceKind.Normal);
        builder.RegenerateFormAppearances(appearance, TestContext.Current.CancellationToken);
        AssertMcr(builder.GetStructure(TestContext.Current.CancellationToken), PdfStructureAppearanceKind.Normal);

        using var output = new MemoryStream();
        builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        output.Position = 0;
        using var reopened = PdfDocument.Open(output, new PdfOpenOptions { LeaveOpen = true }, TestContext.Current.CancellationToken);
        AssertMcr(reopened.GetStructure(TestContext.Current.CancellationToken), PdfStructureAppearanceKind.Normal);
    }

    [Fact]
    public void GeneratedNamedNormalStatesEachRetainTheirOwnMcrAfterRegeneration()
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792));
        const string name = "structure.states";
        builder.SetForm(new([new PdfCheckBoxFieldDefinition(name,
            [new(new(0, new(40, 650, 80, 690)), "Enabled")]) { Value = "Enabled" }]),
            TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormCheckBoxUpdate(name, "Enabled")], cancellationToken: TestContext.Current.CancellationToken);
        var widget = Assert.Single(builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>());
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, TestContext.Current.CancellationToken);
        builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, TestContext.Current.CancellationToken);

        var expected = new[] { "Off", "Enabled" }.Select(name => Encoding.ASCII.GetBytes(name)).ToArray();
        AssertStateMcrs(builder.GetStructure(TestContext.Current.CancellationToken), expected);
        builder.RegenerateFormAppearances(cancellationToken: TestContext.Current.CancellationToken);
        AssertStateMcrs(builder.GetStructure(TestContext.Current.CancellationToken), expected);
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void StructureContentQuotaRejectsAssociationWithoutAddingAnyMcr()
    {
        var (builder, form, widgetIndex) = PreparedCheckBox(new PdfBuildOptions { MaxStructureContentItems = 1 });
        using (builder)
        {
            var error = Assert.Throws<PdfException>(() => builder.AssociateStructureWidgetNormalAppearance(
                form, 0, widgetIndex, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("MaxStructureContentItems", error.LimitName);
            Assert.DoesNotContain(Marked(builder.GetStructure(TestContext.Current.CancellationToken)), item => item.Scope == PdfStructureStreamScope.AnnotationAppearance);
        }
    }

    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public void CancellationAndDuplicateAssociationDoNotPartiallyChangeTheStructure()
    {
        var (builder, form, widgetIndex) = PreparedCheckBox();
        using (builder)
        {
            Assert.Throws<ArgumentException>(() => builder.AssociateStructureWidgetNormalAppearance(
                form, 0, widgetIndex + 1, TestContext.Current.CancellationToken));
            Assert.DoesNotContain(Marked(builder.GetStructure(TestContext.Current.CancellationToken)), item => item.Scope == PdfStructureStreamScope.AnnotationAppearance);
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            Assert.Throws<OperationCanceledException>(() => builder.AssociateStructureWidgetNormalAppearance(
                form, 0, widgetIndex, cancelled.Token));
            Assert.DoesNotContain(Marked(builder.GetStructure(TestContext.Current.CancellationToken)), item => item.Scope == PdfStructureStreamScope.AnnotationAppearance);

            builder.AssociateStructureWidgetNormalAppearance(form, 0, widgetIndex, TestContext.Current.CancellationToken);
            Assert.Throws<InvalidOperationException>(() => builder.AssociateStructureWidgetNormalAppearance(
                form, 0, widgetIndex, TestContext.Current.CancellationToken));
            Assert.Equal(2, Marked(builder.GetStructure(TestContext.Current.CancellationToken))
                .Count(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance));
            var removal = Assert.Throws<PdfException>(() => builder.SetForm(null, TestContext.Current.CancellationToken));
            Assert.Equal("UnsupportedFeature", removal.Code);
            Assert.Equal("PDF-041", removal.FeatureId);
            Assert.Equal(2, Marked(builder.GetStructure(TestContext.Current.CancellationToken))
                .Count(item => item.Scope == PdfStructureStreamScope.AnnotationAppearance));
        }
    }

    private static (PdfDocumentBuilder Builder, PdfStructureElement Form, int WidgetIndex) PreparedCheckBox(
        PdfBuildOptions? options = null)
    {
        var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(612, 792));
        const string name = "structure.states";
        builder.SetForm(new([new PdfCheckBoxFieldDefinition(name,
            [new(new(0, new(40, 650, 80, 690)), "Enabled"), new(new(0, new(90, 650, 130, 690)), "Enabled")])
            { Value = "Enabled" }]), TestContext.Current.CancellationToken);
        builder.FillForm([new PdfFormCheckBoxUpdate(name, "Enabled")], cancellationToken: TestContext.Current.CancellationToken);
        var widget = builder.GetAnnotations(0, TestContext.Current.CancellationToken).Items.OfType<PdfWidgetAnnotationInfo>().First();
        var root = builder.AddStructureElement(new("Document") { Language = "en-GB" }, null, TestContext.Current.CancellationToken);
        var form = builder.AddStructureElement(new("Form"), root, TestContext.Current.CancellationToken);
        builder.AssociateStructureAnnotation(form, 0, widget.Index, TestContext.Current.CancellationToken);
        return (builder, form, widget.Index);
    }

    private static void AssertMcr(PdfStructure? structure, PdfStructureAppearanceKind kind)
    {
        var item = Assert.Single(Marked(structure), mcr => mcr.Scope == PdfStructureStreamScope.AnnotationAppearance);
        Assert.Equal(0, item.MarkedContentId);
        Assert.Equal(kind, item.AppearanceKind);
        Assert.Null(item.AppearanceStateName);
        Assert.NotNull(item.StreamIndex);
        Assert.NotNull(item.AnnotationIndex);
    }

    private static void AssertStateMcrs(PdfStructure? structure, byte[][] expected)
    {
        var items = Marked(structure).Where(mcr => mcr.Scope == PdfStructureStreamScope.AnnotationAppearance).ToArray();
        Assert.Equal(expected.Length, items.Length);
        Assert.Equal(expected.Length, items.Select(item => item.StreamIndex).Distinct().Count());
        Assert.All(items, item => Assert.Equal(0, item.MarkedContentId));
        Assert.Equal(expected.Select(bytes => Convert.ToHexString(bytes)), items.Select(item => Convert.ToHexString(item.AppearanceStateName!.ToArray())));
        Assert.All(items, item => Assert.NotNull(item.AnnotationIndex));
    }

    private static IEnumerable<PdfStructureMarkedContentInfo> Marked(PdfStructure? structure)
    {
        if (structure is null) yield break;
        foreach (var root in structure.RootElements)
            foreach (var item in Marked(root)) yield return item;
    }

    private static IEnumerable<PdfStructureMarkedContentInfo> Marked(PdfStructureElementInfo element)
    {
        foreach (var child in element.Children)
        {
            if (child is PdfStructureMarkedContentInfo marked) yield return marked;
            else if (child is PdfStructureElementInfo nested)
                foreach (var nestedMarked in Marked(nested)) yield return nestedMarked;
        }
    }
}
