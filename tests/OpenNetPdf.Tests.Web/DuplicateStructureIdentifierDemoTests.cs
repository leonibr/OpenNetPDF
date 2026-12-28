using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class DuplicateStructureIdentifierDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedPageShowsBoundedDuplicateIdentifierFindingsAndUnsafeRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("duplicate structure-identifier diagnostics", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("DuplicateStructureIdentifier", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateDuplicateIdentifiers&recipe=aggregate-duplicate-identifiers",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());

        var complete = root.GetProperty("complete");
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(issues, issue => Assert.Equal("DuplicateStructureIdentifier", issue.GetProperty("code").GetString()));
        Assert.Equal(0, issues[0].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(1, issues[0].GetProperty("actualElementIndex").GetInt32());
        Assert.Equal(0, issues[1].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(0, issues[1].GetProperty("actualElementIndex").GetInt32());

        var capped = root.GetProperty("capped");
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Single(capped.GetProperty("issues").EnumerateArray());

        var unsafeLater = root.GetProperty("unsafeLater");
        Assert.Equal(1, unsafeLater.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeLater.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
        Assert.DoesNotContain("alpha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("gamma", body, StringComparison.Ordinal);
    }
}
