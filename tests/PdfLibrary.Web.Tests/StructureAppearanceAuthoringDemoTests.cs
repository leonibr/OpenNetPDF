using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class StructureAppearanceAuthoringDemoTests
{
    [Fact]
    public async Task SharedAppearancePageReportsLinkListEditsBesideTaggedFormContent()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("generated-link-form-stream-edit", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/streams?handler=AppearanceReport&recipe=generated-link-form-stream-edit",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Implemented — verification deferred", root.GetProperty("status").GetString());
        foreach (string key in new[] { "before", "afterSameCount", "afterGrowth", "afterTrailingShrink", "reopened", "repeatedReopened", "imported", "reopenedImport" })
        {
            var marked = FindMcrs(root.GetProperty(key).GetProperty("structure")).ToArray();
            Assert.Single(marked.Where(item => item.GetProperty("scope").GetString() == "FormXObject"));
            Assert.Equal(2, marked.Count(item => item.GetProperty("scope").GetString() == "AnnotationAppearance"));
        }
        Assert.Equal("UnsupportedFeature", root.GetProperty("refusals").GetProperty("droppingAssociatedLink").GetString());
        Assert.Contains("unrelated tagged ordinary Form XObject MCR", root.GetProperty("note").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SharedAppearancePageReportsGeneratedNormalAppearanceBeforeAfterAndAfterReopen()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("generated-widget-normal", page, StringComparison.Ordinal);
        Assert.Contains("does not assess visual fidelity or accessibility", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/streams?handler=AppearanceReport&recipe=generated-widget-normal",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Implemented — verification deferred", root.GetProperty("status").GetString());
        foreach (string key in new[] { "before", "afterRegeneration", "reopened", "repeatedReopened" })
        {
            var structure = root.GetProperty(key).GetProperty("structure");
            var mcr = Assert.Single(FindMcrs(structure).Where(item =>
                item.GetProperty("scope").GetString() == "AnnotationAppearance"));
            Assert.Equal(0, mcr.GetProperty("markedContentId").GetInt32());
            Assert.Equal("Normal", mcr.GetProperty("appearanceKind").GetString());
            Assert.Equal(0, mcr.GetProperty("pageIndex").GetInt32());
            Assert.True(mcr.GetProperty("streamIndex").GetInt32() >= 0);
            Assert.Equal(0, mcr.GetProperty("annotationIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, mcr.GetProperty("appearanceStateNameBytes").ValueKind);
        }
        Assert.Contains("remaps the MCR", root.GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.Contains("PDF/UA", root.GetProperty("note").GetString(), StringComparison.Ordinal);
        Assert.Equal("InvalidOperationException", root.GetProperty("refusals")
            .GetProperty("duplicateAssociation").GetString());
    }

    private static IEnumerable<JsonElement> FindMcrs(JsonElement element)
    {
        if (element.TryGetProperty("kind", out var kind) && kind.GetString() == "MCID")
        {
            yield return element;
            yield break;
        }
        if (element.TryGetProperty("roots", out var roots))
        {
            foreach (var root in roots.EnumerateArray())
                foreach (var marked in FindMcrs(root)) yield return marked;
            yield break;
        }
        if (!element.TryGetProperty("children", out var children)) yield break;
        foreach (var child in children.EnumerateArray())
            foreach (var marked in FindMcrs(child)) yield return marked;
    }
}
