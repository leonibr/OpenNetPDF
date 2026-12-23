using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class R2FormAssemblyDemoTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SevenKindImportsKeepIndependentPrefixesAndMapRepeatedWidgetsThroughPageEdits(bool asynchronous)
    {
        using var report = await Request("Report", "recipe=all-types", asynchronous);
        var journey = report.RootElement.GetProperty("journey");
        foreach (var form in new[] { journey.GetProperty("final").GetProperty("form"), report.RootElement.GetProperty("rewritten").GetProperty("form") })
        {
            Assert.Equal(18, form.GetProperty("fields").GetArrayLength());
            Assert.Equal(7, form.GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("kind").GetString()).Distinct().Count());
            AssertText(Field(form, "first.profile"), "Ashley", "Initial");
            AssertText(Field(form, "second.profile"), "Ashley", "Initial");
            AssertPages(Field(form, "first.profile"), 3);
            AssertPages(Field(form, "second.profile"), 2);
            AssertPages(Field(form, "first.combo"), 1, 4);
            AssertPages(Field(form, "second.combo"), 0);
            AssertPages(Field(form, "first.radio"), 3, 3);
            AssertPages(Field(form, "second.radio"), 2, 2);
            foreach (string prefix in new[] { "first", "second" })
            {
                var radio = Field(form, prefix + ".radio");
                Assert.Equal("0", radio.GetProperty("values").GetProperty("value").GetString());
                Assert.Equal("1", radio.GetProperty("values").GetProperty("defaultValue").GetString());
                Assert.Equal(new[] { "first-export", "second-export" }, radio.GetProperty("widgets").EnumerateArray().Select(w => w.GetProperty("exportValue").GetString()));
                AssertPages(Field(form, prefix + ".widgetless"));
                AssertText(Field(form, prefix + ".widgetless"), null, "Default without current value");
                Assert.Equal("Blue", Field(form, prefix + ".combo").GetProperty("values").GetProperty("value").GetString());
                Assert.Equal(new[] { 0, 2 }, Field(form, prefix + ".list").GetProperty("values").GetProperty("selectedIndexes").EnumerateArray().Select(v => v.GetInt32()));
            }
            var scaled = Field(form, "second.combo").GetProperty("widgets")[0].GetProperty("rectangle");
            AssertBox(scaled, 10, 10, 60, 20);
        }
        AssertBox(Field(journey.GetProperty("boxOnly").GetProperty("form"), "second.combo").GetProperty("widgets")[0].GetProperty("rectangle"), 20, 20, 120, 40);
        Assert.Equal(5, report.RootElement.GetProperty("rewritten").GetProperty("pages").GetArrayLength());
        Assert.True(report.RootElement.GetProperty("repeatedSaveBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LayeredImportsPreserveLogicalValuesAndRemoveOnlyDeletedPageWidgets(bool asynchronous)
    {
        using var report = await Request("Report", "recipe=layered-edits", asynchronous);
        foreach (var form in new[] { report.RootElement.GetProperty("journey").GetProperty("final").GetProperty("form"), report.RootElement.GetProperty("rewritten").GetProperty("form") })
        {
            Assert.Equal(10, form.GetProperty("fields").GetArrayLength());
            AssertText(Field(form, "first.shared"), "One logical value", "Shared reset");
            AssertText(Field(form, "second.shared"), "One logical value", "Shared reset");
            AssertPages(Field(form, "first.shared"), 3, 4, 5);
            AssertPages(Field(form, "second.shared"), 1);
            AssertPages(Field(form, "second.private"));
            AssertPages(Field(form, "second.rich"));
            AssertPrivate(Field(form, "first.private"));
            AssertPrivate(Field(form, "second.private"));
            Assert.Equal("Fixed rich metadata", Field(form, "first.rich").GetProperty("values").GetProperty("value").GetString());
        }
        Assert.Equal(6, report.RootElement.GetProperty("rewritten").GetProperty("pages").GetArrayLength());
        Assert.DoesNotContain("synthetic-private-only", report.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("widget-removal", false)]
    [InlineData("widget-removal", true)]
    [InlineData("widgetless-projection", false)]
    [InlineData("widgetless-projection", true)]
    public async Task RemovingWidgetsRetainsLogicalDataWhileBlankProjectionImportsOnlyOriginallyWidgetlessFields(string recipe, bool asynchronous)
    {
        using var report = await Request("Report", "recipe=" + recipe, asynchronous);
        foreach (var form in new[] { report.RootElement.GetProperty("journey").GetProperty("final").GetProperty("form"), report.RootElement.GetProperty("rewritten").GetProperty("form") })
        {
            Assert.Equal(recipe == "widget-removal" ? 5 : 1, form.GetProperty("fields").GetArrayLength());
            Assert.All(form.GetProperty("fields").EnumerateArray(), f => Assert.Empty(f.GetProperty("widgets").EnumerateArray()));
            AssertText(Field(form, "first.widgetless"), "Retained nonvisual data", "Nonvisual reset");
            if (recipe == "widget-removal") AssertText(Field(form, "first.shared"), "One logical value", "Shared reset");
        }
        Assert.Equal(1, report.RootElement.GetProperty("rewritten").GetProperty("pages").GetArrayLength());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitReplacementThenRemovalPreservesIndependentLinks(bool asynchronous)
    {
        using var report = await Request("Report", "recipe=replace-remove", asynchronous);
        var journey = report.RootElement.GetProperty("journey");
        var replacement = Assert.Single(journey.GetProperty("replaced").GetProperty("form").GetProperty("fields").EnumerateArray());
        Assert.Equal("replacement", replacement.GetProperty("fullName").GetString());
        AssertText(replacement, "Explicit whole-form replacement", null);
        Assert.Equal(JsonValueKind.Null, journey.GetProperty("removed").GetProperty("form").ValueKind);
        Assert.Equal(JsonValueKind.Null, report.RootElement.GetProperty("rewritten").GetProperty("form").ValueKind);
        foreach (var stage in new[] { journey.GetProperty("imported"), journey.GetProperty("replaced"), journey.GetProperty("removed"), report.RootElement.GetProperty("rewritten") })
            Assert.Equal(1, stage.GetProperty("navigation").GetProperty("links").EnumerateArray().Sum(p => p.GetProperty("links").GetArrayLength()));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypedRevisionKeepsRedactedFormDataAndUpdatesOnlyRequestedPageAndInfo(bool asynchronous)
    {
        using var report = await Request("Report", "recipe=private-revision", asynchronous);
        var revised = report.RootElement.GetProperty("afterRevision");
        Assert.Equal(2, revised.GetProperty("pages").GetArrayLength());
        Assert.Equal(180, revised.GetProperty("pages")[0].GetProperty("rotation").GetInt32());
        Assert.Equal("Form lifecycle after typed revision", revised.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal("AM", revised.GetProperty("info").GetProperty("author").GetString());
        AssertText(Field(revised.GetProperty("form"), "first.shared"), "One logical value", "Shared reset");
        AssertPrivate(Field(revised.GetProperty("form"), "first.private"));
        Assert.DoesNotContain("synthetic-private-only", report.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-reset-only", report.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("partial-field", false)]
    [InlineData("partial-field", true)]
    [InlineData("collision", true)]
    [InlineData("scale-nozoom", true)]
    [InlineData("remove-ordinal", true)]
    [InlineData("repeat-ordinal", false)]
    [InlineData("repeat-ordinal", true)]
    [InlineData("widgets-cap", true)]
    [InlineData("revision-widget-removal", false)]
    [InlineData("revision-widget-removal", true)]
    public async Task RefusalsHaveNarrowDiagnosticsAndPreservePublishedMetadata(string control, bool asynchronous)
    {
        using var report = await Request("Control", "control=" + control, asynchronous, HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement;
        Assert.True(root.GetProperty("refused").GetBoolean());
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
        var diagnostic = root.GetProperty("diagnostic");
        if (control == "collision") Assert.Equal("InvalidOperationException", diagnostic.GetProperty("exception").GetString());
        else
        {
            Assert.Equal(control == "widgets-cap" ? "ResourceLimitExceeded" : "UnsupportedFeature", diagnostic.GetProperty("code").GetString());
            Assert.Equal(control == "widgets-cap" ? "PDF-080" : control == "revision-widget-removal" ? "PDF-004" : "PDF-041", diagnostic.GetProperty("featureId").GetString());
            Assert.Equal(control switch { "scale-nozoom" => "ResizePage", "remove-ordinal" => "RemovePage", "revision-widget-removal" => asynchronous ? "SaveRevisionAsync" : "SaveRevision", _ => asynchronous ? "ImportPagesAsync" : "ImportPages" }, diagnostic.GetProperty("operation").GetString());
            if (control == "widgets-cap") Assert.Equal("MaxFormWidgets", diagnostic.GetProperty("limitName").GetString());
        }
        if (control == "revision-widget-removal") Assert.Equal(0, root.GetProperty("outputBytes").GetInt64());
    }

    private static JsonElement Field(JsonElement form, string name) => Assert.Single(form.GetProperty("fields").EnumerateArray(), f => f.GetProperty("fullName").GetString() == name);
    private static void AssertText(JsonElement field, string? current, string? reset)
    {
        Assert.Equal(current, field.GetProperty("values").GetProperty("value").GetString());
        Assert.Equal(reset, field.GetProperty("values").GetProperty("defaultValue").GetString());
    }
    private static void AssertPages(JsonElement field, params int[] pages) => Assert.Equal(pages, field.GetProperty("widgets").EnumerateArray().Select(w => w.GetProperty("pageIndex").GetInt32()).Order());
    private static void AssertPrivate(JsonElement field)
    {
        var values = field.GetProperty("values");
        Assert.Equal(JsonValueKind.Null, values.GetProperty("value").ValueKind);
        Assert.Equal(JsonValueKind.Null, values.GetProperty("defaultValue").ValueKind);
        Assert.Equal(JsonValueKind.Null, values.GetProperty("richText").ValueKind);
        Assert.True(values.GetProperty("valueRedacted").GetBoolean());
        Assert.True(values.GetProperty("defaultValueRedacted").GetBoolean());
        Assert.True(values.GetProperty("richTextRedacted").GetBoolean());
    }
    private static void AssertBox(JsonElement box, double left, double bottom, double right, double top)
    {
        Assert.Equal(left, box.GetProperty("left").GetDouble()); Assert.Equal(bottom, box.GetProperty("bottom").GetDouble());
        Assert.Equal(right, box.GetProperty("right").GetDouble()); Assert.Equal(top, box.GetProperty("top").GetDouble());
    }
    private static async Task<JsonDocument> Request(string handler, string query, bool asynchronous, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/forms/assembly?handler={handler}&{query}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, $"{query}: {response.StatusCode}: {body}");
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        return JsonDocument.Parse(body);
    }
}
