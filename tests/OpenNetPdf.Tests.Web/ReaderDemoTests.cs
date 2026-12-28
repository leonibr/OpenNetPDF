using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class ReaderDemoTests
{
    [Theory]
    [InlineData("Inspect")]
    [InlineData("Malformed")]
    [InlineData("Limit")]
    public void PreCancelledReaderHandlersPreserveCallerTokenWithoutResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new ReaderModel { PageContext = new PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler switch
        {
            "Inspect" => page.OnGetInspect(),
            "Malformed" => page.OnGetMalformed(),
            "Limit" => page.OnGetLimit(),
            _ => throw new ArgumentException(nameof(handler))
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task InputLimitReturnsOnlySafePlainTextRejection()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-001?handler=Limit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        Assert.Equal("The PDF example exceeds the input limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task MalformedReturnsOnlySafePlainTextRejection()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-001?handler=Malformed", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        Assert.Equal("The PDF example could not be read.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InspectReturnsOnlyDetachedLiteralLetterMetadata()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-001?handler=Inspect&path=ignored.pdf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(new[] { "pageCount", "pageIndex", "mediaBox" }, json.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, json.RootElement.GetProperty("pageCount").GetInt32());
        Assert.Equal(0, json.RootElement.GetProperty("pageIndex").GetInt32());
        var box = json.RootElement.GetProperty("mediaBox");
        Assert.Equal(new[] { "left", "bottom", "right", "top" }, box.EnumerateObject().Select(p => p.Name));
        Assert.Equal(0, box.GetProperty("left").GetDouble());
        Assert.Equal(0, box.GetProperty("bottom").GetDouble());
        Assert.Equal(612, box.GetProperty("right").GetDouble());
        Assert.Equal(792, box.GetProperty("top").GetDouble());
    }

    private static void AssertSafeHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task ReaderPageExplainsFixedScopeAndPublicLifetime()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-001", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("one blank Letter page", html);
        Assert.Contains("PDF 1.7", html);
        Assert.Contains("classic xref", html);
        Assert.Contains("id=\"limits\"", html);
        Assert.Contains("?handler=Inspect", html);
        Assert.Contains("?handler=Malformed", html);
        Assert.Contains("?handler=Limit", html);
        Assert.Contains("href=\"/features/PDF-003\"", html);
        Assert.Contains("href=\"/\"", html);
        Assert.Contains("PdfDocument.Open", html);
        Assert.Contains("source.Position = 0", html);
        Assert.Contains("info.MediaBox", html);
        Assert.Contains("No uploads", html);
        Assert.Contains("remain planned", html);
    }
}
