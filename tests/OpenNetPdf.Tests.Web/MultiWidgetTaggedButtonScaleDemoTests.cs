using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultiWidgetTaggedButtonScaleDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedStreamsShowsPageLocalTaggedCheckboxAndRadioScaling(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget checkbox/radio scaling journey", page,
            StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            $"/structure/streams?handler=MultiWidgetButtonScale&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        AssertJourney(json.RootElement.GetProperty("checkbox"),
            new[] { "0:0:Off", "0:0:Enabled", "1:0:Off", "1:0:Enabled" });
        AssertJourney(json.RootElement.GetProperty("radio"),
            new[] { "0:0:Off", "0:0:First", "1:0:Off", "1:0:Second" });
        var refusal = json.RootElement.GetProperty("incompleteRefusal");
        Assert.True(refusal.GetProperty("refused").GetBoolean());
        Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
        Assert.Equal("PDF-041", refusal.GetProperty("featureId").GetString());
        Assert.True(refusal.GetProperty("structureUnchanged").GetBoolean());
        Assert.True(refusal.GetProperty("widgetBoundsUnchanged").GetBoolean());
    }

    private static void AssertJourney(JsonElement journey, string[] expectedStates)
    {
        var before = journey.GetProperty("before");
        Assert.Equal(2, before.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(4, before.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(4, before.GetProperty("distinctAppearanceStreamCount").GetInt32());
        AssertStateMappings(before, expectedStates);

        var originalBounds = Rectangles(before);
        var afterFirst = journey.GetProperty("afterFirstPage");
        var firstBounds = Rectangles(afterFirst);
        Assert.Equal(Scale(originalBounds[0]), firstBounds[0]);
        Assert.Equal(originalBounds[1], firstBounds[1]);
        AssertRelationships(afterFirst, expectedStates);

        var afterBoth = journey.GetProperty("afterBothPages");
        var bothBounds = Rectangles(afterBoth);
        Assert.Equal(Scale(originalBounds[0]), bothBounds[0]);
        Assert.Equal(Scale(originalBounds[1]), bothBounds[1]);
        AssertRelationships(afterBoth, expectedStates);
        var reopened = journey.GetProperty("reopened");
        Assert.Equal(bothBounds, Rectangles(reopened));
        AssertRelationships(reopened, expectedStates);
        Assert.Equal(0, reopened.GetProperty("validationIssueCount").GetInt32());
    }

    private static void AssertRelationships(JsonElement stage, string[] expectedStates)
    {
        Assert.Equal(2, stage.GetProperty("formObjectReferenceCount").GetInt32());
        Assert.Equal(4, stage.GetProperty("normalAppearanceMcrCount").GetInt32());
        Assert.Equal(4, stage.GetProperty("distinctAppearanceStreamCount").GetInt32());
        AssertStateMappings(stage, expectedStates);
        Assert.Equal(1, stage.GetProperty("unrelatedNoteAssociationCount").GetInt32());
        Assert.Equal(1, stage.GetProperty("unrelatedTextAnnotationCount").GetInt32());
    }

    private static void AssertStateMappings(JsonElement stage, string[] expected)
        => Assert.Equal(expected, stage.GetProperty("states").EnumerateArray()
            .Select(item => $"{item.GetProperty("pageIndex").GetInt32()}:{item.GetProperty("annotationIndex").GetInt32()}:{item.GetProperty("state").GetString()}"));

    private static (int Page, double Left, double Bottom, double Right, double Top)[] Rectangles(JsonElement stage)
        => stage.GetProperty("widgetRectangles").EnumerateArray().Select(item =>
            (item.GetProperty("page").GetInt32(), item.GetProperty("left").GetDouble(),
                item.GetProperty("bottom").GetDouble(), item.GetProperty("right").GetDouble(),
                item.GetProperty("top").GetDouble())).ToArray();

    private static (int Page, double Left, double Bottom, double Right, double Top) Scale(
        (int Page, double Left, double Bottom, double Right, double Top) rectangle)
        => (rectangle.Page, rectangle.Left * 0.5, rectangle.Bottom * 0.5,
            rectangle.Right * 0.5, rectangle.Top * 0.5);
}
