using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class MultipageDemoTests
{
    [Theory]
    [InlineData("Multipage")]
    [InlineData("Information")]
    [InlineData("Inspect")]
    [InlineData("Inheritance")]
    [InlineData("MetadataLimit")]
    public void PreCancelledNewHandlersPreserveExactCallerTokenWithoutResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var pageContext = new PageContext { HttpContext = context };
        var information = new DocumentInformationModel { PageContext = pageContext };
        var error = Assert.Throws<OperationCanceledException>(() =>
        {
            switch (handler)
            {
                case "Multipage": new BlankPageModel { PageContext = pageContext }.OnGetMultipage(); break;
                case "Information": information.OnGet(); break;
                case "Inspect": information.OnGetInspect(); break;
                case "Inheritance": new ReaderModel { PageContext = pageContext }.OnGetInheritance(); break;
                case "MetadataLimit": information.OnGetMetadataLimit(); break;
            }
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task MetadataLimitReturnsOnlySpecificSafePlainTextRejection()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-022?handler=MetadataLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("The document information exceeds the sample limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task InheritanceReturnsLiteralOrderedBoxesFromIndependentEmbeddedFixture()
    {
        using var fixture = typeof(Program).Assembly.GetManifestResourceStream("sample-inheritance.pdf");
        Assert.NotNull(fixture);
        using var bytes = new MemoryStream();
        await fixture.CopyToAsync(bytes, TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 16384);
        using (var independent = UglyToad.PdfPig.PdfDocument.Open(bytes.ToArray()))
        {
            Assert.Equal(3, independent.NumberOfPages);
            foreach (var (page, width, height) in new[] { (1, 612, 792), (2, 300, 400), (3, 200, 250) })
            {
                var box = independent.GetPage(page).MediaBox.Bounds;
                Assert.Equal(width, box.Right); Assert.Equal(height, box.Top); Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom);
            }
        }
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-001?handler=Inheritance&path=ignored.pdf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        AssertBoxes(json.RootElement);
    }

    [Fact]
    public async Task DocumentInformationInspectReturnsDetachedThreePageGeometryAndSixFields()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-022?handler=Inspect&path=ignored.pdf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        AssertSafeHeaders(response);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        AssertBoxes(json.RootElement);
        var info = json.RootElement.GetProperty("documentInfo");
        foreach (var (field, value) in new[] { ("title", "I04 multipage Ω 😀"), ("author", "Example author"), ("subject", "Fixed blank-page workflow"), ("keywords", "blank,multipage"), ("creator", "Measurement fixture"), ("producer", "Explicit sample value") }) Assert.Equal(value, info.GetProperty(field).GetString());
    }

    private static void AssertBoxes(System.Text.Json.JsonElement result)
    {
        Assert.Equal(3, result.GetProperty("pageCount").GetInt32());
        var boxes = result.GetProperty("pages").EnumerateArray().ToArray();
        Assert.Equal(3, boxes.Length);
        var dimensions = new[] { (612, 792), (300, 400), (200, 250) };
        for (var index = 0; index < boxes.Length; index++)
        {
            Assert.Equal(index, boxes[index].GetProperty("pageIndex").GetInt32());
            var box = boxes[index].GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
            Assert.Equal(dimensions[index].Item1, box.GetProperty("right").GetDouble()); Assert.Equal(dimensions[index].Item2, box.GetProperty("top").GetDouble());
        }
    }

    [Fact]
    public async Task DocumentInformationPageShowsSixActualUnicodeFieldsAndLifetimeExample()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-022", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        foreach (var value in new[] { "I04 multipage Ω 😀", "Example author", "Fixed blank-page workflow", "blank,multipage", "Measurement fixture", "Explicit sample value", "SetDocumentInfo", "GetDocumentInfo", "?handler=Inspect", "?handler=MetadataLimit" }) Assert.Contains(value, html);
        Assert.Contains("XMP", html);
    }

    [Fact]
    public async Task MultipageDownloadIsBoundedThreePagePdfWithSixLiteralInfoFields()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-003?handler=Multipage&count=999&path=ignored.pdf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("three-pages-with-info.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        AssertSafeHeaders(response);
        Assert.Null(response.Content.Headers.ContentRange);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 16384);
        using var document = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(3, document.NumberOfPages);
        foreach (var (index, width, height) in new[] { (1, 612, 792), (2, 300, 400), (3, 200, 250) })
        {
            var box = document.GetPage(index).MediaBox.Bounds;
            Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom); Assert.Equal(width, box.Right); Assert.Equal(height, box.Top);
        }
        Assert.Equal("I04 multipage Ω 😀", document.Information.Title);
        Assert.Equal("Example author", document.Information.Author);
        Assert.Equal("Fixed blank-page workflow", document.Information.Subject);
        Assert.Equal("blank,multipage", document.Information.Keywords);
        Assert.Equal("Measurement fixture", document.Information.Creator);
        Assert.Equal("Explicit sample value", document.Information.Producer);
    }

    private static void AssertSafeHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task WriterPageLinksFixedMultipageAndUnicodeInfoExample()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-003", TestContext.Current.CancellationToken);
        Assert.Contains("?handler=Multipage", html);
        Assert.Contains("three blank pages", html);
        Assert.Contains("/features/PDF-022", html);
    }
}
