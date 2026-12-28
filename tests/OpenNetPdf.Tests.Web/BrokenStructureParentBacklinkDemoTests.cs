using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class BrokenStructureParentBacklinkDemoTests
{
    [Fact]
    public async Task SharedJourneyShowsSafeBrokenParentFindingsAndGenericDiscard()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("aggregate broken structure parent backlinks", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateBrokenParentBacklinks&recipe=aggregate-broken-parent-backlinks",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("99 0 R", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var complete = root.GetProperty("complete");
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { 0, 1 }, complete.GetProperty("issues").EnumerateArray()
            .Select(issue => issue.GetProperty("expectedElementIndex").GetInt32()));
        Assert.All(complete.GetProperty("issues").EnumerateArray(), issue =>
            Assert.Equal("BrokenStructureParentBacklink", issue.GetProperty("code").GetString()));

        var capped = root.GetProperty("capped");
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(0, capped.GetProperty("issues")[0].GetProperty("expectedElementIndex").GetInt32());

        var unsafeResult = root.GetProperty("unsafeLaterElement");
        Assert.Equal("MalformedStructure", unsafeResult.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null, unsafeResult.GetProperty("issues")[0].GetProperty("expectedElementIndex").ValueKind);
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
    }
}
