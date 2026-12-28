using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureContentAggregateDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyShowsOrderedContentFindingsCapUnsafeRefusalAndStrictFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("aggregate page and Form marker/MCR diagnostics", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("duplicate appearance-stream MCIDs", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("PDF/UA", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/validation?handler=AggregateContent&recipe=aggregate-content",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());

        var complete = root.GetProperty("complete");
        Assert.Equal(4, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] {
            "UnassociatedPageMarkedContent", "UnobservedPageMcr",
            "UnassociatedStreamMarkedContent", "UnobservedStreamMcr"
        }, issues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(0, issues[0].GetProperty("pageIndex").GetInt32());
        Assert.Equal(7, issues[0].GetProperty("markedContentId").GetInt32());
        Assert.Equal(8, issues[1].GetProperty("markedContentId").GetInt32());
        Assert.Equal(4, issues[2].GetProperty("markedContentId").GetInt32());
        Assert.Equal(3, issues[3].GetProperty("markedContentId").GetInt32());
        Assert.Equal(2, issues[3].GetProperty("expectedElementIndex").GetInt32());

        var capped = root.GetProperty("capped");
        Assert.Equal(4, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { "UnassociatedPageMarkedContent", "UnobservedPageMcr" },
            capped.GetProperty("issues").EnumerateArray()
                .Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));

        var unsafeLater = root.GetProperty("unsafeLaterEntry");
        Assert.Single(unsafeLater.GetProperty("issues").EnumerateArray());
        Assert.Equal(1, unsafeLater.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeLater.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("UnsupportedFeature", root.GetProperty("strictGetStructureErrorCode").GetString());

        var duplicates = root.GetProperty("duplicateOccurrences");
        Assert.Equal(2, duplicates.GetProperty("totalIssueCount").GetInt32());
        Assert.False(duplicates.GetProperty("isTruncated").GetBoolean());
        var duplicateIssues = duplicates.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { "DuplicateObservedMarkedContentId", "DuplicateObservedMarkedContentId" },
            duplicateIssues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(0, duplicateIssues[0].GetProperty("pageIndex").GetInt32());
        Assert.Equal(8, duplicateIssues[0].GetProperty("markedContentId").GetInt32());
        Assert.Equal(JsonValueKind.Null, duplicateIssues[0].GetProperty("streamIndex").ValueKind);
        Assert.Equal(0, duplicateIssues[1].GetProperty("pageIndex").GetInt32());
        Assert.Equal(3, duplicateIssues[1].GetProperty("markedContentId").GetInt32());
        Assert.Equal(0, duplicateIssues[1].GetProperty("streamIndex").GetInt32());

        var cappedDuplicates = root.GetProperty("cappedDuplicates");
        Assert.Equal(2, cappedDuplicates.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedDuplicates.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { "DuplicateObservedMarkedContentId" },
            cappedDuplicates.GetProperty("issues").EnumerateArray()
                .Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));

        var unsafeAfterDuplicates = root.GetProperty("unsafeAfterDuplicates");
        Assert.Equal(1, unsafeAfterDuplicates.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeAfterDuplicates.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictDuplicateGetStructureErrorCode").GetString());
        Assert.DoesNotContain("10 10 m", body, StringComparison.Ordinal);

        var duplicateMcr = root.GetProperty("duplicateMcrAssociations");
        Assert.Equal(6, duplicateMcr.GetProperty("totalIssueCount").GetInt32());
        Assert.False(duplicateMcr.GetProperty("isTruncated").GetBoolean());
        var duplicateMcrIssues = duplicateMcr.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] {
            "DuplicateSameOwnerMcrAssociation", "UnassociatedPageMarkedContent", "UnobservedPageMcr",
            "DuplicateSameOwnerMcrAssociation", "UnassociatedStreamMarkedContent", "UnobservedStreamMcr"
        }, duplicateMcrIssues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(1, duplicateMcrIssues[0].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(0, duplicateMcrIssues[0].GetProperty("pageIndex").GetInt32());
        Assert.Equal(8, duplicateMcrIssues[0].GetProperty("markedContentId").GetInt32());
        Assert.Equal(1, duplicateMcrIssues[0].GetProperty("structureChildIndex").GetInt32());
        Assert.Equal(JsonValueKind.Null, duplicateMcrIssues[0].GetProperty("streamIndex").ValueKind);
        Assert.Equal(2, duplicateMcrIssues[3].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(3, duplicateMcrIssues[3].GetProperty("markedContentId").GetInt32());
        Assert.Equal(1, duplicateMcrIssues[3].GetProperty("structureChildIndex").GetInt32());
        Assert.Equal(0, duplicateMcrIssues[3].GetProperty("streamIndex").GetInt32());

        var cappedDuplicateMcr = root.GetProperty("cappedDuplicateMcrAssociations");
        Assert.Equal(6, cappedDuplicateMcr.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedDuplicateMcr.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { "DuplicateSameOwnerMcrAssociation", "UnassociatedPageMarkedContent" },
            cappedDuplicateMcr.GetProperty("issues").EnumerateArray()
                .Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));

        var unsafeAfterDuplicateMcr = root.GetProperty("unsafeAfterDuplicateMcrAssociations");
        Assert.Single(unsafeAfterDuplicateMcr.GetProperty("issues").EnumerateArray());
        Assert.Equal("MalformedStructure", unsafeAfterDuplicateMcr.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictDuplicateMcrGetStructureErrorCode").GetString());

        var crossOwnerMcr = root.GetProperty("crossOwnerDuplicateMcrAssociations");
        Assert.Equal(2, crossOwnerMcr.GetProperty("totalIssueCount").GetInt32());
        var crossOwnerMcrIssues = crossOwnerMcr.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { "DuplicateMcrAssociationAcrossOwners", "DuplicateMcrAssociationAcrossOwners" },
            crossOwnerMcrIssues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(1, crossOwnerMcrIssues[0].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(3, crossOwnerMcrIssues[0].GetProperty("actualElementIndex").GetInt32());
        Assert.Equal(3, crossOwnerMcrIssues[0].GetProperty("structureParentElementIndex").GetInt32());
        Assert.Equal(0, crossOwnerMcrIssues[0].GetProperty("structureChildIndex").GetInt32());
        Assert.Equal(0, crossOwnerMcrIssues[0].GetProperty("pageIndex").GetInt32());
        Assert.Equal(8, crossOwnerMcrIssues[0].GetProperty("markedContentId").GetInt32());
        Assert.Equal(1, crossOwnerMcrIssues[1].GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(3, crossOwnerMcrIssues[1].GetProperty("actualElementIndex").GetInt32());
        Assert.Equal(1, crossOwnerMcrIssues[1].GetProperty("structureChildIndex").GetInt32());
        Assert.Equal(3, crossOwnerMcrIssues[1].GetProperty("markedContentId").GetInt32());
        Assert.Equal(0, crossOwnerMcrIssues[1].GetProperty("streamIndex").GetInt32());

        var cappedCrossOwnerMcr = root.GetProperty("cappedCrossOwnerDuplicateMcrAssociations");
        Assert.Equal(2, cappedCrossOwnerMcr.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedCrossOwnerMcr.GetProperty("isTruncated").GetBoolean());
        Assert.Equal("DuplicateMcrAssociationAcrossOwners",
            cappedCrossOwnerMcr.GetProperty("issues")[0].GetProperty("code").GetString());
        var unsafeAfterCrossOwnerMcr = root.GetProperty("unsafeAfterCrossOwnerDuplicateMcrAssociations");
        Assert.Equal("MalformedStructure", unsafeAfterCrossOwnerMcr.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictCrossOwnerDuplicateMcrGetStructureErrorCode").GetString());

        var invalidChildren = root.GetProperty("invalidStructureChildValues");
        Assert.Equal(12, invalidChildren.GetProperty("totalIssueCount").GetInt32());
        var invalidChildIssues = invalidChildren.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(invalidChildIssues, issue =>
            Assert.Equal("InvalidStructureChildValue", issue.GetProperty("code").GetString()));
        Assert.All(invalidChildIssues.Take(6), issue =>
        {
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("structureParentElementIndex").ValueKind);
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("expectedElementIndex").ValueKind);
        });
        Assert.All(invalidChildIssues.Skip(6), issue =>
            Assert.Equal(0, issue.GetProperty("structureParentElementIndex").GetInt32()));
        Assert.Equal(Enumerable.Range(0, 6).Concat(Enumerable.Range(0, 6)),
            invalidChildIssues.Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));

        var cappedInvalidChildren = root.GetProperty("cappedInvalidStructureChildValues");
        Assert.Equal(12, cappedInvalidChildren.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedInvalidChildren.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(3, cappedInvalidChildren.GetProperty("issues").GetArrayLength());
        Assert.Equal("UnsupportedStructureProfile", root.GetProperty("unsafeAfterInvalidStructureChildValues")
            .GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictInvalidStructureChildGetStructureErrorCode").GetString());
        Assert.DoesNotContain("PrivateName", body, StringComparison.Ordinal);
        Assert.DoesNotContain("(private)", body, StringComparison.Ordinal);

        var directNullChildren = root.GetProperty("directNullStructureChildren");
        Assert.Equal(2, directNullChildren.GetProperty("totalIssueCount").GetInt32());
        var directNullIssues = directNullChildren.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(directNullIssues, issue =>
            Assert.Equal("NullStructureChild", issue.GetProperty("code").GetString()));
        Assert.Equal(JsonValueKind.Null, directNullIssues[0].GetProperty("structureParentElementIndex").ValueKind);
        Assert.Equal(0, directNullIssues[1].GetProperty("structureParentElementIndex").GetInt32());
        Assert.All(directNullIssues, issue => Assert.Equal(0, issue.GetProperty("structureChildIndex").GetInt32()));
        Assert.Equal("MalformedInput", root.GetProperty("strictDirectNullStructureChildGetStructureErrorCode").GetString());

        var cappedDirectNullChildren = root.GetProperty("cappedDirectNullStructureChildren");
        Assert.Equal(2, cappedDirectNullChildren.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedDirectNullChildren.GetProperty("isTruncated").GetBoolean());
        Assert.Equal("NullStructureChild", cappedDirectNullChildren.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedStructure", root.GetProperty("unsafeAfterDirectNullStructureChildren")
            .GetProperty("issues")[0].GetProperty("code").GetString());

        var indirectNullChildren = root.GetProperty("indirectNullStructureReferences");
        Assert.Equal(2, indirectNullChildren.GetProperty("totalIssueCount").GetInt32());
        Assert.All(indirectNullChildren.GetProperty("issues").EnumerateArray(), issue =>
            Assert.Equal("BrokenStructureChildReference", issue.GetProperty("code").GetString()));

        var unsupportedTypedChildren = root.GetProperty("unsupportedTypedStructureChildren");
        Assert.Equal(4, unsupportedTypedChildren.GetProperty("totalIssueCount").GetInt32());
        var unsupportedTypedIssues = unsupportedTypedChildren.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(unsupportedTypedIssues, issue =>
            Assert.Equal("UnsupportedStructureChildProfile", issue.GetProperty("code").GetString()));
        Assert.Equal(new[] { JsonValueKind.Null, JsonValueKind.Null, JsonValueKind.Number, JsonValueKind.Number },
            unsupportedTypedIssues.Select(issue => issue.GetProperty("structureParentElementIndex").ValueKind));
        Assert.Equal(new[] { 0, 1, 0, 1 },
            unsupportedTypedIssues.Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));
        var cappedUnsupportedTypedChildren = root.GetProperty("cappedUnsupportedTypedStructureChildren");
        Assert.Equal(4, cappedUnsupportedTypedChildren.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedUnsupportedTypedChildren.GetProperty("isTruncated").GetBoolean());
        Assert.Equal("UnsupportedStructureChildProfile", cappedUnsupportedTypedChildren.GetProperty("issues")[0]
            .GetProperty("code").GetString());
        Assert.Equal("MalformedStructure", root.GetProperty("unsafeAfterUnsupportedTypedStructureChildren")
            .GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("UnsupportedFeature", root.GetProperty("strictUnsupportedTypedStructureChildGetStructureErrorCode")
            .GetString());
        Assert.DoesNotContain("VendorGroup", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/Private", body, StringComparison.Ordinal);
        Assert.DoesNotContain("(private)", body, StringComparison.Ordinal);

        var invalidMcrMcids = root.GetProperty("invalidMcrMcids");
        Assert.Equal(6, invalidMcrMcids.GetProperty("totalIssueCount").GetInt32());
        var invalidMcrIssues = invalidMcrMcids.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(invalidMcrIssues, issue =>
        {
            Assert.Equal("InvalidMarkedContentReference", issue.GetProperty("code").GetString());
            Assert.Equal(0, issue.GetProperty("structureParentElementIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("markedContentId").ValueKind);
        });
        Assert.Equal(Enumerable.Range(0, 6),
            invalidMcrIssues.Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));
        var cappedInvalidMcrMcids = root.GetProperty("cappedInvalidMcrMcids");
        Assert.Equal(6, cappedInvalidMcrMcids.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedInvalidMcrMcids.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(2, cappedInvalidMcrMcids.GetProperty("issues").GetArrayLength());
        Assert.Equal("MalformedStructure", root.GetProperty("unsafeAfterInvalidMcrMcids")
            .GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictInvalidMcrMcidGetStructureErrorCode").GetString());
        Assert.DoesNotContain("2147483648", body, StringComparison.Ordinal);

        var invalidMcrAssociationFields = root.GetProperty("invalidMcrAssociationFields");
        Assert.Equal(3, invalidMcrAssociationFields.GetProperty("totalIssueCount").GetInt32());
        var associationFieldIssues = invalidMcrAssociationFields.GetProperty("issues").EnumerateArray().ToArray();
        Assert.All(associationFieldIssues, issue =>
        {
            Assert.Equal("InvalidMarkedContentReference", issue.GetProperty("code").GetString());
            Assert.Equal(0, issue.GetProperty("structureParentElementIndex").GetInt32());
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("pageIndex").ValueKind);
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("markedContentId").ValueKind);
        });
        Assert.Equal(new[] { 0, 1, 2 }, associationFieldIssues
            .Select(issue => issue.GetProperty("structureChildIndex").GetInt32()));
        var cappedAssociationFields = root.GetProperty("cappedInvalidMcrAssociationFields");
        Assert.Equal(3, cappedAssociationFields.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedAssociationFields.GetProperty("isTruncated").GetBoolean());
        Assert.Equal("MalformedStructure", root.GetProperty("unsafeAfterInvalidMcrAssociationFields")
            .GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput",
            root.GetProperty("strictInvalidMcrAssociationFieldGetStructureErrorCode").GetString());
        Assert.DoesNotContain("/Pg true", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/Stm null", body, StringComparison.Ordinal);
        Assert.DoesNotContain("/Stm true", body, StringComparison.Ordinal);
    }
}
