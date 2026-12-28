using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultiWidgetTaggedButtonTailReplacementDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedFoundationShowsTaggedButtonPrefixAndUntaggedTail(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget checkbox and radio tail-add journey", page,
            StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/foundation?handler=MultiWidgetButtonTailReplacement&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        AssertJourney(root.GetProperty("checkbox"),
            new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" },
            new[] { "0:0:Off", "0:0:Active", "1:0:Off", "1:0:Active" });
        AssertJourney(root.GetProperty("radio"),
            new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" },
            new[] { "0:0:Off", "0:0:Primary", "1:0:Off", "1:0:Secondary" });

        var refusal = root.GetProperty("truncationRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.Equal(2, refusal.GetProperty("originalWidgetCount").GetInt32());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.tail.checkbox", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("sample.tail.radio", json.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static void AssertJourney(JsonElement journey, string[] oldStates, string[] newStates)
    {
        var before = journey.GetProperty("before");
        Assert.Equal(2, before.GetProperty("widgetCount").GetInt32());
        Assert.Equal(2, before.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(4, before.GetProperty("normalAppearanceMcrCount").GetInt32());
        AssertStates(before, oldStates);

        var afterReplacement = journey.GetProperty("afterReplacement");
        Assert.Equal(3, afterReplacement.GetProperty("widgetCount").GetInt32());
        Assert.Equal(2, afterReplacement.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.True(afterReplacement.GetProperty("retainedPrefixReferencesMatch").GetBoolean());
        Assert.Equal(1, afterReplacement.GetProperty("tailWidgetCount").GetInt32());
        Assert.Equal(0, afterReplacement.GetProperty("tailObjectReferenceCount").GetInt32());
        Assert.Equal(0, afterReplacement.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(0, afterReplacement.GetProperty("tailAppearanceMcrCount").GetInt32());

        foreach (string stageName in new[] { "afterAssociation", "reopened" })
        {
            var stage = journey.GetProperty(stageName);
            Assert.Equal(3, stage.GetProperty("widgetCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("formObjectReferenceCount").GetInt32());
            Assert.True(stage.GetProperty("retainedPrefixReferencesMatch").GetBoolean());
            Assert.Equal(1, stage.GetProperty("tailWidgetCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("tailObjectReferenceCount").GetInt32());
            Assert.Equal(4, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("tailAppearanceMcrCount").GetInt32());
            Assert.Equal(4, stage.GetProperty("distinctAppearanceStreamCount").GetInt32());
            AssertStates(stage, newStates);
            Assert.Equal(1, stage.GetProperty("unrelatedNoteAssociationCount").GetInt32());
            Assert.Equal(1, stage.GetProperty("unrelatedTextAnnotationCount").GetInt32());
        }
        Assert.Equal(0, journey.GetProperty("reopened").GetProperty("validationIssueCount").GetInt32());
    }

    private static void AssertStates(JsonElement stage, string[] expected)
        => Assert.Equal(expected, stage.GetProperty("states").EnumerateArray()
            .Select(item => $"{item.GetProperty("pageIndex").GetInt32()}:{item.GetProperty("annotationIndex").GetInt32()}:{item.GetProperty("state").GetString()}"));
}
