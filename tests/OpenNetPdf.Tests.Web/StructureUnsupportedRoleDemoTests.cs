using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureUnsupportedRoleDemoTests
{
    [Fact]
    public async Task SharedJourneyReportsUnsupportedRoleIndexWithoutRoleTextAndKeepsStrictFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("unsupported structure role", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UnsupportedStructureRole", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/validation?handler=UnsupportedRole&recipe=unsupported-role",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.False(root.GetProperty("structurePresent").GetBoolean());
        Assert.Equal(1, root.GetProperty("totalIssueCount").GetInt32());
        Assert.False(root.GetProperty("isTruncated").GetBoolean());
        Assert.Single(root.GetProperty("issues").EnumerateArray());
        var issue = root.GetProperty("issues")[0];
        Assert.Equal("UnsupportedStructureRole", issue.GetProperty("code").GetString());
        Assert.Equal(1, issue.GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, issue.GetProperty("actualElementIndex").ValueKind);
        Assert.Equal("UnsupportedFeature", root.GetProperty("strictGetStructureErrorCode").GetString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("VendorRole", body, StringComparison.Ordinal);
        Assert.DoesNotContain("UnknownTerminal", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SharedJourneyAggregatesTerminalAndCycleWithCapAndUnsafeDiscard()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateUnsupportedRoles&recipe=aggregate-unsupported-roles",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("VendorRole", body, StringComparison.Ordinal);
        Assert.DoesNotContain("UnknownTerminal", body, StringComparison.Ordinal);
        Assert.DoesNotContain("CycleA", body, StringComparison.Ordinal);

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var complete = root.GetProperty("complete");
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { 1, 2 }, complete.GetProperty("issues").EnumerateArray()
            .Select(issue => issue.GetProperty("expectedElementIndex").GetInt32()));

        var capped = root.GetProperty("capped");
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(1, capped.GetProperty("issues")[0].GetProperty("expectedElementIndex").GetInt32());

        var unsafeResult = root.GetProperty("unsafeLaterEntry");
        Assert.Equal(1, unsafeResult.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeResult.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("UnsupportedFeature", root.GetProperty("strictGetStructureErrorCode").GetString());
    }
}
