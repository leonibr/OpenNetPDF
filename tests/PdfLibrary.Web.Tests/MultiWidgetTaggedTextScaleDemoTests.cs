using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class MultiWidgetTaggedTextScaleDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedPageShowsAtomicCrossPageTaggedMultiWidgetTextScaling(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget text scaling journey", page, StringComparison.OrdinalIgnoreCase);
        using var response = await client.GetAsync(
            $"/structure/streams?handler=MultiWidgetTextScale&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        foreach (string stageName in new[] { "before", "afterFirstPage", "afterBothPages", "reopened" })
        {
            var stage = root.GetProperty(stageName);
            Assert.Equal(1, stage.GetProperty("fieldCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("widgetAssociationCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("normalAppearanceAssociationCount").GetInt32());
            Assert.True(stage.GetProperty("allNormalAppearancesDirect").GetBoolean());
            Assert.True(stage.GetProperty("eachWidgetHasOneAppearance").GetBoolean());
            Assert.Equal(2, stage.GetProperty("distinctAppearanceDomainCount").GetInt32());
            Assert.Equal(2, stage.GetProperty("widgetBounds").GetArrayLength());
        }

        var beforeBounds = root.GetProperty("before").GetProperty("widgetBounds").EnumerateArray().ToArray();
        var afterFirstBounds = root.GetProperty("afterFirstPage").GetProperty("widgetBounds").EnumerateArray().ToArray();
        var afterBothBounds = root.GetProperty("afterBothPages").GetProperty("widgetBounds").EnumerateArray().ToArray();
        Assert.Equal(40, beforeBounds[0].GetProperty("left").GetDouble());
        Assert.Equal(20, afterFirstBounds[0].GetProperty("left").GetDouble());
        Assert.Equal(beforeBounds[1].GetProperty("left").GetDouble(), afterFirstBounds[1].GetProperty("left").GetDouble());
        Assert.Equal(20, afterBothBounds[1].GetProperty("left").GetDouble());
        Assert.Equal(0, root.GetProperty("reopened").GetProperty("validationIssueCount").GetInt32());

        var refusal = root.GetProperty("incompleteAssociationRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
        Assert.DoesNotContain("sample.scale-text-group", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Before", body, StringComparison.Ordinal);
    }
}
