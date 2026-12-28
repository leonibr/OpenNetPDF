using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormFillTests
{
    [Fact]
    public async Task SelectedRegenerationAndEmptySelectionLeaveOtherValuesAndArtworkIntact()
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        builder.SetForm(new([
            new PdfTextFieldDefinition("first", new(font)) { Value = "Before", DefaultValue = "Reset first", Widgets = [Widget()] },
            new PdfTextFieldDefinition("second", new(font)) { Value = "Other", DefaultValue = "Reset second", Widgets = [Widget()] }
        ]), token);
        var original = Form(builder);
        builder.RegenerateFormAppearances(new() { FieldNames = ["first"] }, token);
        var selected = Form(builder);
        Assert.True(Assert.Single(Field<PdfTextFieldInfo>(selected, "first").Widgets).HasNormalAppearance);
        Assert.False(Assert.Single(Field<PdfTextFieldInfo>(selected, "second").Widgets).HasNormalAppearance);
        Assert.True(selected.NeedAppearances);
        var before = await Save(builder, false);
        builder.RegenerateFormAppearances(new() { FieldNames = [] }, token);
        Assert.Equal(before, await Save(builder, true));
        foreach (string[] names in new[] { new[] { "missing" }, new[] { "first", "first" } })
        {
            var error = Assert.Throws<ArgumentException>(() => builder.RegenerateFormAppearances(new() { FieldNames = names }, token));
            Assert.Equal("options", error.ParamName); Assert.Equal(before, await Save(builder, false));
        }
        builder.RegenerateFormAppearances(new() { FieldNames = ["second"] }, token);
        var reopened = await Read(await Save(builder, true), true);
        Assert.False(reopened.NeedAppearances);
        Assert.Equal("Before", Field<PdfTextFieldInfo>(reopened, "first").Value);
        Assert.Equal("Reset first", Field<PdfTextFieldInfo>(reopened, "first").DefaultValue);
        Assert.Equal("Other", Field<PdfTextFieldInfo>(reopened, "second").Value);
        Assert.Equal("Reset second", Field<PdfTextFieldInfo>(reopened, "second").DefaultValue);
        Assert.All(reopened.Fields, field => Assert.True(Assert.Single(field.Widgets).HasNormalAppearance));
        Assert.All(original.Fields, field => Assert.False(Assert.Single(field.Widgets).HasNormalAppearance));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FillAndRegenerationKeepDefaultsAndEveryWidgetConsistent(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        PdfForm original, filled, regenerated, reopened;
        using (var builder = PdfDocumentBuilder.Create())
        {
            builder.AddPage(new(612, 792)); builder.AddPage(new(612, 792));
            var font = Font(builder);
            PdfFormChoiceOption[] choices = [new("a-id", "Alpha"), new("b-id", "Beta"), new("c-id", "Gamma")];
            builder.SetForm(new([
                new PdfTextFieldDefinition("name", new(font))
                { Value = "Before", DefaultValue = "Reset name", MaximumLength = 80, Widgets = Widgets() },
                new PdfCheckBoxFieldDefinition("check", [new(Widget(), "Yes"), new(Widget(1), "Yes")])
                { Value = "Off", DefaultValue = "Yes" },
                new PdfRadioFieldDefinition("radio", [new(Widget(), "First"), new(Widget(1), "Second")])
                { Value = "First", DefaultValue = "First" },
                new PdfComboBoxFieldDefinition("combo", choices, new(font))
                { Value = "Alpha", DefaultValue = "Gamma", Widgets = Widgets() },
                new PdfListBoxFieldDefinition("list", choices, new(font))
                { SelectedIndexes = [1], DefaultSelectedIndexes = [2], MultiSelect = true, Widgets = Widgets() },
                new PdfPushButtonFieldDefinition("push")
                { Widgets = [new(0, new(30, 500, 300, 560)) { Caption = "Normal", RolloverCaption = "Over", DownCaption = "Down" }] },
                new PdfUnsignedSignatureFieldDefinition("signature") { Widgets = [Widget()] }
            ]), token);
            original = Form(builder);
            int[] indexes = [0, 1];
            var listUpdate = new PdfFormListBoxUpdate("list", indexes, 1);
            indexes[0] = 2; // The request owns its selection snapshot.
            builder.FillForm([
                new PdfFormTextUpdate("name", "After update"), new PdfFormCheckBoxUpdate("check", "Yes"),
                new PdfFormRadioUpdate("radio", 1), new PdfFormComboBoxUpdate("combo", "Beta"), listUpdate
            ], cancellationToken: token);
            filled = Form(builder);
            Assert.True(filled.NeedAppearances); // Unselected push/signature widgets still lack current artwork.
            builder.RegenerateFormAppearances(new()
            {
                Styles = [new("push") { TextStyle = new(font, 12) },
                    new("name") { TextStyle = new(font, 10, .1m, .2m, .4m) },
                    new("name") { WidgetIndex = 1, TextStyle = new(font, 14, .5m, 0, 0) }]
            }, token);
            regenerated = Form(builder);
            Assert.False(regenerated.NeedAppearances);
            Assert.Contains("0.1 0.2 0.4 rg", Encoding.ASCII.GetString(Field<PdfTextFieldInfo>(regenerated, "name").DefaultAppearance.ToArray()), StringComparison.Ordinal);
            var first = await Save(builder, asynchronous);
            Assert.Equal(first, await Save(builder, asynchronous));
            reopened = await Read(first, asynchronous);
        }
        Assert.Equal("Before", Field<PdfTextFieldInfo>(original, "name").Value);
        Assert.False(Assert.Single(Field<PdfTextFieldInfo>(original, "name").Widgets, w => w.PageIndex == 0).HasNormalAppearance);
        foreach (var form in new[] { filled, regenerated, reopened }) AssertFilled(form);
        foreach (var field in reopened.Fields)
            Assert.All(field.Widgets, widget => Assert.True(widget.HasNormalAppearance));
        var push = Assert.Single(Field<PdfPushButtonFieldInfo>(reopened, "push").Widgets);
        Assert.Equal("Normal", push.Caption); Assert.Equal("Over", push.RolloverCaption); Assert.Equal("Down", push.DownCaption);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NullAndEmptySelectionsDoNotAdoptDefaults(bool asynchronous)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        PdfFormChoiceOption[] choices = [new("a-id", "Alpha"), new("b-id", "Beta")];
        builder.SetForm(new([
            new PdfTextFieldDefinition("text", new(font)) { Value = "Current", DefaultValue = "Reset" },
            new PdfCheckBoxFieldDefinition("check", [new(Widget(), "Yes")]) { Value = "Yes", DefaultValue = "Yes" },
            new PdfComboBoxFieldDefinition("combo", choices, new(font)) { Value = "Alpha", DefaultValue = "Beta" },
            new PdfListBoxFieldDefinition("list", choices, new(font)) { SelectedIndexes = [0], DefaultSelectedIndexes = [1], TopIndex = 1 }
        ]), token);
        builder.FillForm([new PdfFormTextUpdate("text", null), new PdfFormCheckBoxUpdate("check", null),
            new PdfFormComboBoxUpdate("combo", null), new PdfFormListBoxUpdate("list", [])], cancellationToken: token);
        var cleared = Form(builder);
        foreach (var form in new[] { cleared, await Read(await Save(builder, asynchronous), asynchronous) })
        {
            var text = Field<PdfTextFieldInfo>(form, "text"); Assert.Null(text.Value); Assert.Equal("Reset", text.DefaultValue);
            var check = Field<PdfCheckBoxFieldInfo>(form, "check"); Assert.Null(check.Value); Assert.Equal("Yes", check.DefaultValue);
            Assert.Equal("Off", Assert.Single(check.Widgets).AppearanceState);
            var combo = Field<PdfComboBoxFieldInfo>(form, "combo"); Assert.Null(combo.Value); Assert.Equal("Beta", combo.DefaultValue);
            var list = Field<PdfListBoxFieldInfo>(form, "list"); Assert.Null(list.Value); Assert.Empty(list.SelectedIndexes);
            Assert.Equal(new[] { "Beta" }, list.DefaultValue); Assert.Equal(new[] { 1 }, list.DefaultSelectedIndexes); Assert.Equal(1, list.TopIndex);
        }
        builder.FillForm([new PdfFormCheckBoxUpdate("check", "Off")], cancellationToken: token);
        Assert.Equal("Off", Field<PdfCheckBoxFieldInfo>(Form(builder), "check").Value);
        Assert.Null(Field<PdfCheckBoxFieldInfo>(cleared, "check").Value);
    }

    [Theory]
    [InlineData("unknown")]
    [InlineData("duplicate")]
    [InlineData("kind")]
    [InlineData("check")]
    [InlineData("radio")]
    [InlineData("combo-export")]
    [InlineData("list-order")]
    [InlineData("list-duplicate")]
    [InlineData("list-range")]
    [InlineData("top-index")]
    [InlineData("max-length")]
    [InlineData("newline")]
    public async Task InvalidMultiFieldUpdatesLeaveValuesArtworkAndResourcesUnchanged(string invalid)
    {
        var token = TestContext.Current.CancellationToken;
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(612, 792));
        var font = Font(builder);
        PdfFormChoiceOption[] choices = [new("a-id", "Alpha"), new("b-id", "Beta")];
        builder.SetForm(new([
            new PdfTextFieldDefinition("text", new(font)) { Value = "Before", DefaultValue = "Reset", MaximumLength = 20, Widgets = [Widget()] },
            new PdfCheckBoxFieldDefinition("check", [new(Widget(), "Yes")]),
            new PdfRadioFieldDefinition("radio", [new(Widget(), "First"), new(Widget(), "Second")]) { Value = "First" },
            new PdfComboBoxFieldDefinition("combo", choices, new(font)) { Value = "Alpha" },
            new PdfListBoxFieldDefinition("list", choices, new(font)) { SelectedIndexes = [0], MultiSelect = true }
        ]), token);
        builder.RegenerateFormAppearances(cancellationToken: token);
        var snapshot = Form(builder); var before = await Save(builder, false);
        PdfFormFieldUpdate bad = invalid switch
        {
            "unknown" => new PdfFormTextUpdate("Text", "Bad"),
            "duplicate" => new PdfFormTextUpdate("text", "Duplicate"),
            "kind" => new PdfFormCheckBoxUpdate("text", "Yes"),
            "check" => new PdfFormCheckBoxUpdate("check", "Missing"),
            "radio" => new PdfFormRadioUpdate("radio", 2),
            "combo-export" => new PdfFormComboBoxUpdate("combo", "b-id"),
            "list-order" => new PdfFormListBoxUpdate("list", [1, 0]),
            "list-duplicate" => new PdfFormListBoxUpdate("list", [0, 0]),
            "list-range" => new PdfFormListBoxUpdate("list", [2]),
            "top-index" => new PdfFormListBoxUpdate("list", [0], 2),
            "max-length" => new PdfFormTextUpdate("text", new string('A', 21)),
            _ => new PdfFormTextUpdate("text", "Two\nlines")
        };
        PdfFormFieldUpdate first = invalid is "max-length" or "newline"
            ? new PdfFormCheckBoxUpdate("check", "Yes") : new PdfFormTextUpdate("text", "Staged");
        var error = Assert.ThrowsAny<ArgumentException>(() => builder.FillForm([first, bad], cancellationToken: token));
        Assert.Equal("updates", error.ParamName);
        Assert.Equal(before, await Save(builder, true));
        Assert.Equal("Before", Field<PdfTextFieldInfo>(Form(builder), "text").Value);
        Assert.Equal("Before", Field<PdfTextFieldInfo>(snapshot, "text").Value);
        Assert.Equal("Off", Field<PdfCheckBoxFieldInfo>(snapshot, "check").Value);
        builder.FillForm([new PdfFormTextUpdate("text", "Recovered")], cancellationToken: token);
        Assert.Equal("Recovered", Field<PdfTextFieldInfo>(await Read(await Save(builder, true), true), "text").Value);
    }

    internal static PdfFont Font(PdfDocumentBuilder builder)
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        return builder.EmbedTrueTypeFont(input, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, TestContext.Current.CancellationToken);
    }
    private static PdfFormWidgetDefinition Widget(int page = 0) => new(page, new(30, 600, 400, 720));
    private static PdfFormWidgetDefinition[] Widgets() => [Widget(), Widget(1)];
    private static PdfForm Form(PdfDocumentBuilder builder) => Assert.IsType<PdfForm>(builder.GetForm(TestContext.Current.CancellationToken));
    private static T Field<T>(PdfForm form, string name) where T : PdfFormFieldInfo => Assert.IsType<T>(Assert.Single(form.Fields, f => f.FullName == name));
    internal static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream();
        var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
        if (asynchronous) await builder.SaveAsync(output, options, TestContext.Current.CancellationToken);
        else builder.Save(output, options, TestContext.Current.CancellationToken);
        return output.ToArray();
    }
    internal static async Task<PdfForm> Read(byte[] pdf, bool asynchronous)
    {
        using var input = new MemoryStream(pdf, writable: false);
        // Match the existing bounded form sample profile; defaults remain unchanged.
        var options = new PdfOpenOptions { MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000 };
        await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, options, TestContext.Current.CancellationToken)
            : PdfDocument.Open(input, options, TestContext.Current.CancellationToken);
        return Assert.IsType<PdfForm>(asynchronous ? await reader.GetFormAsync(TestContext.Current.CancellationToken)
            : reader.GetForm(TestContext.Current.CancellationToken));
    }
    private static void AssertFilled(PdfForm form)
    {
        var text = Field<PdfTextFieldInfo>(form, "name"); Assert.Equal("After update", text.Value); Assert.Equal("Reset name", text.DefaultValue);
        Assert.Equal(80, text.MaximumLength); Assert.Equal(new[] { 0, 1 }, text.Widgets.Select(w => w.PageIndex));
        var check = Field<PdfCheckBoxFieldInfo>(form, "check"); Assert.Equal("Yes", check.Value); Assert.Equal("Yes", check.DefaultValue);
        Assert.Equal(new[] { "Yes", "Yes" }, check.Widgets.Select(w => w.AppearanceState));
        var radio = Field<PdfRadioFieldInfo>(form, "radio"); Assert.Equal("Second", radio.Value); Assert.Equal("First", radio.DefaultValue);
        Assert.Equal(new[] { "Off", "Second" }, radio.Widgets.Select(w => w.AppearanceState));
        var combo = Field<PdfComboBoxFieldInfo>(form, "combo"); Assert.Equal("Beta", combo.Value); Assert.Equal("Gamma", combo.DefaultValue);
        Assert.Equal(new[] { "a-id", "b-id", "c-id" }, combo.Options.Select(o => o.ExportValue));
        var list = Field<PdfListBoxFieldInfo>(form, "list"); Assert.Equal(new[] { "Alpha", "Beta" }, list.Value);
        Assert.Equal(new[] { 0, 1 }, list.SelectedIndexes); Assert.Equal(new[] { "Gamma" }, list.DefaultValue);
        Assert.Equal(new[] { 2 }, list.DefaultSelectedIndexes); Assert.Equal(1, list.TopIndex);
        foreach (var name in new[] { "name", "check", "radio", "combo", "list" })
            Assert.All(Assert.Single(form.Fields, f => f.FullName == name).Widgets, w => Assert.True(w.HasNormalAppearance));
    }
}
