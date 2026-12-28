using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultiWidgetTaggedTextAppearanceDemoTests
{
    [Theory(Skip = R1PausedStructureQuarantine.Reason)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedPageDemonstratesTaggedMultiWidgetTextAppearanceRoundTrip(bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget text-field journey", page, StringComparison.OrdinalIgnoreCase);
        using var response = await client.GetAsync(
            $"/structure/streams?handler=MultiWidgetText&asynchronous={asynchronous.ToString().ToLowerInvariant()}",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        foreach (string stageName in new[] { "before", "afterFill", "reopened" })
        {
            var stage = root.GetProperty(stageName);
            Assert.Equal(2, stage.GetProperty("fieldCount").GetInt32());
            Assert.Equal(3, stage.GetProperty("widgetCount").GetInt32());
            var owners = stage.GetProperty("formOwners").EnumerateArray().ToArray();
            var owner = Assert.Single(owners);
            Assert.Equal(2, owner.GetProperty("widgetCount").GetInt32());
            Assert.Equal(2, owner.GetProperty("normalAppearanceCount").GetInt32());
            Assert.True(owner.GetProperty("allDirectNormalAppearances").GetBoolean());
            Assert.True(owner.GetProperty("eachWidgetHasOneNormalAppearance").GetBoolean());
        }

        Assert.True(root.GetProperty("valueUpdated").GetBoolean());
        Assert.Equal("InvalidOperationException", root.GetProperty("mixedFieldRefusal").GetString());
        Assert.True(root.GetProperty("secondSaveBytes").GetInt64() > 0);
        Assert.DoesNotContain("sample.tagged-text-group", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sample.unrelated-button", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Before", body, StringComparison.Ordinal);
        Assert.DoesNotContain("After", body, StringComparison.Ordinal);
    }
}
