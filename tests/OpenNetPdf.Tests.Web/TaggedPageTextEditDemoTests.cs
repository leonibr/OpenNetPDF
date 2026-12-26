using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class TaggedPageTextEditDemoTests
{
    [Fact]
    public async Task SharedJourneyEditsOnlyUnassociatedRootTextAndPreservesStructure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/content/text", TestContext.Current.CancellationToken);
        Assert.Contains("Tagged-page text-edit journey", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/content/text?handler=TaggedStructure", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        Assert.True(root.GetProperty("control").GetProperty("structurePresent").GetBoolean());
        var loose = root.GetProperty("unassociatedRootText");
        var replaced = loose.GetProperty("replaced");
        Assert.Contains("Free", replaced.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Loose", replaced.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(replaced.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(0, replaced.GetProperty("parentTreeValidationIssueCount").GetInt64());

        var removed = loose.GetProperty("removed");
        Assert.DoesNotContain("Loose", removed.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(removed.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(0, removed.GetProperty("parentTreeValidationIssueCount").GetInt64());

        var mcid = root.GetProperty("singleMcidRootText");
        var taggedReplacement = mcid.GetProperty("replaced");
        Assert.Contains("Changed", taggedReplacement.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(taggedReplacement.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(0, taggedReplacement.GetProperty("parentTreeValidationIssueCount").GetInt64());
        var taggedRemoval = mcid.GetProperty("removed");
        Assert.DoesNotContain("Tagged", taggedRemoval.GetProperty("extractedText").GetString(), StringComparison.Ordinal);
        Assert.True(taggedRemoval.GetProperty("structureRelationshipsPreserved").GetBoolean());
        Assert.Equal(0, taggedRemoval.GetProperty("parentTreeValidationIssueCount").GetInt64());

        AssertRefusal(root.GetProperty("actualTextSelectionRefusal"));
        AssertRefusal(root.GetProperty("nestedSelectionRefusal"));
    }

    private static void AssertRefusal(JsonElement refusal)
    {
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-055", refusal.GetProperty("featureId").GetString());
        Assert.Equal("ReplaceText", refusal.GetProperty("operation").GetString());
    }
}
