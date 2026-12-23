using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class MultiWidgetTaggedTextRemovalDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedFoundationShowsAtomicTaggedMultiWidgetTextRemoval(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget text removal journey", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/foundation?handler=MultiWidgetTextRemoval&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;

        AssertRelationships(root.GetProperty("before"), fieldCount: 1, widgets: 2,
            objectReferences: 2, appearanceMcrs: 2, emptyForm: false);
        Assert.True(root.GetProperty("before").GetProperty("normalAppearancesDirect").GetBoolean());
        Assert.True(root.GetProperty("before").GetProperty("eachWidgetHasOneAppearance").GetBoolean());
        Assert.Equal(2, root.GetProperty("before").GetProperty("distinctAppearanceStreamCount").GetInt32());
        foreach (string stageName in new[] { "after", "reopened" })
            AssertRelationships(root.GetProperty(stageName), fieldCount: 0, widgets: 0,
                objectReferences: 0, appearanceMcrs: 0, emptyForm: true);
        Assert.Equal(0, root.GetProperty("reopened").GetProperty("distinctAppearanceStreamCount").GetInt32());
        var refusal = root.GetProperty("incompleteRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("formRetained").GetBoolean());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.remove-cross-page-text", json.RootElement.GetRawText(), StringComparison.Ordinal);
        Assert.DoesNotContain("Fixed", json.RootElement.GetRawText(), StringComparison.Ordinal);
    }

    private static void AssertRelationships(JsonElement stage, int fieldCount, int widgets,
        int objectReferences, int appearanceMcrs, bool emptyForm)
    {
        Assert.Equal(fieldCount, stage.GetProperty("fieldCount").GetInt32());
        Assert.Equal(widgets, stage.GetProperty("widgetCount").GetInt32());
        Assert.Equal(objectReferences, stage.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(appearanceMcrs, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(appearanceMcrs == 0, stage.GetProperty("distinctAppearanceStreamCount").GetInt32() == 0);
        Assert.Equal(emptyForm, stage.GetProperty("emptyFormOwnerRetained").GetBoolean());
        Assert.Equal(1, stage.GetProperty("unrelatedNoteAssociationCount").GetInt32());
        Assert.Equal(1, stage.GetProperty("unrelatedTextAnnotationCount").GetInt32());
    }
}
