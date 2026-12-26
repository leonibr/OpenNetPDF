using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class TaggedFormTextEditDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyEditsDirectAndNestedTaggedFormsAndRefusesUnsupportedProfiles()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/content/tagged-form", TestContext.Current.CancellationToken);
        Assert.Contains("Edit text in a tagged Form XObject", page, StringComparison.Ordinal);
        Assert.Contains("/content/tagged-form", await client.GetStringAsync("/content/text", TestContext.Current.CancellationToken), StringComparison.Ordinal);

        using var response = await client.GetAsync("/content/tagged-form?handler=Journey", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        var journey = root.GetProperty("singleInvocation");
        var replaced = journey.GetProperty("replaced");
        Assert.Contains("Changed", replaced.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(replaced.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Contains(replaced.GetProperty("relationships").EnumerateArray(), item =>
            item.GetString() == "P:0:0:FormXObject");
        Assert.Equal(0, replaced.GetProperty("parentTreeIssueCount").GetInt64());

        var removed = journey.GetProperty("removed");
        Assert.DoesNotContain("Inside Form", removed.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(removed.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Contains(removed.GetProperty("relationships").EnumerateArray(), item =>
            item.GetString() == "P:0:0:FormXObject");
        Assert.Equal(0, removed.GetProperty("parentTreeIssueCount").GetInt64());

        var refusal = root.GetProperty("repeatedInvocation");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("OpenOrImport", refusal.GetProperty("stage").GetString());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-055", refusal.GetProperty("featureId").GetString());
        Assert.False(refusal.GetProperty("editedResultProduced").GetBoolean());

        var multipleMcr = root.GetProperty("multipleMcr");
        var multipleRelationships = multipleMcr.GetProperty("sourceRelationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Equal(new[] { "Figure:0:0:FormXObject", "Formula:0:1:FormXObject" }, multipleRelationships);

        var multipleReplace = multipleMcr.GetProperty("replace");
        var replacedText = multipleReplace.GetProperty("extractedText").GetString();
        Assert.Contains("Changed Figure", replacedText, StringComparison.Ordinal);
        Assert.Contains("Inside Formula", replacedText, StringComparison.Ordinal);
        Assert.True(multipleReplace.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(multipleRelationships, multipleReplace.GetProperty("relationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray());
        Assert.Equal(0, multipleReplace.GetProperty("parentTreeIssueCount").GetInt64());

        var multipleRemove = multipleMcr.GetProperty("remove");
        var removedText = multipleRemove.GetProperty("extractedText").GetString();
        Assert.Contains("Inside Figure", removedText, StringComparison.Ordinal);
        Assert.DoesNotContain("Inside Formula", removedText, StringComparison.Ordinal);
        Assert.True(multipleRemove.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(multipleRelationships, multipleRemove.GetProperty("relationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray());
        Assert.Equal(0, multipleRemove.GetProperty("parentTreeIssueCount").GetInt64());

        var nested = root.GetProperty("nestedInvocation");
        var nestedRelationships = nested.GetProperty("sourceRelationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Contains("P:0:0:FormXObject", nestedRelationships);
        var nestedReplace = nested.GetProperty("replace");
        Assert.Contains("Nested changed", nestedReplace.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(nestedReplace.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(nestedRelationships, nestedReplace.GetProperty("relationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray());
        Assert.Equal(0, nestedReplace.GetProperty("parentTreeIssueCount").GetInt64());
        var nestedRemove = nested.GetProperty("remove");
        Assert.DoesNotContain("Inside Form", nestedRemove.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(nestedRemove.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(nestedRelationships, nestedRemove.GetProperty("relationships").EnumerateArray()
            .Select(item => item.GetString()).ToArray());
        Assert.Equal(0, nestedRemove.GetProperty("parentTreeIssueCount").GetInt64());

        var taggedAncestor = root.GetProperty("taggedAncestor");
        Assert.True(taggedAncestor.GetProperty("refused").GetBoolean());
        Assert.Equal("ReplaceText", taggedAncestor.GetProperty("stage").GetString());
        Assert.Equal("UnsupportedFeature", taggedAncestor.GetProperty("code").GetString());
        Assert.Equal("PDF-055", taggedAncestor.GetProperty("featureId").GetString());
        Assert.True(taggedAncestor.GetProperty("structureUnchanged").GetBoolean());
        Assert.Contains("Inside Form", taggedAncestor.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
    }
}
