using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2FormAppearanceDemoTests
{
    [Theory]
    [InlineData("/forms/fill", "text", false)]
    [InlineData("/forms/fill", "text", true)]
    [InlineData("/forms/appearances", "aligned", true)]
    [InlineData("/forms/appearances", "native-tx", false)]
    [InlineData("/forms/appearances", "native-tx", true)]
    [InlineData("/forms/appearances", "native-redesign", true)]
    [InlineData("/forms/appearances", "native-offset", true)]
    [InlineData("/forms/appearances", "native-reflected", true)]
    [InlineData("/forms/appearances", "native-rotated", true)]
    [InlineData("/forms/appearances", "native-group-layer", true)]
    [InlineData("/forms/appearances", "cff", false)]
    [InlineData("/forms/appearances", "cff", true)]
    [InlineData("/forms/appearances", "native-cff", true)]
    [InlineData("/forms/fill", "widgetless", true)]
    [InlineData("/forms/appearances", "regenerate", false)]
    [InlineData("/forms/appearances", "regenerate", true)]
    public async Task PlainTextAndNativeJourneysRetainDefaultsAndUpdateEveryWidget(
        string path, string recipe, bool asynchronous)
    {
        using var report = await Report(path, "Report", recipe, asynchronous);
        var root = report.RootElement;
        string reset = recipe is "native-offset" or "native-reflected" or "native-rotated" or "native-group-layer" or "native-cff"
            ? "Reset" : "Independent reset";
        AssertText(Field(root, "before"), "profile.name", "Before", reset);
        foreach (string stage in new[] { "after", "roundtrip" })
        {
            var field = Field(root, stage);
            AssertText(field, "profile.name", recipe == "regenerate" ? "Before" : "After update", reset);
            AssertWidgets(field, recipe == "widgetless" ? 0 : 2);
        }
        Assert.True(root.GetProperty("repeatedSaveBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData("checkbox", "Yes", "Off", "Yes", "Yes", false)]
    [InlineData("checkbox", "Yes", "Off", "Yes", "Yes", true)]
    [InlineData("checkbox-null", null, "Off", "Off", "Off", true)]
    [InlineData("checkbox-off", "Off", "Off", "Off", "Off", true)]
    [InlineData("radio", "Other", "Off", "Off", "Other", false)]
    [InlineData("radio", "Other", "Off", "Off", "Other", true)]
    [InlineData("ordinalexports", "1", "Off", "Off", "1", true)]
    [InlineData("unison", "Yes", "Yes", "Yes", "Yes", true)]
    [InlineData("notoggle", "Other", "Yes", "Off", "Other", true)]
    [InlineData("native-reuse", "Other", "Off", "Off", "Other", true)]
    public async Task ButtonJourneysDistinguishNullOffOrdinalsAndUnison(
        string recipe, string? value, string reset, string firstState, string secondState, bool asynchronous)
    {
        using var report = await Report("/forms/fill", "ButtonReport", recipe, asynchronous);
        foreach (string stage in new[] { "after", "roundtrip" })
        {
            var field = Field(report.RootElement, stage);
            Assert.Equal("selection", field.GetProperty("fullName").GetString());
            Assert.Equal(value, field.GetProperty("values").GetProperty("value").GetString());
            Assert.Equal(reset, field.GetProperty("values").GetProperty("defaultValue").GetString());
            AssertWidgets(field, 2);
            Assert.Equal(new[] { firstState, secondState }, field.GetProperty("widgets").EnumerateArray()
                .Select(widget => widget.GetProperty("appearanceState").GetString()));
            if (recipe == "ordinalexports")
                Assert.Equal(new[] { "First export", "Second export" }, field.GetProperty("widgets").EnumerateArray()
                    .Select(widget => widget.GetProperty("exportValue").GetString()));
        }
    }

    [Theory]
    [InlineData("combo", false)]
    [InlineData("combo", true)]
    [InlineData("editable", true)]
    [InlineData("single-list", true)]
    [InlineData("multiselect", false)]
    [InlineData("multiselect", true)]
    [InlineData("scrolled", true)]
    [InlineData("duplicate-indices", true)]
    [InlineData("japanese", true)]
    [InlineData("arabic-fallback", true)]
    [InlineData("widgetless", true)]
    [InlineData("empty", true)]
    [InlineData("regenerate", true)]
    public async Task ChoiceJourneysUseDisplayValuesAndExplicitIndicesAcrossBothSaves(string recipe, bool asynchronous)
    {
        using var report = await Report("/forms/appearances", "ChoiceReport", recipe, asynchronous);
        foreach (string stage in new[] { "after", "reopened", "repeatedReopened" })
        {
            var field = Field(report.RootElement, stage);
            var values = field.GetProperty("values");
            AssertWidgets(field, recipe == "widgetless" ? 0 : 2);
            if (recipe is "combo" or "editable")
            {
                Assert.Equal("choices.combo", field.GetProperty("fullName").GetString());
                Assert.Equal(recipe == "combo" ? "Gamma" : "Custom stored text", values.GetProperty("value").GetString());
                Assert.Equal("Alpha", values.GetProperty("defaultValue").GetString());
                Assert.Equal("alpha-id", values.GetProperty("options")[0].GetProperty("exportValue").GetString());
                continue;
            }
            Assert.Equal("choices.list", field.GetProperty("fullName").GetString());
            int[] selected = recipe switch
            {
                "multiselect" => [1, 3], "scrolled" => [0, 3, 7], "duplicate-indices" => [1, 2],
                "empty" => [], "regenerate" => [0], _ => [1]
            };
            string[] current = recipe switch
            {
                "multiselect" => ["Beta", "Delta"], "scrolled" => ["Alpha", "Delta", "Theta"],
                "duplicate-indices" => ["Same", "Later"], "empty" => [], "regenerate" => ["Alpha"],
                "japanese" => ["日本語日本語"], "arabic-fallback" => ["للّه للّه"], _ => ["Beta"]
            };
            string[] defaults = recipe switch
            {
                "duplicate-indices" => ["Same"], "empty" => [], "japanese" => ["日本語日本語"],
                "arabic-fallback" => ["للّه للّه"], _ => ["Beta"]
            };
            Assert.Equal(selected, values.GetProperty("selectedIndexes").EnumerateArray().Select(index => index.GetInt32()));
            if (recipe == "empty")
            {
                Assert.Equal(JsonValueKind.Null, values.GetProperty("value").ValueKind);
                Assert.Equal(JsonValueKind.Null, values.GetProperty("defaultValue").ValueKind);
            }
            else
            {
                Assert.Equal(current, values.GetProperty("value").EnumerateArray().Select(value => value.GetString()));
                Assert.Equal(defaults, values.GetProperty("defaultValue").EnumerateArray().Select(value => value.GetString()));
            }
            int[] defaultIndexes = recipe == "empty" || recipe == "duplicate-indices" && stage != "after" ? [] : [1];
            Assert.Equal(defaultIndexes, values.GetProperty("defaultSelectedIndexes").EnumerateArray().Select(index => index.GetInt32()));
            Assert.Equal(recipe == "scrolled" ? 2 : recipe == "duplicate-indices" ? 1 : 0, values.GetProperty("topIndex").GetInt32());
        }
    }

    [Theory]
    [InlineData("rich-bold", "Normal bold", false)]
    [InlineData("rich-bold", "Normal bold", true)]
    [InlineData("rich-italic", "Normal slanted", true)]
    [InlineData("rich-decoration", "Underlined struck", true)]
    [InlineData("rich-baseline", "Baseupdown\nNext line", true)]
    [InlineData("native-rich-redesign", "Rich replacement", true)]
    public async Task RichJourneysKeepLiteralPlainProjectionAndInertMarkup(string recipe, string value, bool asynchronous)
    {
        using var report = await Report("/forms/appearances", "RichReport", recipe, asynchronous);
        foreach (string stage in new[] { "before", "after", "roundtrip" })
        {
            var field = Field(report.RootElement, stage);
            AssertText(field, "target", value, "Independent reset");
            var rich = field.GetProperty("values").GetProperty("richText");
            Assert.Equal("font:normal normal 12pt Demo;color:#102030", rich.GetProperty("defaultStyle").GetString());
            Assert.Contains("<body xmlns=", rich.GetProperty("xml").GetString(), StringComparison.Ordinal);
            if (stage != "before") AssertWidgets(field, 2);
        }
    }

    [Theory]
    [InlineData("push-captions", false)]
    [InlineData("push-captions", true)]
    [InlineData("unsigned-visible", false)]
    [InlineData("unsigned-visible", true)]
    [InlineData("unsigned-zero", true)]
    [InlineData("unsigned-widgetless", true)]
    public async Task InertPushAndUnsignedJourneysGenerateArtworkWithoutIntroducingValues(string recipe, bool asynchronous)
    {
        using var report = await Report("/forms/appearances", "RichReport", recipe, asynchronous);
        foreach (string stage in new[] { "after", "roundtrip" })
        {
            var field = Field(report.RootElement, stage);
            Assert.Equal("target", field.GetProperty("fullName").GetString());
            Assert.Equal(JsonValueKind.Null, field.GetProperty("values").ValueKind);
            Assert.Equal(recipe == "push-captions" ? "PdfPushButtonFieldInfo" : "PdfUnsignedSignatureFieldInfo", field.GetProperty("kind").GetString());
            AssertWidgets(field, recipe == "unsigned-widgetless" ? 0 : recipe == "unsigned-zero" ? 1 : 2);
            if (recipe == "push-captions")
            {
                var widget = field.GetProperty("widgets")[0];
                Assert.Equal("Normal", widget.GetProperty("caption").GetString());
                Assert.Equal("Rollover", widget.GetProperty("rolloverCaption").GetString());
                Assert.Equal("Pressed", widget.GetProperty("downCaption").GetString());
            }
        }
    }

    [Theory]
    [InlineData("multiline", "Row one\nWords wrap over several rows.", false)]
    [InlineData("multiline", "Row one\nWords wrap over several rows.", true)]
    [InlineData("comb", "FORM", true)]
    [InlineData("auto-size", "Largest bounded text", true)]
    [InlineData("arabic", "للّه", true)]
    [InlineData("japanese", "日本語", true)]
    [InlineData("chinese", "简体中文", true)]
    [InlineData("korean", "한국어 한국어", true)]
    [InlineData("file-select", "example-only.txt", true)]
    public async Task ExplicitLayoutAndInternationalFontsPreserveLogicalText(string recipe, string value, bool asynchronous)
    {
        using var report = await Report("/forms/fill", "LayoutReport", recipe, asynchronous);
        AssertText(Field(report.RootElement, "before"), "profile.layout", "Before", "Reset");
        foreach (string stage in new[] { "after", "roundtrip" })
        {
            var field = Field(report.RootElement, stage);
            AssertText(field, "profile.layout", value, "Reset");
            AssertWidgets(field, 2);
        }
    }

    [Theory]
    [InlineData("rv-style-null", "password-rich", true, false)]
    [InlineData("rv-style-null", "password-rich", true, true)]
    [InlineData("rv-style-empty", "password-rich", true, true)]
    [InlineData("style-null", "password-style-only", true, true)]
    [InlineData("empty-style-null", "password-empty-style", true, true)]
    [InlineData("no-rich-null", "password-no-rich-data", false, true)]
    public async Task NativePasswordClearingAndRegenerationKeepSnapshotsRedacted(
        string recipe, string name, bool richPresence, bool asynchronous)
    {
        using var report = await Report("/forms/fill", "PasswordReport", recipe, asynchronous);
        string body = report.RootElement.GetRawText();
        Assert.DoesNotContain("synthetic-only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-reset", body, StringComparison.Ordinal);
        foreach (string stage in new[] { "after", "regenerated", "reopened" })
        {
            var field = Assert.Single(report.RootElement.GetProperty(stage).GetProperty("fields").EnumerateArray(),
                field => field.GetProperty("fullName").GetString() == name);
            var values = field.GetProperty("values");
            Assert.Equal(JsonValueKind.Null, values.GetProperty("value").ValueKind);
            Assert.Equal(JsonValueKind.Null, values.GetProperty("defaultValue").ValueKind);
            Assert.Equal(JsonValueKind.Null, values.GetProperty("richText").ValueKind);
            Assert.False(values.GetProperty("valueRedacted").GetBoolean());
            Assert.Equal(name == "password-rich", values.GetProperty("defaultValueRedacted").GetBoolean());
            Assert.Equal(richPresence, values.GetProperty("richTextRedacted").GetBoolean());
            var widget = Assert.Single(field.GetProperty("widgets").EnumerateArray());
            Assert.Equal(name == "password-rich" ? 0 : 1, widget.GetProperty("pageIndex").GetInt32());
            Assert.True(widget.GetProperty("hasNormalAppearance").GetBoolean());
        }
    }

    [Theory]
    [InlineData("Control", "overflow", false)]
    [InlineData("Control", "overflow", true)]
    [InlineData("Control", "unknown-field", true)]
    [InlineData("Control", "duplicate-update", true)]
    [InlineData("Control", "wrong-kind", true)]
    [InlineData("Control", "password-value", true)]
    [InlineData("Control", "native-ambiguous", true)]
    [InlineData("Control", "native-outside-text", true)]
    [InlineData("ButtonControl", "unknown-state", true)]
    [InlineData("ButtonControl", "export-as-state", true)]
    [InlineData("ButtonControl", "ordinal-range", true)]
    [InlineData("ButtonControl", "notoggle-clear", true)]
    [InlineData("ChoiceControl", "combo-export-value", true)]
    [InlineData("ChoiceControl", "combo-ambiguity", true)]
    [InlineData("ChoiceControl", "indices-unsorted", true)]
    [InlineData("ChoiceControl", "indices-duplicate", true)]
    [InlineData("ChoiceControl", "indices-range", true)]
    [InlineData("ChoiceControl", "single-many", true)]
    [InlineData("ChoiceControl", "top-index", true)]
    [InlineData("ChoiceControl", "native-ambiguous", true)]
    [InlineData("ChoiceControl", "newline-label", true)]
    [InlineData("ChoiceControl", "label-overflow", true)]
    [InlineData("RichControl", "inconsistent-projection", true)]
    [InlineData("RichControl", "missing-bold-italic", true)]
    [InlineData("RichControl", "family-mismatch", true)]
    [InlineData("RichControl", "rich-auto-size", true)]
    [InlineData("RichControl", "native-rich-preserve", true)]
    [InlineData("LayoutControl", "multiline-auto-size", true)]
    [InlineData("LayoutControl", "contextual-auto-size", true)]
    [InlineData("LayoutControl", "joining-comb", true)]
    [InlineData("LayoutControl", "fixed-overflow", true)]
    [InlineData("LayoutControl", "rounded-compound", true)]
    public async Task RefusalJourneysReportNarrowDiagnosticsAndLeaveDetachedMetadataUnchanged(
        string handler, string control, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"/forms/appearances?handler={handler}&control={control}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{handler}/{control}: {response.StatusCode}: {body}");
        AssertHeaders(response, HttpStatusCode.UnprocessableEntity);
        using var report = JsonDocument.Parse(body);
        var root = report.RootElement;
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
        var diagnostic = root.GetProperty("diagnostic");
        bool argument = handler == "ButtonControl"
            || handler == "Control" && control is "unknown-field" or "duplicate-update" or "wrong-kind" or "password-value"
            || handler == "ChoiceControl" && control is "combo-export-value" or "indices-unsorted" or "indices-duplicate" or "indices-range" or "single-many" or "top-index"
            || control == "inconsistent-projection";
        if (argument)
        {
            Assert.Equal("ArgumentException", diagnostic.GetProperty("exception").GetString());
            Assert.Equal("updates", diagnostic.GetProperty("paramName").GetString());
        }
        else
        {
            Assert.Equal("UnsupportedFeature", diagnostic.GetProperty("code").GetString());
            Assert.Equal("PDF-041", diagnostic.GetProperty("featureId").GetString());
            Assert.Equal(handler == "ChoiceControl" && control is "native-ambiguous" or "newline-label" or "label-overflow"
                ? "RegenerateFormAppearances" : "FillForm", diagnostic.GetProperty("operation").GetString());
        }
        Assert.DoesNotContain("fixed-refused-example", root.GetRawText(), StringComparison.Ordinal);
    }

    private static async Task<JsonDocument> Report(string path, string handler, string recipe, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"{path}?handler={handler}&recipe={recipe}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{handler}/{recipe}: {response.StatusCode}: {body}");
        AssertHeaders(response, HttpStatusCode.OK);
        return JsonDocument.Parse(body);
    }

    private static JsonElement Field(JsonElement report, string stage) =>
        Assert.Single(report.GetProperty(stage).GetProperty("fields").EnumerateArray());

    private static void AssertText(JsonElement field, string name, string value, string reset)
    {
        Assert.Equal("PdfTextFieldInfo", field.GetProperty("kind").GetString());
        Assert.Equal(name, field.GetProperty("fullName").GetString());
        Assert.Equal(value, field.GetProperty("values").GetProperty("value").GetString());
        Assert.Equal(reset, field.GetProperty("values").GetProperty("defaultValue").GetString());
    }

    private static void AssertWidgets(JsonElement field, int count)
    {
        var widgets = field.GetProperty("widgets").EnumerateArray().ToArray();
        Assert.Equal(count, widgets.Length);
        for (int index = 0; index < widgets.Length; index++)
        {
            Assert.Equal(index, widgets[index].GetProperty("pageIndex").GetInt32());
            Assert.True(widgets[index].GetProperty("hasNormalAppearance").GetBoolean());
        }
    }

    private static void AssertHeaders(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
