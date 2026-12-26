using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class XrefDemoTests
{
    [Theory]
    [InlineData("XrefInspect")]
    [InlineData("XrefLimit")]
    public void PreCancelledHandlersPreserveExactCallerAndEmitNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.FlateStreamsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler == "XrefInspect" ? page.OnGetXrefInspect() : page.OnGetXrefLimit());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("classic-small", 593, "B0A9DC349E1F7AA25D1EDBE17B6F56A09DBFB4FDE1A147051B7AF34DCFD1CD62")]
    [InlineData("xref-small", 531, "7B0C6DCAB3D32D58986754992A946E9402F6569C3571CCEC46CFD3907DB62262")]
    [InlineData("flate-small", 538, "CBEFCBD67E663B51D5B0266FD4D0D6BCFB21AD9014F2C50AC7EAB16209221196")]
    public void FixedIndexesRetainIndependentSquareTitleAndExactSevenEntryAdmission(string profile, int length, string hash)
    {
        using var resource = typeof(OpenNetPdf.Samples.Web.Pages.FlateStreamsModel).Assembly.GetManifestResourceStream("sample-xref/measurement-" + profile + ".pdf");
        Assert.NotNull(resource); Assert.Equal(length, resource.Length);
        var bytes = new byte[length]; resource.ReadExactly(bytes);
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        Assert.Contains("stream\n10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\nendstream", System.Text.Encoding.Latin1.GetString(bytes));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("xref index", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes, writable: false);
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxIndirectObjects = 7, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken))
            Assert.Equal("xref index", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        source.Position = 0;
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxIndirectObjects = 6 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Open", error.Operation); Assert.Equal("MaxIndirectObjects", error.LimitName);
        source.Position = 0;
        var operators = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxIndirectObjects = 7, MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", operators.LimitName);
    }

    [Fact]
    public async Task HtmlLinksBothIndexHandlersAndExplainsStandaloneSupport()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Contains("handler=XrefInspect", html); Assert.Contains("handler=XrefLimit", html);
        Assert.Contains("Standalone xref indexes", html); Assert.Contains("GetDocumentInfo", html);
        Assert.Contains("Latest incremental and hybrid values are demonstrated below; encrypted bootstrap remains unsupported", html);
    }

    [Fact]
    public async Task EntryLimitReturnsOnlyTheSpecificSafePlainTextRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=XrefLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("The PDF exceeds the sample index-entry limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task InspectReturnsDetachedTitleAndGeometryForThreeEquivalentIndexes()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=XrefInspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var inputs = json.RootElement.GetProperty("inputs").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Classic xref", "Unfiltered xref stream", "Flate xref stream" }, inputs.Select(x => x.GetProperty("label").GetString()));
        foreach (var input in inputs)
        {
            Assert.Equal(1, input.GetProperty("pageCount").GetInt32());
            var box = input.GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDecimal()); Assert.Equal(0, box.GetProperty("bottom").GetDecimal());
            Assert.Equal(100, box.GetProperty("right").GetDecimal()); Assert.Equal(100, box.GetProperty("top").GetDecimal());
            Assert.Equal("xref index", input.GetProperty("info").GetProperty("title").GetString());
            Assert.Null(input.GetProperty("info").GetProperty("author").GetString());
        }
    }
}
