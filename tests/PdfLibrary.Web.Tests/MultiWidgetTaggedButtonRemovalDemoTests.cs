using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class MultiWidgetTaggedButtonRemovalDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedFoundationShowsAtomicTaggedCheckboxAndRadioRemoval(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget checkbox and radio removal journey", page,
            StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/foundation?handler=MultiWidgetButtonRemoval&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        AssertCompleteJourney(root.GetProperty("checkbox"), new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" });
        AssertCompleteJourney(root.GetProperty("radio"), new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" });

        var refusal = root.GetProperty("incompleteRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("formRetained").GetBoolean());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.remove.checkbox", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("sample.remove.radio", json.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static void AssertCompleteJourney(JsonElement journey, string[] expectedStates)
    {
        var before = journey.GetProperty("before");
        Assert.Equal(1, before.GetProperty("fieldCount").GetInt32());
        Assert.Equal(2, before.GetProperty("widgetCount").GetInt32());
        Assert.Equal(2, before.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(4, before.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(4, before.GetProperty("distinctAppearanceStreamCount").GetInt32());
        Assert.Equal(expectedStates, before.GetProperty("states").EnumerateArray()
            .Select(item => $"{item.GetProperty("pageIndex").GetInt32()}:{item.GetProperty("annotationIndex").GetInt32()}:{item.GetProperty("state").GetString()}"));

        foreach (string stageName in new[] { "after", "reopened" })
        {
            var stage = journey.GetProperty(stageName);
            Assert.Equal(0, stage.GetProperty("fieldCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("widgetCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("formObjectReferenceCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
            Assert.Equal(0, stage.GetProperty("distinctAppearanceStreamCount").GetInt32());
            Assert.Empty(stage.GetProperty("states").EnumerateArray());
            Assert.True(stage.GetProperty("emptyFormOwnerRetained").GetBoolean());
            Assert.Equal(1, stage.GetProperty("unrelatedNoteAssociationCount").GetInt32());
            Assert.Equal(1, stage.GetProperty("unrelatedTextAnnotationCount").GetInt32());
        }
        Assert.Equal(0, journey.GetProperty("reopened").GetProperty("validationIssueCount").GetInt32());
    }
}
