using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultiWidgetTaggedTextReplacementDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedFoundationShowsTaggedMultiWidgetTextReplacement(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget text replacement journey", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/foundation?handler=MultiWidgetTextReplacement&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;

        AssertRelationships(root.GetProperty("before"), fields: 1, widgets: 2,
            objectReferences: 2, appearanceMcrs: 2);
        AssertRelationships(root.GetProperty("afterReplacement"), fields: 1, widgets: 2,
            objectReferences: 2, appearanceMcrs: 0);
        AssertRelationships(root.GetProperty("afterReassociation"), fields: 1, widgets: 2,
            objectReferences: 2, appearanceMcrs: 2);
        AssertRelationships(root.GetProperty("reopened"), fields: 1, widgets: 2,
            objectReferences: 2, appearanceMcrs: 2);
        foreach (string stageName in new[] { "before", "afterReplacement", "afterReassociation", "reopened" })
        {
            Assert.True(root.GetProperty(stageName).GetProperty("objectReferencesMatchCurrentWidgets").GetBoolean());
            Assert.Equal(1, root.GetProperty(stageName).GetProperty("unrelatedNoteAssociationCount").GetInt32());
            Assert.Equal(1, root.GetProperty(stageName).GetProperty("unrelatedTextAnnotationCount").GetInt32());
        }
        var refusal = root.GetProperty("incompleteRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("originalFormRetained").GetBoolean());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.replace-cross-page-text", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("Original", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("New value", json.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static void AssertRelationships(JsonElement stage, int fields, int widgets,
        int objectReferences, int appearanceMcrs)
    {
        Assert.Equal(fields, stage.GetProperty("fieldCount").GetInt32());
        Assert.Equal(widgets, stage.GetProperty("widgetCount").GetInt32());
        Assert.Equal(objectReferences, stage.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(appearanceMcrs, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(appearanceMcrs, stage.GetProperty("distinctAppearanceStreamCount").GetInt32());
        Assert.Equal(appearanceMcrs != 0, stage.GetProperty("eachWidgetHasOneAppearance").GetBoolean());
    }
}
