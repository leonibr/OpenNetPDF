using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class MultiWidgetTaggedButtonReplacementDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedFoundationShowsTaggedMultiWidgetCheckboxAndRadioReplacement(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget checkbox and radio replacement journey", page,
            StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/foundation?handler=MultiWidgetButtonReplacement&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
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

        var refusal = root.GetProperty("incompleteRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("originalFormRetained").GetBoolean());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.replace.checkbox", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("sample.replace.radio", json.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static void AssertJourney(JsonElement journey, string[] oldStates, string[] newStates)
    {
        var before = journey.GetProperty("before");
        Assert.Equal(1, before.GetProperty("fieldCount").GetInt32());
        Assert.Equal(2, before.GetProperty("widgetCount").GetInt32());
        Assert.Equal(2, before.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(4, before.GetProperty("normalAppearanceMcrCount").GetInt32());
        AssertStateMappings(before, oldStates);

        var afterReplacement = journey.GetProperty("afterReplacement");
        Assert.Equal(1, afterReplacement.GetProperty("fieldCount").GetInt32());
        Assert.Equal(2, afterReplacement.GetProperty("widgetCount").GetInt32());
        Assert.Equal(2, afterReplacement.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.True(afterReplacement.GetProperty("objectReferencesMatchCurrentWidgets").GetBoolean());
        Assert.Equal(0, afterReplacement.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Empty(afterReplacement.GetProperty("states").EnumerateArray());

        foreach (string stageName in new[] { "afterAssociation", "reopened" })
        {
            var stage = journey.GetProperty(stageName);
            Assert.Equal(1, stage.GetProperty("fieldCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("widgetCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("formObjectReferenceCount").GetInt32());
            Assert.True(stage.GetProperty("objectReferencesMatchCurrentWidgets").GetBoolean());
            Assert.Equal(4, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
            Assert.Equal(4, stage.GetProperty("distinctAppearanceStreamCount").GetInt32());
            AssertStateMappings(stage, newStates);
            Assert.Equal(1, stage.GetProperty("unrelatedNoteAssociationCount").GetInt32());
            Assert.Equal(1, stage.GetProperty("unrelatedTextAnnotationCount").GetInt32());
        }
        Assert.Equal(0, journey.GetProperty("reopened").GetProperty("validationIssueCount").GetInt32());
    }

    private static void AssertStateMappings(JsonElement stage, string[] expected)
        => Assert.Equal(expected, stage.GetProperty("states").EnumerateArray()
            .Select(item => $"{item.GetProperty("pageIndex").GetInt32()}:{item.GetProperty("annotationIndex").GetInt32()}:{item.GetProperty("state").GetString()}"));
}
