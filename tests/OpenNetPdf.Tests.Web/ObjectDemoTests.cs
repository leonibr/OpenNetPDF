using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class ObjectDemoTests
{
    [Theory]
    [InlineData("ObjectInspect")]
    [InlineData("ObjectIndexRefusal")]
    public void PreCancelledHandlersPreserveExactCallerAndEmitNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.FlateStreamsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler == "ObjectInspect" ? page.OnGetObjectInspect() : page.OnGetObjectIndexRefusal());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("ordinary-small", 544, "A4BF221C465AB2933635164CC6B50FA2D731AE42E66A113A9158950205803A6C")]
    [InlineData("object-small", 593, "E874557C13612158676AA90953E4C52BD5A89EA964B1439DF9852084B78359DD")]
    [InlineData("flate-small", 574, "D261B6C3E653D56AC56747AB2980AD162C3FA16827907BC016F93C437ACA42E9")]
    public void FixedInputsRetainIndependentTitleGeometrySquareAndEightEntryAdmission(string profile, int length, string hash)
    {
        var bytes = Read(profile);
        Assert.Equal(length, bytes.Length);
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        var literal = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("stream\n10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\nendstream", literal);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("object stream", oracle.Information.Title); Assert.Single(oracle.GetPage(1).Paths);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        using var source = new MemoryStream(bytes, writable: false);
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxIndirectObjects = 8, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken))
        {
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
            Assert.Equal("object stream", reader.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        }
        source.Position = 0;
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxIndirectObjects = 7 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxIndirectObjects", error.LimitName); Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    [Fact]
    public void MalformedInputChangesOnlyRequiredPageMemberIndexToContainerCount()
    {
        var original = Read("object-small"); var malformed = Read("index-refusal");
        Assert.Equal(593, malformed.Length);
        Assert.Equal("4247694D25BB089ED9BFF5C8F0BAC9D9F47AA9D2BEB94509657E43146024394D", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(malformed)));
        Assert.Equal(new[] { 526 }, Enumerable.Range(0, original.Length).Where(i => original[i] != malformed[i]));
        Assert.Equal(1, original[526]); Assert.Equal(3, malformed[526]);
        using var source = new MemoryStream(malformed, writable: false);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 65536, LeaveOpen = true }, TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
    }

    private static byte[] Read(string profile)
    {
        using var resource = typeof(OpenNetPdf.Samples.Web.Pages.FlateStreamsModel).Assembly.GetManifestResourceStream("sample-object/object-measurement-" + profile + ".pdf");
        Assert.NotNull(resource); var bytes = new byte[resource.Length]; resource.ReadExactly(bytes);
        Assert.Equal(-1, resource.ReadByte()); return bytes;
    }

    [Fact]
    public async Task HtmlLinksObjectInspectionAndMalformedIndexWithPublicDetachedUsage()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Contains("handler=ObjectInspect", html); Assert.Contains("handler=ObjectIndexRefusal", html);
        Assert.Contains("Compressed objects", html); Assert.Contains("GetDocumentInfo", html);
        Assert.Contains("bounded object-stream values", html);
        Assert.DoesNotContain("Object streams and incremental revisions remain unsupported", html);
        Assert.Contains("/images/compressed-square.png", html);
    }

    [Fact]
    public async Task InvalidRequiredMemberReturnsOnlyTheTypedSafePlainTextRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=ObjectIndexRefusal", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("The PDF contains an invalid object-stream member reference.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task InspectReturnsDetachedTitleAndGeometryForThreeObjectRepresentations()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=ObjectInspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Compressed objects", json.RootElement.GetProperty("preset").GetString());
        var inputs = json.RootElement.GetProperty("inputs").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Ordinary objects", "Unfiltered object stream", "Flate object stream" }, inputs.Select(x => x.GetProperty("label").GetString()));
        foreach (var input in inputs)
        {
            Assert.Equal(1, input.GetProperty("pageCount").GetInt32());
            var box = input.GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDecimal()); Assert.Equal(0, box.GetProperty("bottom").GetDecimal());
            Assert.Equal(100, box.GetProperty("right").GetDecimal()); Assert.Equal(100, box.GetProperty("top").GetDecimal());
            Assert.Equal("object stream", input.GetProperty("info").GetProperty("title").GetString());
            foreach (var field in new[] { "author", "subject", "keywords", "creator", "producer" })
                Assert.Null(input.GetProperty("info").GetProperty(field).GetString());
        }
    }
}
