using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultiWidgetTaggedButtonAppearanceDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedPageDemonstratesTaggedMultiWidgetButtonRoundTrip()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("tagged multi-widget checkbox/radio journey", page, StringComparison.OrdinalIgnoreCase);
        using var response = await client.GetAsync(
            "/structure/streams?handler=MultiWidgetButtons&asynchronous=true",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;

        foreach (string stageName in new[] { "before", "afterFill", "reopened" })
        {
            var stage = root.GetProperty(stageName);
            Assert.Equal(3, stage.GetProperty("fieldCount").GetInt32());
            Assert.Equal(5, stage.GetProperty("widgetCount").GetInt32());
            var owners = stage.GetProperty("formOwners").EnumerateArray().ToArray();
            Assert.Equal(2, owners.Length);
            Assert.All(owners, owner =>
            {
                Assert.Equal(2, owner.GetProperty("widgetCount").GetInt32());
                Assert.Equal(4, owner.GetProperty("normalStateStreamCount").GetInt32());
                Assert.True(owner.GetProperty("eachWidgetHasTwoNormalStates").GetBoolean());
            });
        }

        Assert.True(root.GetProperty("checkboxUpdated").GetBoolean());
        Assert.True(root.GetProperty("radioUpdated").GetBoolean());
        Assert.Equal("InvalidOperationException", root.GetProperty("mixedFieldRefusal").GetString());
        Assert.DoesNotContain("sample.checkbox-group", body, StringComparison.Ordinal);
        Assert.DoesNotContain("sample.radio-group", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Enabled", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Second", body, StringComparison.Ordinal);
    }
}
