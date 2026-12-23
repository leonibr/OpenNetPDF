using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class StructureParentTreeAggregateDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyShowsOrderedParentTreeFindingsCapUnsafeRefusalAndStrictFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("bounded aggregate ParentTree diagnostics", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ordinary Form-stream", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PDF/UA", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateParentTree&recipe=aggregate-parenttree",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());

        var complete = root.GetProperty("complete");
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { "PageParentTreeElementMismatch", "MissingObjrParentTreeEntry" },
            issues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(0, issues[0].GetProperty("pageIndex").GetInt32());
        Assert.Equal(0, issues[0].GetProperty("markedContentId").GetInt32());
        Assert.Equal(JsonValueKind.Null, issues[0].GetProperty("expectedElementIndex").ValueKind);
        Assert.Equal(JsonValueKind.Null, issues[0].GetProperty("actualElementIndex").ValueKind);
        Assert.Equal(0, issues[1].GetProperty("expectedElementIndex").GetInt32());

        var capped = root.GetProperty("capped");
        Assert.Single(capped.GetProperty("issues").EnumerateArray());
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal("PageParentTreeElementMismatch", capped.GetProperty("issues")[0].GetProperty("code").GetString());

        var unsafeLater = root.GetProperty("unsafeLaterEntry");
        Assert.Single(unsafeLater.GetProperty("issues").EnumerateArray());
        Assert.Equal(1, unsafeLater.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeLater.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());

        var nextKeyControl = root.GetProperty("nextKeyControl");
        Assert.True(nextKeyControl.GetProperty("structurePresent").GetBoolean());
        Assert.Equal(0, nextKeyControl.GetProperty("totalIssueCount").GetInt32());
        var invalidNextKey = root.GetProperty("invalidNextKey");
        Assert.True(invalidNextKey.GetProperty("structurePresent").GetBoolean());
        Assert.Equal(1, invalidNextKey.GetProperty("totalIssueCount").GetInt32());
        Assert.False(invalidNextKey.GetProperty("isTruncated").GetBoolean());
        var nextKeyIssue = Assert.Single(invalidNextKey.GetProperty("issues").EnumerateArray());
        Assert.Equal("ParentTreeNextKeyNotGreaterThanExistingKey", nextKeyIssue.GetProperty("code").GetString());
        Assert.False(nextKeyIssue.TryGetProperty("parentTreeNextKey", out _));
        var cappedNextKey = root.GetProperty("cappedNextKey");
        Assert.Equal(2, cappedNextKey.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedNextKey.GetProperty("isTruncated").GetBoolean());
        Assert.Single(cappedNextKey.GetProperty("issues").EnumerateArray());
        Assert.Equal("PageParentTreeElementMismatch", cappedNextKey.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictNextKeyErrorCode").GetString());

        var invalidDomainValues = root.GetProperty("invalidDomainValues");
        Assert.Equal(5, invalidDomainValues.GetProperty("totalIssueCount").GetInt32());
        var invalidValues = invalidDomainValues.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(invalidValues, issue => Assert.Equal("InvalidParentTreeValue", issue.GetProperty("code").GetString()));
        Assert.Equal(new[] { 0, 1, 2, 3, 4 },
            invalidValues.Select(issue => issue.GetProperty("pageIndex").GetInt32()));
        Assert.All(invalidValues, issue =>
        {
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("markedContentId").ValueKind);
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("streamIndex").ValueKind);
        });
        var cappedDomainValues = root.GetProperty("cappedDomainValues");
        Assert.Equal(5, cappedDomainValues.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedDomainValues.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(2, cappedDomainValues.GetProperty("issues").GetArrayLength());
        var unsafeAfterDomainValues = root.GetProperty("unsafeAfterDomainValues");
        Assert.Equal("MalformedStructure", unsafeAfterDomainValues.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictDomainValueErrorCode").GetString());
        Assert.DoesNotContain("PrivateName", json.RootElement.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("(private)", json.RootElement.ToString(), StringComparison.Ordinal);

        var invalidStreamDomainValue = root.GetProperty("invalidStreamDomainValue");
        Assert.Equal(1, invalidStreamDomainValue.GetProperty("totalIssueCount").GetInt32());
        var invalidStreamIssue = Assert.Single(invalidStreamDomainValue.GetProperty("issues").EnumerateArray());
        Assert.Equal("InvalidParentTreeValue", invalidStreamIssue.GetProperty("code").GetString());
        Assert.Equal(0, invalidStreamIssue.GetProperty("streamIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, invalidStreamIssue.GetProperty("pageIndex").ValueKind);
        Assert.Equal("MalformedInput", root.GetProperty("strictStreamDomainValueErrorCode").GetString());
    }
}
