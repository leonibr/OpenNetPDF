using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormAssemblyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RepeatedPageImportsUseIndependentPrefixesAndOwnWidgetsAfterSourceClosure(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var destination = PdfDocumentBuilder.Create();
        PdfForm sourceSnapshot;
        using (var input = new MemoryStream(Source(), writable: false))
        {
            await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: token)
                : PdfDocument.Open(input, cancellationToken: token);
            sourceSnapshot = Assert.IsType<PdfForm>(asynchronous ? await source.GetFormAsync(token) : source.GetForm(token));
            await Import(destination, source, [1, 0, 1], "first", asynchronous);
            await Import(destination, source, [0, 1], "second", asynchronous);
        }
        Assert.Equal(5, PageCount(await R2FormFillTests.Save(destination, asynchronous)));
        AssertTransaction(destination.GetForm(token), "first", [0, 1, 2]);
        AssertTransaction(destination.GetForm(token), "second", [3, 4]);
        destination.ReorderPages([4, 2, 3, 1, 0], token);
        AssertTransaction(destination.GetForm(token), "first", [1, 3, 4]);
        AssertTransaction(destination.GetForm(token), "second", [0, 2]);
        destination.SetPageRotation(3, 90, token);
        destination.SetPageCropBox(3, new(0, 0, 600, 780), token);
        destination.ResizePage(3, new(306, 396), PdfPageResizeMode.ScaleContent, token);
        var edited = Field(destination.GetForm(token), "first.approval");
        Assert.Equal(new PdfPageBox(15, 325, 150, 355), Assert.Single(edited.Widgets, widget => widget.PageIndex == 3).Rectangle);
        destination.RemovePage(4, cancellationToken: token);
        AssertTransaction(destination.GetForm(token), "first", [1, 3]);
        AssertTransaction(destination.GetForm(token), "second", [0, 2]);
        var firstSave = await R2FormFillTests.Save(destination, asynchronous);
        Assert.Equal(firstSave, await R2FormFillTests.Save(destination, asynchronous));
        var reopened = await R2FormFillTests.Read(firstSave, asynchronous);
        AssertTransaction(reopened, "first", [1, 3]);
        AssertTransaction(reopened, "second", [0, 2]);
        Assert.Equal(4, reopened.Fields.Count);
        Assert.Equal(new[] { 0, 1 }, Field(sourceSnapshot, "approval").Widgets.Select(widget => widget.PageIndex).Order());
        Assert.Equal(new PdfPageBox(30, 650, 300, 710), Field(sourceSnapshot, "approval").Widgets[0].Rectangle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PartialFieldImportAndNameCollisionLeaveTheDestinationAndOutputIntact(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var destination = PdfDocumentBuilder.Create();
        using var input = new MemoryStream(Source(), writable: false);
        await using var source = asynchronous ? await PdfDocument.OpenAsync(input, cancellationToken: token)
            : PdfDocument.Open(input, cancellationToken: token);
        await Import(destination, source, [0, 1], "original", asynchronous);
        var snapshot = Assert.IsType<PdfForm>(destination.GetForm(token));
        var before = await R2FormFillTests.Save(destination, asynchronous);
        var partial = await Assert.ThrowsAsync<PdfException>(() => Import(destination, source, [0], "candidate", asynchronous));
        Assert.Equal("UnsupportedFeature", partial.Code);
        Assert.Equal("PDF-041", partial.FeatureId);
        Assert.Equal(asynchronous ? "ImportPagesAsync" : "ImportPages", partial.Operation);
        Assert.Equal(before, await R2FormFillTests.Save(destination, asynchronous));
        await Assert.ThrowsAsync<InvalidOperationException>(() => Import(destination, source, [0, 1], "original", asynchronous));
        Assert.Equal(2, PageCount(await R2FormFillTests.Save(destination, asynchronous)));
        Assert.Equal(before, await R2FormFillTests.Save(destination, asynchronous));
        AssertTransaction(destination.GetForm(token), "original", [0, 1]);
        AssertTransaction(snapshot, "original", [0, 1]);
    }

    [Fact]
    public async Task RemovingAWidgetPageRetainsLogicalValuesAndDetachedSnapshots()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        builder.SetForm(new([Check("approval", [new(0, new(30, 650, 300, 710))])]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        builder.RemovePage(0, cancellationToken: token);
        var after = Assert.IsType<PdfForm>(builder.GetForm(token));
        Assert.Empty(Field(after, "approval").Widgets);
        Assert.Equal("Yes", Field(after, "approval").Value);
        Assert.Equal("Off", Field(after, "approval").DefaultValue);
        Assert.Single(Field(snapshot, "approval").Widgets);
        var reopened = await R2FormFillTests.Read(await R2FormFillTests.Save(builder, true), true);
        Assert.Empty(Field(reopened, "approval").Widgets);
        Assert.Equal("Yes", Field(reopened, "approval").Value);
    }

    [Fact]
    public async Task WholeFormReplacementAndRemovalKeepIndependentAnnotations()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(350, 650, 374, 674))
            { Name = "independent-note", Contents = "Keep this comment" }, token);
        builder.SetForm(new([Check("old", [new(0, new(30, 650, 300, 710))])]), token);
        var original = Assert.IsType<PdfForm>(builder.GetForm(token));
        builder.SetForm(new([Check("replacement", [new(0, new(30, 550, 300, 610))])]), token);
        Assert.Equal("replacement", Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields).FullName);
        Assert.Equal("old", Assert.Single(original.Fields).FullName);
        builder.SetForm(null, token);
        Assert.Null(builder.GetForm(token));
        Assert.Equal("independent-note", Assert.Single(builder.GetAnnotations(0, token).Items.OfType<PdfTextAnnotationInfo>()).Name);
        var bytes = await R2FormFillTests.Save(builder, true);
        using var output = new MemoryStream(bytes, writable: false);
        await using var reader = await PdfDocument.OpenAsync(output, cancellationToken: token);
        Assert.Null(await reader.GetFormAsync(token));
        Assert.Equal("independent-note", Assert.Single((await reader.GetAnnotationsAsync(0, token)).Items.OfType<PdfTextAnnotationInfo>()).Name);
    }

    [Fact]
    public async Task ImportQuotaFailureAndPreCancellationCannotPublishNewPagesOrFields()
    {
        var token = TestContext.Current.CancellationToken;
        using var destination = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxFormWidgets = 1 });
        destination.AddPage(new(612, 792));
        destination.SetForm(new([Check("initial", [new(0, new(30, 650, 300, 710))])]), token);
        using var input = new MemoryStream(Source(), writable: false);
        await using var source = await PdfDocument.OpenAsync(input, cancellationToken: token);
        var before = await R2FormFillTests.Save(destination, false);
        var error = await Assert.ThrowsAsync<PdfException>(() => Import(destination, source, [0, 1], "candidate", true));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("MaxFormWidgets", error.LimitName);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(token); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => destination.ImportPagesAsync(source, [0, 1], cancellationToken: cancellation.Token));
        Assert.Equal(1, PageCount(await R2FormFillTests.Save(destination, true)));
        Assert.Equal("initial", Assert.Single(Assert.IsType<PdfForm>(destination.GetForm(token)).Fields).FullName);
        Assert.Equal(before, await R2FormFillTests.Save(destination, true));
    }

    private static byte[] Source()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        builder.SetForm(new([
            Check("approval", [new(0, new(30, 650, 300, 710)), new(1, new(30, 650, 300, 710))]),
            new PdfCheckBoxFieldDefinition("data", []) { Value = null, DefaultValue = "Off" }
        ]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None }, token);
        return output.ToArray();
    }

    private static PdfCheckBoxFieldDefinition Check(string name, PdfFormWidgetDefinition[] widgets)
        => new(name, widgets.Select(widget => new PdfFormButtonWidgetDefinition(widget, "Yes")).ToArray())
            { Value = "Yes", DefaultValue = "Off" };

    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] pages, string prefix, bool asynchronous)
    {
        var options = new PdfImportOptions { FormFieldNamePrefix = prefix };
        if (asynchronous) await builder.ImportPagesAsync(source, pages, options, TestContext.Current.CancellationToken);
        else builder.ImportPages(source, pages, options, TestContext.Current.CancellationToken);
    }

    private static int PageCount(byte[] pdf)
    {
        using var source = new MemoryStream(pdf, writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        return document.PageCount;
    }

    private static PdfCheckBoxFieldInfo Field(PdfForm? form, string name)
        => Assert.IsType<PdfCheckBoxFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(form).Fields, field => field.FullName == name));

    private static void AssertTransaction(PdfForm? form, string prefix, int[] pages)
    {
        var check = Field(form, prefix + ".approval");
        Assert.Equal("Yes", check.Value); Assert.Equal("Off", check.DefaultValue);
        Assert.Equal(pages, check.Widgets.Select(widget => widget.PageIndex).Order());
        Assert.All(check.Widgets, widget => { Assert.True(widget.HasNormalAppearance); Assert.Equal("Yes", widget.AppearanceState); });
        var data = Field(form, prefix + ".data");
        Assert.Null(data.Value); Assert.Equal("Off", data.DefaultValue); Assert.Empty(data.Widgets);
    }
}
