using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class R2FormInventoryDemoTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeInheritedValuesAndWidgetOwnershipAreReportedAfterSourceClosure(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"/forms/inspect?handler=Report&recipe=inheritance&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        AssertResponse(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        foreach (var name in new[] { "first", "repeated" })
        {
            var form = json.RootElement.GetProperty(name);
            var field = Assert.Single(form.GetProperty("fields").EnumerateArray());
            Assert.Equal("parent.child", field.GetProperty("fullName").GetString());
            Assert.Equal("PdfTextFieldInfo", field.GetProperty("kind").GetString());
            var values = field.GetProperty("values");
            Assert.Equal("Inherited value", values.GetProperty("value").GetString());
            Assert.Equal("Inherited default", values.GetProperty("defaultValue").GetString());
            Assert.Equal(80, values.GetProperty("maximumLength").GetInt32());
            Assert.Equal(2, values.GetProperty("quadding").GetInt32());
            Assert.Equal(4096, field.GetProperty("flags").GetInt32());
            var widget = Assert.Single(field.GetProperty("widgets").EnumerateArray());
            Assert.Equal(1, widget.GetProperty("pageIndex").GetInt32());
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativePasswordRichDataAndStylesAreRedactedIndependentlyOfValues(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"/forms/inspect?handler=Report&recipe=password-rich&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        AssertResponse(response);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("synthetic-only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-reset", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        foreach (var name in new[] { "first", "repeated" })
        {
            var fields = json.RootElement.GetProperty(name).GetProperty("fields").EnumerateArray()
                .ToDictionary(field => field.GetProperty("fullName").GetString()!);
            Assert.Equal(4, fields.Count);
            foreach (var (fieldName, field) in fields)
            {
                var values = field.GetProperty("values");
                Assert.Equal(JsonValueKind.Null, values.GetProperty("value").ValueKind);
                Assert.Equal(JsonValueKind.Null, values.GetProperty("defaultValue").ValueKind);
                Assert.Equal(JsonValueKind.Null, values.GetProperty("richText").ValueKind);
                Assert.Equal(fieldName == "password-rich", values.GetProperty("valueRedacted").GetBoolean());
                Assert.Equal(fieldName == "password-rich", values.GetProperty("defaultValueRedacted").GetBoolean());
                Assert.Equal(fieldName != "password-no-rich-data", values.GetProperty("richTextRedacted").GetBoolean());
            }
        }
    }

    [Theory]
    [InlineData("all-types", false)]
    [InlineData("all-types", true)]
    [InlineData("unnamed", false)]
    [InlineData("unnamed", true)]
    [InlineData("unnamed-buttons", false)]
    [InlineData("unnamed-buttons", true)]
    [InlineData("rich-text", false)]
    [InlineData("rich-text", true)]
    public async Task NativeFieldKindsAndUnnamedRepresentationsRetainLiteralValues(string recipe, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"/forms/inspect?handler=Report&recipe={recipe}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        AssertResponse(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        var fields = json.RootElement.GetProperty("first").GetProperty("fields").EnumerateArray().ToArray();
        if (recipe == "all-types")
        {
            Assert.Equal(9, fields.Length);
            Assert.Equal(7, fields.Select(field => field.GetProperty("kind").GetString()).Distinct().Count());
            var widgetless = Assert.Single(fields, field => field.GetProperty("fullName").GetString() == "widgetless");
            Assert.Empty(widgetless.GetProperty("widgets").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, widgetless.GetProperty("values").GetProperty("value").ValueKind);
            Assert.Equal("Default without current value", widgetless.GetProperty("values").GetProperty("defaultValue").GetString());
        }
        else
        {
            var field = Assert.Single(fields);
            var values = field.GetProperty("values");
            if (recipe == "rich-text")
            {
                Assert.Equal("rich", field.GetProperty("fullName").GetString());
                Assert.Equal("Rich text metadata", values.GetProperty("value").GetString());
                Assert.Contains("<b>Rich</b>", values.GetProperty("richText").GetProperty("xml").GetString(), StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(2, field.GetProperty("widgets").GetArrayLength());
                Assert.Equal(recipe == "unnamed" ? "shared" : "shared-radio", field.GetProperty("fullName").GetString());
                Assert.Equal(recipe == "unnamed" ? "One logical field" : "0", values.GetProperty("value").GetString());
                if (recipe == "unnamed-buttons") Assert.Equal("1", values.GetProperty("defaultValue").GetString());
            }
        }
    }

    [Theory]
    [InlineData("name", "MalformedInput", "PDF-041", null)]
    [InlineData("parent", "MalformedInput", "PDF-041", null)]
    [InlineData("page", "MalformedInput", "PDF-041", null)]
    [InlineData("cycle", "MalformedInput", "PDF-041", null)]
    [InlineData("action", "UnsupportedFeature", "PDF-041", null)]
    [InlineData("xfa", "UnsupportedFeature", "PDF-041", null)]
    [InlineData("signed", "UnsupportedFeature", "PDF-041", null)]
    [InlineData("lock", "UnsupportedFeature", "PDF-041", null)]
    [InlineData("unsafe-xml", "UnsupportedFeature", "PDF-041", null)]
    [InlineData("fields-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormFields")]
    [InlineData("widgets-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormWidgets")]
    [InlineData("depth-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormDepth")]
    [InlineData("options-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormOptions")]
    [InlineData("text-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormTextBytes")]
    [InlineData("appearance-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormAppearanceBytes")]
    [InlineData("nodes-cap", "ResourceLimitExceeded", "PDF-080", "MaxFormNodes")]
    public async Task NativeUnsafeInputAndQuotaControlsReturnOnlyTheExpectedDiagnostic(
        string control, string code, string feature, string? limit)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/forms/inspect?handler=Control&control={control}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.True(root.GetProperty("refused").GetBoolean());
        Assert.Equal(code, root.GetProperty("code").GetString());
        Assert.Equal(feature, root.GetProperty("featureId").GetString());
        Assert.Equal(limit, root.GetProperty("limitName").GetString());
    }

    private static void AssertResponse(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }
}
