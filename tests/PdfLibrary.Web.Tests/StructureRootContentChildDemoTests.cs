using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class StructureRootContentChildDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyShowsValueSafeRootContentOrdinalsAndFailClosedControls()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("direct StructTreeRoot content children", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateRootContentChildren&recipe=aggregate-root-content-children",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("/Type", body, StringComparison.Ordinal);
        Assert.DoesNotContain("5 0 R", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var complete = root.GetProperty("complete");
        Assert.Equal(3, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { 0, 2, 3 }, issues.Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));
        Assert.All(issues, issue => {
            Assert.Equal("RootStructureContentChild", issue.GetProperty("code").GetString());
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("structureParentElementIndex").ValueKind);
        });

        var capped = root.GetProperty("capped");
        Assert.Equal(3, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { 0, 2 }, capped.GetProperty("issues").EnumerateArray()
            .Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));

        var unsafeResult = root.GetProperty("unsafeLaterChild");
        Assert.Equal(1, unsafeResult.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeResult.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
    }
}
