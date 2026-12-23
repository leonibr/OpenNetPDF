using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class StructureGeneratedPatternPageMcidRelocationDemoTests
{
    [Fact]
    public async Task SharedStreamsPageReportsGeneratedPatternPageMcidRelocationAndLateFrameRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("generated-pattern-page-mcid-relocation", page, StringComparison.Ordinal);
        Assert.Contains("add a page and admitted pattern, frame the page, then author page MCIDs", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/streams?handler=Report&recipe=generated-pattern-page-mcid-relocation&asynchronous=true",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Implemented — verification deferred", root.GetProperty("status").GetString());
        var authored = ReadMcrs(root.GetProperty("before")).ToArray();
        Assert.Equal(new[] { 0, 1 }, authored.Select(item => item.Mcid));
        Assert.All(authored, item => Assert.Equal("Page", item.Scope));
        foreach (var name in new[] { "reopened", "repeatedReopened" })
        {
            var reopened = ReadMcrs(root.GetProperty(name)).ToArray();
            Assert.Equal(authored.Select(item => (item.Owner, item.Mcid, item.Page)),
                reopened.Select(item => (item.Owner, item.Mcid, item.Page)));
            Assert.All(reopened, item => Assert.Equal("FormXObject", item.Scope));
        }
        Assert.Equal("UnsupportedFeature", root.GetProperty("refusal").GetProperty("code").GetString());
        Assert.Equal("PDF-055", root.GetProperty("refusal").GetProperty("featureId").GetString());
        Assert.Equal("late-frame-after-page-structure-authoring", root.GetProperty("refusal").GetProperty("reason").GetString());
    }

    private static IEnumerable<(int Owner, int Mcid, int Page, string Scope)> ReadMcrs(JsonElement structure)
    {
        if (!structure.TryGetProperty("roots", out var roots)) yield break;
        foreach (var root in roots.EnumerateArray())
            foreach (var mcr in ReadElement(root)) yield return mcr;
    }

    private static IEnumerable<(int Owner, int Mcid, int Page, string Scope)> ReadElement(JsonElement element)
    {
        var owner = element.GetProperty("index").GetInt32();
        foreach (var child in element.GetProperty("children").EnumerateArray())
        {
            if (child.TryGetProperty("kind", out var kind) && kind.GetString() == "MCID")
                yield return (owner, child.GetProperty("markedContentId").GetInt32(),
                    child.GetProperty("pageIndex").GetInt32(), child.GetProperty("scope").GetString()!);
            else if (child.TryGetProperty("children", out _))
                foreach (var nested in ReadElement(child)) yield return nested;
        }
    }
}
