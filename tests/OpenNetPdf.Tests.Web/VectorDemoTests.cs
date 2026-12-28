using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class VectorDemoTests
{
    [Fact]
    public async Task PageProvidesBoundedOfflinePreviewOfTheFixedPreset()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/images/vector-paths.png", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 24, 1048576);
        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        Assert.Equal(100, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(100, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
        // Pinned reference/product equality from the independently authored fixed preset.
        Assert.Equal("9951806BBDD9A6E20BAE9CFE9A5A5D7BE541B667A1B11C2303159568A5633E48",
            Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        var html = await client.GetStringAsync("/features/PDF-010", TestContext.Current.CancellationToken);
        Assert.Contains("src=\"/images/vector-paths.png\"", html);
        Assert.Contains("offline", html);
    }

    [Theory]
    [InlineData("Download")]
    [InlineData("Inspect")]
    [InlineData("CommandLimit")]
    public void PreCancelledHandlersPreserveExactCallerWithoutResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.VectorPathsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler switch
        {
            "Download" => page.OnGetDownload(), "Inspect" => page.OnGetInspect(), _ => page.OnGetCommandLimit()
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task CommandLimitReturnsOnlySpecificSafePlainTextFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-010?handler=CommandLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("The drawing exceeds the sample command limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InspectReportsOnlyDetachedLiteralGeometryWithSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-010?handler=Inspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Vector paths", root.GetProperty("preset").GetString());
        Assert.Equal(1, root.GetProperty("pageCount").GetInt32());
        var page = Assert.Single(root.GetProperty("pages").EnumerateArray());
        Assert.Equal(0, page.GetProperty("pageIndex").GetInt32());
        var box = page.GetProperty("mediaBox");
        Assert.Equal(0, box.GetProperty("left").GetDecimal()); Assert.Equal(0, box.GetProperty("bottom").GetDecimal());
        Assert.Equal(100, box.GetProperty("right").GetDecimal()); Assert.Equal(100, box.GetProperty("top").GetDecimal());
        Assert.False(root.TryGetProperty("operators", out _));
    }

    [Fact]
    public async Task DownloadReturnsBoundedIndependentVectorPdfWithSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-010?handler=Download", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("vector-paths.pdf", response.Content.Headers.ContentDisposition?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 65536);
        if (Environment.GetEnvironmentVariable("PDFLIBRARY_VECTOR_DEMO_CAPTURE") is { Length: > 0 } capture)
        {
            using var artifact = new FileStream(capture, FileMode.CreateNew, FileAccess.Write);
            await artifact.WriteAsync(bytes, TestContext.Current.CancellationToken);
        }
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var box = oracle.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom);
        Assert.Equal(100, box.Right); Assert.Equal(100, box.Top);
        Assert.NotEmpty(oracle.GetPage(1).Paths);
    }

    [Fact]
    public async Task FixedVectorPageExposesScopedPublicExampleAndHandlers()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-010", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("Vector paths", html);
        Assert.Contains("?handler=Download", html);
        Assert.Contains("?handler=Inspect", html);
        Assert.Contains("?handler=CommandLimit", html);
        Assert.Contains("CurveTo", html);
        Assert.Contains("EvenOdd", html);
        Assert.Contains("black", html);
    }
}
