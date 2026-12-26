using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureParentBacklinkAggregateDemoTests
{
    [Fact]
    public async Task SharedJourneyAggregatesSafeParentBacklinkMismatchesAndKeepsGenericFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("aggregate nested parent-backlink mismatches", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateParentBacklinks&recipe=aggregate-parent-backlinks",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("6 0 R", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var complete = root.GetProperty("complete");
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { 2, 1 }, complete.GetProperty("issues").EnumerateArray()
            .Select(issue => issue.GetProperty("actualElementIndex").GetInt32()));
        Assert.All(complete.GetProperty("issues").EnumerateArray(), issue => {
            Assert.Equal("ElementParentMismatch", issue.GetProperty("code").GetString());
            Assert.Equal(0, issue.GetProperty("expectedElementIndex").GetInt32());
        });

        var capped = root.GetProperty("capped");
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(2, capped.GetProperty("issues")[0].GetProperty("actualElementIndex").GetInt32());

        var unsafeResult = root.GetProperty("unsafeLaterParent");
        Assert.Equal(1, unsafeResult.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeResult.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
    }
}
