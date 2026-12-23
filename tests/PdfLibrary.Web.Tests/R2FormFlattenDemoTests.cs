using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class R2FormFlattenDemoTests
{
    [Theory]
    [InlineData("remove", false)]
    [InlineData("remove", true)]
    [InlineData("retain", false)]
    [InlineData("retain", true)]
    [InlineData("selective", false)]
    [InlineData("selective", true)]
    [InlineData("existing-normal", false)]
    [InlineData("existing-normal", true)]
    [InlineData("rich-text", true)]
    [InlineData("unicode", true)]
    public async Task ExplicitRetentionChoicesSurviveTwoSavesAfterSourceAndBuilderClosure(string recipe, bool asynchronous)
    {
        using var report = await Request("Report", "recipe=" + recipe, asynchronous);
        var root = report.RootElement;
        var before = root.GetProperty("before");
        Assert.Equal(2, before.GetProperty("fields").GetArrayLength());
        AssertText(Field(before, "profile.name"), recipe == "unicode" ? "日本語" : "Visible text", "Independent reset");
        Assert.Equal(new[] { 0, 1 }, Field(before, "profile.name").GetProperty("widgets").EnumerateArray().Select(w => w.GetProperty("pageIndex").GetInt32()));
        var result = root.GetProperty("result");
        AssertNames(result, "flattenedFieldNames", recipe == "selective" ? ["profile.name"] : ["profile.name", "profile.remaining"]);
        AssertNames(result, "removedFieldNames", recipe == "retain" ? [] : recipe == "selective" ? ["profile.name"] : ["profile.name", "profile.remaining"]);
        AssertNames(result, "retainedFieldNames", recipe == "retain" ? ["profile.name", "profile.remaining"] : recipe == "selective" ? ["profile.remaining"] : []);
        Assert.Equal(recipe == "selective" ? 2 : 4, result.GetProperty("paintedWidgetCount").GetInt32());
        Assert.Equal(0, result.GetProperty("suppressedWidgetCount").GetInt32());
        Assert.Equal(recipe == "existing-normal", result.GetProperty("usedExistingNormal").GetBoolean());
        foreach (string stage in new[] { "after", "reopened", "repeatedReopened" })
        {
            var form = root.GetProperty(stage);
            if (recipe is not "retain" and not "selective") { Assert.Equal(JsonValueKind.Null, form.ValueKind); continue; }
            Assert.Equal(recipe == "retain" ? 2 : 1, form.GetProperty("fields").GetArrayLength());
            AssertText(Field(form, "profile.remaining"), "Retained value", "Retained default");
            if (recipe == "retain")
            {
                AssertText(Field(form, "profile.name"), "Visible text", "Independent reset");
                Assert.All(form.GetProperty("fields").EnumerateArray(), field => Assert.Empty(field.GetProperty("widgets").EnumerateArray()));
            }
            else Assert.Equal(2, Field(form, "profile.remaining").GetProperty("widgets").GetArrayLength());
        }
        Assert.True(root.GetProperty("repeatedSaveBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AllSevenKindsAreRemovedWithTheirDefaultsAfterPainting(bool asynchronous)
    {
        using var report = await Request("Report", "recipe=all-types", asynchronous);
        var root = report.RootElement;
        var fields = root.GetProperty("before").GetProperty("fields").EnumerateArray().ToArray();
        Assert.Equal(8, fields.Length);
        Assert.Equal(7, fields.Select(f => f.GetProperty("kind").GetString()).Distinct().Count());
        Assert.Equal(12, fields.Sum(f => f.GetProperty("widgets").GetArrayLength()));
        string[] names = ["profile.name", "profile.remaining", "controls.check", "controls.radio", "controls.push", "controls.combo", "controls.list", "controls.unsigned"];
        var result = root.GetProperty("result");
        AssertNames(result, "flattenedFieldNames", names);
        AssertNames(result, "removedFieldNames", names);
        AssertNames(result, "retainedFieldNames", []);
        Assert.Equal(11, result.GetProperty("paintedWidgetCount").GetInt32());
        Assert.Equal(1, result.GetProperty("suppressedWidgetCount").GetInt32());
        Assert.Equal("Yes", Field(root.GetProperty("before"), "controls.check").GetProperty("values").GetProperty("value").GetString());
        Assert.Equal("First", Field(root.GetProperty("before"), "controls.radio").GetProperty("values").GetProperty("value").GetString());
        Assert.Equal("Beta", Field(root.GetProperty("before"), "controls.combo").GetProperty("values").GetProperty("value").GetString());
        Assert.Equal(new[] { 0, 2 }, Field(root.GetProperty("before"), "controls.list").GetProperty("values").GetProperty("selectedIndexes").EnumerateArray().Select(v => v.GetInt32()));
        foreach (string stage in new[] { "after", "reopened", "repeatedReopened" }) Assert.Equal(JsonValueKind.Null, root.GetProperty(stage).ValueKind);
    }

    [Theory]
    [InlineData("screen", false)]
    [InlineData("screen", true)]
    [InlineData("print", false)]
    [InlineData("print", true)]
    public async Task ScreenAndPrintPoliciesReportSuppressedWidgetsWithoutDroppingLogicalSelections(string recipe, bool asynchronous)
    {
        using var report = await Request("Report", "recipe=" + recipe, asynchronous);
        var root = report.RootElement;
        Assert.Equal(4, root.GetProperty("before").GetProperty("fields").GetArrayLength());
        var result = root.GetProperty("result");
        AssertNames(result, "flattenedFieldNames", ["profile.name", "profile.remaining", "policy.screen", "policy.print"]);
        Assert.Equal(5, result.GetProperty("paintedWidgetCount").GetInt32());
        Assert.Equal(1, result.GetProperty("suppressedWidgetCount").GetInt32());
        AssertNames(result, "retainedFieldNames", []);
        foreach (string stage in new[] { "after", "reopened", "repeatedReopened" }) Assert.Equal(JsonValueKind.Null, root.GetProperty(stage).ValueKind);
    }

    [Theory]
    [InlineData("native-offset", false)]
    [InlineData("native-offset", true)]
    [InlineData("native-reflected", false)]
    [InlineData("native-reflected", true)]
    [InlineData("native-rotated", false)]
    [InlineData("native-rotated", true)]
    [InlineData("native-group-layer", false)]
    [InlineData("native-group-layer", true)]
    public async Task NativeNormalAppearancesRemainEligibleAfterTheirSourceCloses(string recipe, bool asynchronous)
    {
        using var report = await Request("Report", "recipe=" + recipe, asynchronous);
        var root = report.RootElement;
        var field = Assert.Single(root.GetProperty("before").GetProperty("fields").EnumerateArray());
        Assert.Equal("profile.name", field.GetProperty("fullName").GetString());
        AssertText(field, "Before", "Reset");
        Assert.All(field.GetProperty("widgets").EnumerateArray(), widget => Assert.True(widget.GetProperty("hasNormalAppearance").GetBoolean()));
        var result = root.GetProperty("result");
        Assert.True(result.GetProperty("usedExistingNormal").GetBoolean());
        Assert.Equal(2, result.GetProperty("paintedWidgetCount").GetInt32());
        Assert.Equal(0, result.GetProperty("suppressedWidgetCount").GetInt32());
        AssertNames(result, "removedFieldNames", ["profile.name"]);
        foreach (string stage in new[] { "after", "reopened", "repeatedReopened" }) Assert.Equal(JsonValueKind.Null, root.GetProperty(stage).ValueKind);
    }

    [Theory]
    [InlineData("lifecycle-authored-clear", false)]
    [InlineData("lifecycle-authored-clear", true)]
    [InlineData("lifecycle-authored-replace", false)]
    [InlineData("lifecycle-authored-replace", true)]
    [InlineData("lifecycle-imported-clear", false)]
    [InlineData("lifecycle-imported-clear", true)]
    [InlineData("lifecycle-imported-replace", false)]
    [InlineData("lifecycle-imported-replace", true)]
    [InlineData("lifecycle-subset-clear", false)]
    [InlineData("lifecycle-subset-clear", true)]
    [InlineData("lifecycle-subset-replace", false)]
    [InlineData("lifecycle-subset-replace", true)]
    [InlineData("lifecycle-imported-subset-clear", false)]
    [InlineData("lifecycle-imported-subset-clear", true)]
    [InlineData("lifecycle-remove-painted", false)]
    [InlineData("lifecycle-remove-painted", true)]
    public async Task PaintedAppearanceOwnershipSurvivesFormReplacementAndIndependentPageRemoval(string recipe, bool asynchronous)
    {
        using var report = await Request("Report", "recipe=" + recipe, asynchronous);
        var root = report.RootElement;
        bool replacement = recipe.EndsWith("replace", StringComparison.Ordinal);
        AssertText(Field(root.GetProperty("before"), "painted"), recipe.Contains("subset", StringComparison.Ordinal) ? "日本語" : "Surviving painted text", "Independent default");
        var flattened = root.GetProperty("flattened");
        AssertNames(flattened, "flattenedFieldNames", ["painted"]);
        Assert.Equal(1, flattened.GetProperty("paintedWidgetCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("afterFlatten").ValueKind);
        Assert.Equal(recipe == "lifecycle-remove-painted" ? 0 : 1, root.GetProperty("removedPageIndex").GetInt32());
        foreach (string stage in new[] { "afterSetForm", "afterRemoval", "reopened", "repeatedReopened" })
        {
            var form = root.GetProperty(stage);
            if (!replacement) { Assert.Equal(JsonValueKind.Null, form.ValueKind); continue; }
            var field = Assert.Single(form.GetProperty("fields").EnumerateArray());
            Assert.Equal("replacement", field.GetProperty("fullName").GetString());
            AssertText(field, "New widgetless data", null);
            Assert.Empty(field.GetProperty("widgets").EnumerateArray());
        }
        Assert.True(root.GetProperty("repeatedSaveBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData("unknown-field", false)]
    [InlineData("unknown-field", true)]
    [InlineData("duplicate-field", true)]
    [InlineData("nested-selection", true)]
    [InlineData("existing-with-style", true)]
    [InlineData("missing-normal", true)]
    [InlineData("button-placeholder", true)]
    [InlineData("nozoom", true)]
    [InlineData("norotate", true)]
    [InlineData("toggle-no-view", true)]
    [InlineData("annotation-order", false)]
    [InlineData("annotation-order", true)]
    public async Task UnsupportedSelectionsArtworkAndViewSemanticsRefuseWithoutChangingFormState(string control, bool asynchronous)
    {
        using var report = await Request("Control", "control=" + control, asynchronous, HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement;
        Assert.True(root.GetProperty("refused").GetBoolean());
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
        var diagnostic = root.GetProperty("diagnostic");
        if (control is "unknown-field" or "duplicate-field" or "nested-selection" or "existing-with-style")
        {
            Assert.Equal("ArgumentException", diagnostic.GetProperty("exception").GetString());
            Assert.Equal("options", diagnostic.GetProperty("paramName").GetString());
        }
        else
        {
            Assert.Equal("UnsupportedFeature", diagnostic.GetProperty("code").GetString());
            Assert.Equal("PDF-041", diagnostic.GetProperty("featureId").GetString());
            Assert.Equal("FlattenForm", diagnostic.GetProperty("operation").GetString());
        }
    }

    private static JsonElement Field(JsonElement form, string name) => Assert.Single(form.GetProperty("fields").EnumerateArray(), f => f.GetProperty("fullName").GetString() == name);
    private static void AssertText(JsonElement field, string? value, string? reset)
    {
        Assert.Equal(value, field.GetProperty("values").GetProperty("value").GetString());
        Assert.Equal(reset, field.GetProperty("values").GetProperty("defaultValue").GetString());
    }
    private static void AssertNames(JsonElement result, string property, string[] expected) => Assert.Equal(expected, result.GetProperty(property).EnumerateArray().Select(v => v.GetString()));
    private static async Task<JsonDocument> Request(string handler, string query, bool asynchronous, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/forms/flatten?handler={handler}&{query}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, $"{query}: {response.StatusCode}: {body}");
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        return JsonDocument.Parse(body);
    }
}
