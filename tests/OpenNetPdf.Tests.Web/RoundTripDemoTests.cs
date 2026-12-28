using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class RoundTripDemoTests
{
    [Fact]
    public void PreCancelledRoundTripPreservesCallerTokenWithoutResponse()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.BlankPageModel
        {
            PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context }
        };
        var error = Assert.Throws<OperationCanceledException>(() => page.OnGetRoundTrip());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task RoundTripDownloadIsBoundedIndependentLetterWithSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-003?handler=RoundTrip", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("roundtrip-letter.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Null(response.Content.Headers.ContentRange);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 4096);
        using var independent = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(1.7, independent.Version);
        Assert.False(independent.IsEncrypted);
        Assert.Equal(1, independent.NumberOfPages);
        var box = independent.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom);
        Assert.Equal(612, box.Right); Assert.Equal(792, box.Top);
    }

    [Fact]
    public async Task PageExplainsBoundedRoundTripUsingDetachedMetadata()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-003", TestContext.Current.CancellationToken);
        Assert.Contains("?handler=RoundTrip", html);
        Assert.Contains("separate builders", html);
        Assert.Contains("detached", html);
        Assert.Contains("PdfDocument.Open", html);
        Assert.Contains("GetPageInfo", html);
        Assert.Contains("4096", html);
        Assert.DoesNotContain("forms, parsing, import", html);
        Assert.DoesNotContain("href=\"/docs/", html);
    }
}
