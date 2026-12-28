using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using OpenNetPdf.Samples.Web.Pages;

namespace OpenNetPdf.Tests.Web;

public sealed class BlankPageDemoTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreCancelledHandlerPropagatesCallerCancellationWithoutResult(bool limit)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new BlankPageModel { PageContext = new PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => limit ? page.OnGetLimit() : page.OnGetDownload());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task CatalogKeepsAllFeatureSectionsAndMatchesNavigation()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        var sections = System.Text.RegularExpressions.Regex.Matches(
            html,
            "<section id=\"(PDF-[0-9]{3})\".*?</section>",
            System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.Equal(48, sections.Count);
        Assert.Equal(48, sections.Select(section => section.Groups[1].Value).Distinct().Count());
        foreach (System.Text.RegularExpressions.Match section in sections)
        {
            Assert.Contains($"id=\"heading-{section.Groups[1].Value}\"", section.Value);
            Assert.Contains("Back to navigation", section.Value);
            Assert.Matches("<p>Status: (?:(?!</p>).)+</p>", section.Value);
        }
        Assert.DoesNotContain("All 48 capabilities are planned", html);
        var navigation = System.Text.RegularExpressions.Regex.Matches(html, "<li><a href=\"#(PDF-[0-9]{3})\".*?</li>");
        Assert.Equal(48, navigation.Count);
        foreach (System.Text.RegularExpressions.Match entry in navigation)
        {
            var section = sections.Single(section => section.Groups[1].Value == entry.Groups[1].Value);
            var status = System.Text.RegularExpressions.Regex.Match(section.Value, "<p>Status: (.*?)</p>").Groups[1].Value;
            var limitedDemo = System.Text.RegularExpressions.Regex.IsMatch(status, @"\blimited\b.*\bdemo\b",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Assert.Equal(limitedDemo, entry.Value.Contains("Limited demo"));
        }
    }

    [Fact]
    public async Task LimitReturnsOnlySafePlainTextError()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-003?handler=Limit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("The PDF could not be created within the output limit.",
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DownloadReturnsBoundedIndependentLetterPdfWithSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-003?handler=Download", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("blank-letter.pdf", response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Null(response.Content.Headers.ContentRange);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 4096);
        Assert.StartsWith("%PDF-1.7\n", System.Text.Encoding.ASCII.GetString(bytes));
        using var pdf = PdfPigDocument.Open(bytes);
        Assert.Equal(1, pdf.NumberOfPages);
        var box = pdf.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0, box.Left); Assert.Equal(0, box.Bottom);
        Assert.Equal(612, box.Right); Assert.Equal(792, box.Top);
    }

    [Fact]
    public async Task PageExplainsLimitedScopeAndNavigation()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-003", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("single blank page", html);
        Assert.Contains("612", html); Assert.Contains("792", html);
        Assert.Contains("?handler=Download", html);
        Assert.Contains("?handler=Limit", html);
        Assert.Contains("href=\"/\"", html);
        Assert.Contains("PdfDocumentBuilder.Create", html);
        Assert.Contains("remain planned", html);
    }
}
