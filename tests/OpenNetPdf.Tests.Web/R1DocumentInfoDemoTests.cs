using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R1DocumentInfoDemoTests
{
    [Fact]
    public async Task FixedMetadataJourneyReturnsSixExplicitFieldsAndThreePageBoxes()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-022?handler=Inspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal(3, root.GetProperty("pageCount").GetInt32());
        var info = root.GetProperty("documentInfo");
        Assert.Equal("I04 multipage Ω 😀", info.GetProperty("title").GetString());
        Assert.Equal("Example author", info.GetProperty("author").GetString());
        Assert.Equal("Fixed blank-page workflow", info.GetProperty("subject").GetString());
        Assert.Equal("blank,multipage", info.GetProperty("keywords").GetString());
        Assert.Equal("Measurement fixture", info.GetProperty("creator").GetString());
        Assert.Equal("Explicit sample value", info.GetProperty("producer").GetString());
        var pages = root.GetProperty("pages");
        Assert.Equal(3, pages.GetArrayLength());
        Assert.Equal(612, pages[0].GetProperty("mediaBox").GetProperty("right").GetDecimal());
        Assert.Equal(792, pages[0].GetProperty("mediaBox").GetProperty("top").GetDecimal());
        Assert.Equal(300, pages[1].GetProperty("mediaBox").GetProperty("right").GetDecimal());
        Assert.Equal(400, pages[1].GetProperty("mediaBox").GetProperty("top").GetDecimal());
        Assert.Equal(200, pages[2].GetProperty("mediaBox").GetProperty("right").GetDecimal());
        Assert.Equal(250, pages[2].GetProperty("mediaBox").GetProperty("top").GetDecimal());
    }

    [Fact]
    public async Task MetadataQuotaJourneyReturnsBoundedRefusalWithoutPdfOutput()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-022?handler=MetadataLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("The document information exceeds the sample limit.",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("inspect")]
    [InlineData("limit")]
    public void PreCancellationLeavesMetadataResponseUnpublished(string action)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new DocumentInformationModel { PageContext = new PageContext { HttpContext = context } };
        var error = Assert.ThrowsAny<OperationCanceledException>(() =>
        {
            if (action == "page") page.OnGet();
            else if (action == "inspect") page.OnGetInspect();
            else page.OnGetMetadataLimit();
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Null(page.Info);
        Assert.Empty(page.Pages);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }
}
