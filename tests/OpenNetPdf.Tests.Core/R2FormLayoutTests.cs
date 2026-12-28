using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormLayoutTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoWidgetsPreserveBoundedMultilineWhitespace(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
            { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 });
        builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Directory.Build.props"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("The repository fixture root is missing.");
        using var source = File.OpenRead(Path.Combine(root.FullName, "samples", "OpenNetPdf.Samples.Web", "Fixtures", "I43", "AMFormText-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.SetForm(new([new PdfTextFieldDefinition("notes", new(font))
        {
            Value = "Before", DefaultValue = "Reset", Flags = PdfFormFieldFlags.Multiline,
            Widgets = [new(0, new(30, 450, 250, 710)), new(1, new(30, 450, 250, 710))]
        }]), token);
        const string expected = "Row one\nWords wrap over several rows.";
        try
        {
            builder.FillForm([new PdfFormTextUpdate("notes", expected)], new()
            {
                Styles = [new("notes") { TextStyle = new(font, 18), BaseDirection = PdfParagraphBaseDirection.LeftToRight }]
            }, token);
        }
        catch (PdfException error)
        {
            Assert.Fail($"FillForm failed: {error.Code}, {error.FeatureId}, {error.LimitName}; {error}");
        }
        var form = Assert.IsType<PdfForm>(builder.GetForm(token));
        AssertNotes(form, expected);
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true };
        if (asynchronous) await builder.SaveAsync(output, options, token);
        else builder.Save(output, options, token);
        output.Position = 0;
        var open = new PdfOpenOptions { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 };
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(output, open, token)
            : PdfDocument.Open(output, open, token);
        AssertNotes(Assert.IsType<PdfForm>(asynchronous ? await reader.GetFormAsync(token) : reader.GetForm(token)), expected);
    }

    [Fact]
    public async Task LongerMultilineCandidateKeepsThePreviouslySavedFormWhenItsSharedBudgetIsExhausted()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        builder.SetForm(new([new PdfTextFieldDefinition("notes", new(font))
        {
            Value = "Before", DefaultValue = "Reset", Flags = PdfFormFieldFlags.Multiline,
            Widgets = [new(0, new(30, 450, 250, 710)), new(1, new(30, 450, 250, 710))]
        }]), token);
        var snapshot = Assert.IsType<PdfForm>(builder.GetForm(token));
        var before = await R2FormFillTests.Save(builder, false);
        var error = Assert.Throws<PdfException>(() => builder.FillForm(
            [new PdfFormTextUpdate("notes", "Row one\nA second row has enough words to wrap and preserve every space.")], new()
            {
                Styles = [new("notes") { TextStyle = new(font, 18), BaseDirection = PdfParagraphBaseDirection.LeftToRight }]
            }, token));
        TestContext.Current.TestOutputHelper!.WriteLine($"Actual bounded multiline refusal: {error.Code}, {error.FeatureId}, {error.Operation}, {error.LimitName}");
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("FillForm", error.Operation); Assert.Equal("MaxWorkPerOperation", error.LimitName);
        Assert.Equal(before, await R2FormFillTests.Save(builder, true));
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(snapshot.Fields)).Value);
        Assert.Equal("Before", Assert.IsType<PdfTextFieldInfo>(Assert.Single(Assert.IsType<PdfForm>(builder.GetForm(token)).Fields)).Value);
    }

    private static void AssertNotes(PdfForm form, string expected)
    {
        var field = Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields));
        Assert.Equal(expected, field.Value); Assert.Equal("Reset", field.DefaultValue);
        Assert.Equal(new[] { 0, 1 }, field.Widgets.Select(widget => widget.PageIndex));
        Assert.All(field.Widgets, widget => Assert.True(widget.HasNormalAppearance));
    }
}
