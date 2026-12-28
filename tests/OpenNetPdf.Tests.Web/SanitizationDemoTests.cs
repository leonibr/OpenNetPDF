using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class SanitizationDemoTests
{
    public static IEnumerable<object[]> FixedRefusalControls =>
        SanitizationSample.Controls
            .Distinct(StringComparer.Ordinal)
            .Select(control => new object[] { control });

    [Fact]
    public async Task PageShowsOneJourneyAndRepresentativeRefusalForEachPolicy()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/sanitization", TestContext.Current.CancellationToken);

        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "<section aria-labelledby=").Count);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "handler=Report").Count);
        Assert.Equal(4, System.Text.RegularExpressions.Regex.Matches(html, "handler=Control").Count);
        Assert.Contains("Document metadata", html);
        Assert.Contains("Attachments and portfolios", html);
        Assert.Contains("Actions and scripts", html);
        Assert.Contains("Hidden content", html);
        Assert.DoesNotContain("I65-", html);
    }

    [Theory]
    [InlineData("Report", "journey", "hidden-unwidgeted-text-field-bounded-chain-removal")]
    [InlineData("Control", "control", "hidden-text-annotation-extra-owner-unsupported")]
    public async Task ExhaustiveFixedProfilesAreNotExposedAsSampleHandlers(string handler, string parameter, string profile)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            $"/sanitization?handler={handler}&{parameter}=" + Uri.EscapeDataString(profile),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [MemberData(nameof(FixedRefusalControls))]
    public async Task EveryFixedRefusalControlProducesItsExpectedSafeDiagnostic(string control)
    {
        var result = await SanitizationSample.Control(
            control,
            asynchronous: true,
            token: TestContext.Current.CancellationToken);
        var json = JsonSerializer.SerializeToElement(result);

        Assert.Equal(control, json.GetProperty("control").GetString());
        Assert.Equal(SanitizationSample.Status, json.GetProperty("status").GetString());
    }
}
