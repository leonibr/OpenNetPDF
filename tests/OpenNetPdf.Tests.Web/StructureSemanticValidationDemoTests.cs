using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureSemanticValidationDemoTests
{
    [Fact]
    public async Task SharedPageShowsBoundedAggregateIdTreeFindingsAndUnsafeRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("bounded aggregate IDTree diagnostics", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("MaxStructureInspectionIssues", page, StringComparison.Ordinal);
        Assert.Contains("GetStructure", page, StringComparison.Ordinal);

        using var response = await client.GetAsync("/structure/validation?handler=Aggregate&recipe=aggregate-idtree",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());

        var complete = root.GetProperty("complete");
        Assert.False(complete.GetProperty("structurePresent").GetBoolean());
        Assert.Equal(2, complete.GetProperty("totalIssueCount").GetInt32());
        Assert.False(complete.GetProperty("isTruncated").GetBoolean());
        var issues = complete.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { "IdTreeElementMismatch", "IdTreeElementMismatch" },
            issues.Select(issue => issue.GetProperty("code").GetString() ?? string.Empty));
        Assert.Equal(new[] { 0, 1 }, issues.Select(issue => issue.GetProperty("expectedElementIndex").GetInt32()));
        Assert.Equal(new[] { 1, 2 }, issues.Select(issue => issue.GetProperty("actualElementIndex").GetInt32()));

        var nonElementValues = root.GetProperty("nonElementValues");
        Assert.Equal(3, nonElementValues.GetProperty("totalIssueCount").GetInt32());
        Assert.False(nonElementValues.GetProperty("isTruncated").GetBoolean());
        var nonElementIssues = nonElementValues.GetProperty("issues").EnumerateArray().ToArray();
        Assert.Equal(new[] { 0, 1, 2 }, nonElementIssues
            .Select(issue => issue.GetProperty("expectedElementIndex").GetInt32()));
        Assert.All(nonElementIssues, issue =>
        {
            Assert.Equal("IdTreeValueNotElement", issue.GetProperty("code").GetString());
            Assert.Equal(JsonValueKind.Null, issue.GetProperty("actualElementIndex").ValueKind);
        });

        var cappedNonElementValues = root.GetProperty("cappedNonElementValues");
        Assert.Equal(3, cappedNonElementValues.GetProperty("totalIssueCount").GetInt32());
        Assert.True(cappedNonElementValues.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(new[] { 0, 1 }, cappedNonElementValues.GetProperty("issues").EnumerateArray()
            .Select(issue => issue.GetProperty("expectedElementIndex").GetInt32()));

        var unsafeAfterNonElement = root.GetProperty("unsafeAfterNonElementValues");
        Assert.Equal(1, unsafeAfterNonElement.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeAfterNonElement.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal(JsonValueKind.Null,
            unsafeAfterNonElement.GetProperty("issues")[0].GetProperty("expectedElementIndex").ValueKind);

        var capped = root.GetProperty("capped");
        Assert.Single(capped.GetProperty("issues").EnumerateArray());
        Assert.Equal(2, capped.GetProperty("totalIssueCount").GetInt32());
        Assert.True(capped.GetProperty("isTruncated").GetBoolean());
        Assert.Equal(0, capped.GetProperty("issues")[0].GetProperty("expectedElementIndex").GetInt32());

        var unsafeLater = root.GetProperty("unsafeLaterEntry");
        Assert.False(unsafeLater.GetProperty("structurePresent").GetBoolean());
        Assert.Single(unsafeLater.GetProperty("issues").EnumerateArray());
        Assert.Equal(1, unsafeLater.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("MalformedStructure", unsafeLater.GetProperty("issues")[0].GetProperty("code").GetString());
        Assert.Equal("MalformedInput", root.GetProperty("strictGetStructureErrorCode").GetString());
        Assert.DoesNotContain("alpha", body, StringComparison.Ordinal);
        Assert.DoesNotContain("beta", body, StringComparison.Ordinal);
        Assert.DoesNotContain("gamma", body, StringComparison.Ordinal);
        Assert.DoesNotContain("6 0 R", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SharedPageShowsDetachedBeforeAfterJourneyAndCappedIssueCount()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/validation", TestContext.Current.CancellationToken);
        Assert.Contains("detached structure snapshot", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not structural-corruption reporting or PDF/UA validation", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("exact current snapshot", page, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("UnassociatedPageMarkedContent", page, StringComparison.Ordinal);
        Assert.Contains("UnobservedPageMcr", page, StringComparison.Ordinal);
        Assert.Contains("PageParentTreeElementMismatch", page, StringComparison.Ordinal);
        Assert.Contains("MissingPageParentTreeEntry", page, StringComparison.Ordinal);
        Assert.Contains("OrphanPageParentTreeEntry", page, StringComparison.Ordinal);
        Assert.Contains("IdTreeElementMismatch", page, StringComparison.Ordinal);
        Assert.Contains("IdTreeKeyWithoutElementId", page, StringComparison.Ordinal);
        Assert.Contains("MissingIdTreeEntry", page, StringComparison.Ordinal);
        Assert.Contains("IdTreeValueNotElement", page, StringComparison.Ordinal);
        Assert.Contains("ObjrParentTreeElementMismatch", page, StringComparison.Ordinal);
        Assert.Contains("MissingObjrParentTreeEntry", page, StringComparison.Ordinal);

        using var response = await client.GetAsync("/structure/validation?handler=Report&recipe=fixed-semantics", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var responseBody = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(responseBody);
        var root = json.RootElement;
        var sourceInspection = root.GetProperty("sourceInspection");
        Assert.True(sourceInspection.GetProperty("supported").GetProperty("structurePresent").GetBoolean());
        Assert.Equal(JsonValueKind.Null, sourceInspection.GetProperty("supported").GetProperty("issueCode").ValueKind);
        Assert.False(sourceInspection.GetProperty("unsupported").GetProperty("structurePresent").GetBoolean());
        Assert.Equal("UnsupportedStructureProfile", sourceInspection.GetProperty("unsupported").GetProperty("issueCode").GetString());
        var unassociated = sourceInspection.GetProperty("unassociatedPageMarkedContent");
        Assert.False(unassociated.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("UnassociatedPageMarkedContent", unassociated.GetProperty("issueCode").GetString());
        Assert.Equal(0, unassociated.GetProperty("pageIndex").GetInt32());
        Assert.Equal(7, unassociated.GetProperty("markedContentId").GetInt32());
        var unobservedMcr = sourceInspection.GetProperty("unobservedPageMcr");
        Assert.False(unobservedMcr.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("UnobservedPageMcr", unobservedMcr.GetProperty("issueCode").GetString());
        Assert.Equal(0, unobservedMcr.GetProperty("pageIndex").GetInt32());
        Assert.Equal(7, unobservedMcr.GetProperty("markedContentId").GetInt32());
        var mismatchedParentTree = sourceInspection.GetProperty("pageParentTreeElementMismatch");
        Assert.False(mismatchedParentTree.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("PageParentTreeElementMismatch", mismatchedParentTree.GetProperty("issueCode").GetString());
        Assert.Equal(0, mismatchedParentTree.GetProperty("pageIndex").GetInt32());
        Assert.Equal(7, mismatchedParentTree.GetProperty("markedContentId").GetInt32());
        var missingParentTree = sourceInspection.GetProperty("missingPageParentTreeEntry");
        Assert.False(missingParentTree.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("MissingPageParentTreeEntry", missingParentTree.GetProperty("issueCode").GetString());
        Assert.Equal(0, missingParentTree.GetProperty("pageIndex").GetInt32());
        Assert.Equal(7, missingParentTree.GetProperty("markedContentId").GetInt32());
        var orphanParentTree = sourceInspection.GetProperty("orphanPageParentTreeEntry");
        Assert.False(orphanParentTree.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("OrphanPageParentTreeEntry", orphanParentTree.GetProperty("issueCode").GetString());
        Assert.Equal(0, orphanParentTree.GetProperty("pageIndex").GetInt32());
        Assert.Equal(0, orphanParentTree.GetProperty("markedContentId").GetInt32());
        var idTree = sourceInspection.GetProperty("idTree");
        Assert.True(idTree.GetProperty("correctSource").GetProperty("structurePresent").GetBoolean());
        Assert.Equal(JsonValueKind.Null, idTree.GetProperty("correctSource").GetProperty("issueCode").ValueKind);
        var idTreeMismatch = idTree.GetProperty("mismatch");
        Assert.False(idTreeMismatch.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("IdTreeElementMismatch", idTreeMismatch.GetProperty("issueCode").GetString());
        Assert.Equal(0, idTreeMismatch.GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(1, idTreeMismatch.GetProperty("actualElementIndex").GetInt32());
        var unmatchedIdTreeKey = idTree.GetProperty("keyWithoutElementId");
        Assert.False(unmatchedIdTreeKey.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("IdTreeKeyWithoutElementId", unmatchedIdTreeKey.GetProperty("issueCode").GetString());
        Assert.Equal(0, unmatchedIdTreeKey.GetProperty("actualElementIndex").GetInt32());
        var missingIdTreeEntry = idTree.GetProperty("missingEntry");
        Assert.False(missingIdTreeEntry.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("MissingIdTreeEntry", missingIdTreeEntry.GetProperty("issueCode").GetString());
        Assert.Equal(2, missingIdTreeEntry.GetProperty("expectedElementIndex").GetInt32());
        var nonElementIdTreeValue = idTree.GetProperty("valueNotElement");
        Assert.False(nonElementIdTreeValue.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("IdTreeValueNotElement", nonElementIdTreeValue.GetProperty("issueCode").GetString());
        Assert.Equal(0, nonElementIdTreeValue.GetProperty("expectedElementIndex").GetInt32());
        var objr = sourceInspection.GetProperty("objr");
        Assert.True(objr.GetProperty("correctSource").GetProperty("structurePresent").GetBoolean());
        Assert.Equal(JsonValueKind.Null, objr.GetProperty("correctSource").GetProperty("issueCode").ValueKind);
        var objrMismatch = objr.GetProperty("mismatch");
        Assert.False(objrMismatch.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("ObjrParentTreeElementMismatch", objrMismatch.GetProperty("issueCode").GetString());
        Assert.Equal(0, objrMismatch.GetProperty("expectedElementIndex").GetInt32());
        Assert.Equal(1, objrMismatch.GetProperty("actualElementIndex").GetInt32());
        var objrMissing = objr.GetProperty("missingEntry");
        Assert.False(objrMissing.GetProperty("structurePresent").GetBoolean());
        Assert.Equal("MissingObjrParentTreeEntry", objrMissing.GetProperty("issueCode").GetString());
        Assert.Equal(0, objrMissing.GetProperty("expectedElementIndex").GetInt32());
        Assert.DoesNotContain("alpha", responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain("aardvark", responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain("gamma", responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain("6 0 R", responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain("3 0 R", responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain("9 0 R", responseBody, StringComparison.Ordinal);
        var before = root.GetProperty("before").GetProperty("report");
        Assert.Equal(5, before.GetProperty("totalIssueCount").GetInt32());
        Assert.Equal(new[] { "MissingDocumentLanguage", "MissingContentLanguage", "MissingAlternativeText", "MissingContentLanguage", "MissingAlternativeText" },
            before.GetProperty("issues").EnumerateArray().Select(issue => issue.GetProperty("code").GetString() ?? "").ToArray());
        Assert.Equal(2, root.GetProperty("cappedBeforeReport").GetProperty("issues").GetArrayLength());
        Assert.True(root.GetProperty("cappedBeforeReport").GetProperty("isTruncated").GetBoolean());
        Assert.Equal(0, root.GetProperty("after").GetProperty("report").GetProperty("totalIssueCount").GetInt32());

        var imported = root.GetProperty("importedEdit");
        Assert.Equal(5, imported.GetProperty("before").GetProperty("report").GetProperty("totalIssueCount").GetInt32());
        Assert.Equal(0, imported.GetProperty("after").GetProperty("report").GetProperty("totalIssueCount").GetInt32());
        Assert.Equal("en-GB", imported.GetProperty("suppliedValues").GetProperty("documentLanguage").GetString());
        Assert.Equal("en-GB", imported.GetProperty("suppliedValues").GetProperty("elementLanguage").GetString());
        Assert.Equal("A solid triangular marker.", imported.GetProperty("suppliedValues")
            .GetProperty("figureAlternateDescription").GetString());
        Assert.Equal("+", imported.GetProperty("suppliedValues").GetProperty("formulaActualText").GetString());
    }

    [Fact]
    public async Task SharedPageShowsTraversalQuotaRefusalWithoutPartialSuccess()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/structure/validation?handler=Control&control=traversal-items", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("PDF-080", json.RootElement.GetProperty("featureId").GetString());
        Assert.Equal("ValidateSemantics", json.RootElement.GetProperty("operation").GetString());
        Assert.Equal("MaxTraversalItems", json.RootElement.GetProperty("limitName").GetString());
    }
}
