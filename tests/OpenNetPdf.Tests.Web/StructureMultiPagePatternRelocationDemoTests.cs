using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureMultiPagePatternRelocationDemoTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharedStreamsPageReportsIndependentMultiPageGeneratedFormDomains(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("Multiple generated page-scope Forms", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            $"/structure/streams?handler=MultiPagePatternRelocationReport&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Implemented — verification deferred", root.GetProperty("status").GetString());
        Assert.Equal(2, root.GetProperty("generatedFormDomains").GetInt32());
        Assert.Equal(0, root.GetProperty("pageDomains").GetInt32());
        Assert.Equal(2, root.GetProperty("formParentTreeKeys").GetArrayLength());
        Assert.Equal(2, root.GetProperty("formParentTreeKeys").EnumerateArray().Select(item => item.GetInt32()).Distinct().Count());
        var authored = ReadMcrs(root.GetProperty("before")).ToArray();
        Assert.Equal(new[] { (0, 0), (1, 0) }, authored.Select(item => (item.Page, item.Mcid)));
        foreach (var name in new[] { "reopened", "repeatedReopened" })
        {
            var structure = root.GetProperty(name).GetProperty("structure");
            var mcids = ReadMcrs(structure).ToArray();
            Assert.Equal(new[] { (0, 0), (1, 0) }, mcids.Select(item => (item.Page, item.Mcid)));
            Assert.Equal(authored.Select(item => (item.Owner, item.Mcid, item.Page)),
                mcids.Select(item => (item.Owner, item.Mcid, item.Page)));
            Assert.All(mcids, item => Assert.Equal("FormXObject", item.Scope));
            Assert.Null(root.GetProperty(name).GetProperty("validation").GetString());
        }
        Assert.Equal("PDF-055", root.GetProperty("refusal").GetProperty("featureId").GetString());
    }

    private static IEnumerable<(int Owner, int Page, int Mcid, string Scope)> ReadMcrs(JsonElement structure)
    {
        if (!structure.TryGetProperty("roots", out var roots)) yield break;
        foreach (var root in roots.EnumerateArray())
            foreach (var mcr in ReadElement(root)) yield return mcr;
    }

    private static IEnumerable<(int Owner, int Page, int Mcid, string Scope)> ReadElement(JsonElement element)
    {
        var owner = element.GetProperty("index").GetInt32();
        foreach (var child in element.GetProperty("children").EnumerateArray())
        {
            if (child.TryGetProperty("kind", out var kind) && kind.GetString() == "MCID")
                yield return (owner, child.GetProperty("pageIndex").GetInt32(), child.GetProperty("markedContentId").GetInt32(),
                    child.GetProperty("scope").GetString()!);
            else if (child.TryGetProperty("children", out _))
                foreach (var nested in ReadElement(child)) yield return nested;
        }
    }
}
