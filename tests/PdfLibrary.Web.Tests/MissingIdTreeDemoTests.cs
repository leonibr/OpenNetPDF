using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class MissingIdTreeDemoTests
{
    [Fact]
    public async Task SharedPageShowsMissingMappingsForAnAbsentIdTree()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("findings when the IDTree is absent", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateMissingIdTree&recipe=aggregate-missing-idtree",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        Assert.Equal(0, root.GetProperty("control").GetProperty("totalIssueCount").GetInt32());

        var complete = root.GetProperty("complete");
        Assert.Equal(3, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(3, issues.Length);
        for (var i = 0; i < issues.Length; i++)
        {
            Assert.Equal("MissingIdTreeEntry", issues[i].GetProperty("code").GetString());
            Assert.Equal(i, issues[i].GetProperty("expectedElementIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, issues[i].GetProperty("actualElementIndex").ValueKind);
        }

        var capped = root.GetProperty("capped");
        Assert.Equal(3, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(2, capped.GetProperty("issues").GetArrayLength());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
        Assert.DoesNotContain("alpha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("beta", body, StringComparison.Ordinal);
        Assert.DoesNotContain("gamma", body, StringComparison.Ordinal);
    }
}
