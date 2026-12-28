using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class RepeatedStructureElementReferenceDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyReportsRepeatedEdgeCoordinatesAndFailClosedControls()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("repeated structure-element references", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateRepeatedStructureReferences&recipe=aggregate-repeated-structure-references",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("5 0 R", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var repeated = root.GetProperty("repeated");
        Assert.Equal(1, repeated.GetProperty("totalIssueCount").GetInt32());
        var issue = Assert.Single(repeated.GetProperty("issues").EnumerateArray().ToArray());
        Assert.Equal("RepeatedStructureElementReference", issue.GetProperty("code").GetString());
        Assert.Equal(0, issue.GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, issue.GetProperty("structureParentElementIndex").ValueKind);
        Assert.Equal(1, issue.GetProperty("structureChildIndex").GetInt32());

        var unsafeResult = root.GetProperty("unsafeLaterEdge");
        Assert.Equal(1, unsafeResult.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeResult.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
    }
}
