using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class TextExtractionDemoTests
{
    [Fact]
    public async Task FixedBoundedOutputRefusalReturnsOnlyExpectedTyped422()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=OutputLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", json.RootElement.GetProperty("code").GetString());
        Assert.Equal("PDF-080", json.RootElement.GetProperty("featureId").GetString());
        Assert.Equal("GetPageText", json.RootElement.GetProperty("operation").GetString());
        Assert.Equal("MaxTextCodeUnits", json.RootElement.GetProperty("limitName").GetString());
        Assert.False(json.RootElement.TryGetProperty("text", out _));
        Assert.False(json.RootElement.TryGetProperty("glyphs", out _));
    }

    [Fact]
    public async Task FixedFormsDemoShowsRootFallbackAndRepeatedSourceGlyphs()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=Forms",TestContext.Current.CancellationToken);
        Assert.Equal("application/json",response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("XAXA",json.RootElement.GetProperty("text").GetString());
        var glyphs = json.RootElement.GetProperty("glyphs");
        Assert.Equal(4,glyphs.GetArrayLength());
        Assert.Equal(11,glyphs[0].GetProperty("sourceObject").GetInt64());
        Assert.Equal(12,glyphs[1].GetProperty("sourceObject").GetInt64());
        Assert.Equal(53,glyphs[1].GetProperty("baseline").GetProperty("x").GetDouble(),8);
        Assert.Equal(624,glyphs[3].GetProperty("baseline").GetProperty("y").GetDouble(),8);
    }

    [Fact]
    public async Task FixedDetachedSearchReturnsOverlappingSourceGlyphAssociations()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=Search", TestContext.Current.CancellationToken);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ABABA", json.RootElement.GetProperty("text").GetString());
        var matches = json.RootElement.GetProperty("matches");
        Assert.Equal(2, matches.GetArrayLength());
        Assert.Equal(2, matches[1].GetProperty("utf16Start").GetInt32());
        Assert.Equal(new[] {2,3,4}, matches[1].GetProperty("glyphIndices").EnumerateArray().Select(v=>v.GetInt32()));
        Assert.Equal(72.64, matches[1].GetProperty("metricQuads")[2].GetProperty("topRight").GetProperty("x").GetDouble(),8);
    }

    [Theory]
    [InlineData("Operators", "ABHA B", 40, 700)]
    [InlineData("Transform", "A B", 176, 112)]
    public async Task FixedOperatorAndCTMExamplesReturnTheirDeclaredGeometry(string handler, string expected, double x, double y)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(expected, json.RootElement.GetProperty("text").GetString());
        var baseline = json.RootElement.GetProperty("glyphs")[0].GetProperty("baseline");
        Assert.Equal(x, baseline.GetProperty("x").GetDouble(), 8);
        Assert.Equal(y, baseline.GetProperty("y").GetDouble(), 8);
    }

    [Fact]
    public async Task FixedIdentityHSpacingShowsPrimaryDeclaredAdvance()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=Spacing", TestContext.Current.CancellationToken);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("A B", json.RootElement.GetProperty("text").GetString());
        Assert.Equal(46.84, json.RootElement.GetProperty("glyphs")[2].GetProperty("baseline").GetProperty("x").GetDouble(), 8);
    }

    [Fact]
    public async Task FixedRotatedMetricExtractionDemonstratesAffineTextMatrix()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=Rotate", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("H", json.RootElement.GetProperty("text").GetString());
        var glyph = json.RootElement.GetProperty("glyphs")[0];
        Assert.Equal(7.15, glyph.GetProperty("advance").GetProperty("y").GetDouble(), 8);
        Assert.Equal(30.8, glyph.GetProperty("metricQuad").GetProperty("topLeft").GetProperty("x").GetDouble(), 8);
    }

    [Fact]
    public async Task FixedLiteralExtractionReturnsDetachedTextAndMetricPositions()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-030?handler=Extract", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("H A!", json.RootElement.GetProperty("text").GetString());
        var glyph = json.RootElement.GetProperty("glyphs")[0];
        Assert.Equal(72, glyph.GetProperty("characterCode").GetInt32());
        Assert.Equal(40, glyph.GetProperty("baseline").GetProperty("x").GetDouble());
        Assert.Equal(700, glyph.GetProperty("baseline").GetProperty("y").GetDouble());
        Assert.Equal(7.15, glyph.GetProperty("advance").GetProperty("x").GetDouble(), 8);
    }
}
