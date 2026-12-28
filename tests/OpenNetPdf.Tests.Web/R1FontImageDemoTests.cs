using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages;
using UglyToad.PdfPig.Tokens;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Web;

public sealed class R1FontImageDemoTests
{
    private const string PrintableAscii = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

    [Theory]
    [InlineData("FontFullDownload", false, "font-full.pdf")]
    [InlineData("FontFullDownload", true, "font-full.pdf")]
    [InlineData("FontSubsetDownload", false, "font-subset.pdf")]
    [InlineData("FontSubsetDownload", true, "font-subset.pdf")]
    [InlineData("FontFullAsyncDownload", false, "font-full.pdf")]
    [InlineData("FontFullAsyncDownload", true, "font-full.pdf")]
    [InlineData("FontSubsetAsyncDownload", false, "font-subset.pdf")]
    [InlineData("FontSubsetAsyncDownload", true, "font-subset.pdf")]
    public async Task FullAndSubsetDownloadsPreserveTheLiteralSparseOrAsciiRecipe(
        string handler, bool ascii95, string filename)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var bytes = await Download(client, $"/features/PDF-012?handler={handler}&ascii95={ascii95}", filename, 1_048_576);
        var expected = ascii95 ? PrintableAscii : "H i:j;";
        var serialized = Encoding.Latin1.GetString(bytes);
        Assert.Contains("/FontFile2 ", serialized);
        if (handler.Contains("Subset", StringComparison.Ordinal))
            Assert.Matches(@"/BaseFont /[A-Z]{6}\+LibrarySubset-Regular", serialized);
        else
            Assert.Contains("/BaseFont /ABeeZee-Regular", serialized);
        using var oracle = PdfPigDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(expected, oracle.GetPage(1).Text);
        Assert.Equal(612, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, oracle.GetPage(1).MediaBox.Bounds.Top);
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, reader.PageCount);
        var text = reader.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, text.Text);
        Assert.Equal(ascii95 ? 95 : 6, text.Glyphs.Count);
    }

    [Theory]
    [InlineData("GrayDownload", "fixed-gray-jpeg.pdf", 1, 1, "DeviceGray")]
    [InlineData("RgbDownload", "fixed-rgb-jpeg.pdf", 1, 1, "DeviceRGB")]
    [InlineData("ReuseDownload", "fixed-reused-jpeg.pdf", 2, 2, "DeviceRGB")]
    [InlineData("SaveGray", "fixed-async-images.pdf", 1, 1, "DeviceGray")]
    [InlineData("SaveRgb", "fixed-async-images.pdf", 1, 1, "DeviceRGB")]
    [InlineData("SaveReuse", "fixed-async-images.pdf", 2, 2, "DeviceRGB")]
    public async Task JpegDownloadsPreserveDeclaredDimensionsColorAndRepeatedPlacements(
        string handler, string filename, int pages, int placements, string colorSpace)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var bytes = await Download(client, "/features/PDF-010?handler=" + handler, filename, 262_144);
        using var oracle = PdfPigDocument.Open(bytes);
        Assert.Equal(pages, oracle.NumberOfPages);
        for (var index = 1; index <= pages; index++)
        {
            var page = oracle.GetPage(index);
            Assert.Equal("", page.Text);
            Assert.Equal(placements, page.GetImages().Count());
            foreach (var image in page.GetImages())
            {
                Assert.Equal(64, image.WidthInSamples);
                Assert.Equal(64, image.HeightInSamples);
                Assert.Equal(NameToken.Create(colorSpace), image.ImageDictionary.Data[NameToken.ColorSpace]);
                Assert.Equal(NameToken.Create("DCTDecode"), image.ImageDictionary.Data[NameToken.Filter]);
                Assert.False(image.ImageDictionary.Data.ContainsKey(NameToken.Create("SMask")));
            }
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(pages, reader.PageCount);
        for (var index = 0; index < pages; index++)
            Assert.Empty(reader.GetPageText(index, cancellationToken: TestContext.Current.CancellationToken).Glyphs);
    }

    [Theory]
    [InlineData("Download", "rgba", "raw", 1, 1, true)]
    [InlineData("Download", "rgba", "flate", 1, 1, true)]
    [InlineData("Save", "rgba", "raw", 1, 1, true)]
    [InlineData("Save", "rgba", "flate", 1, 1, true)]
    [InlineData("Download", "gray-paeth", "flate", 1, 1, false)]
    [InlineData("Save", "gray-paeth", "flate", 1, 1, false)]
    [InlineData("Download", "reuse", "raw", 2, 2, true)]
    [InlineData("Save", "mixed", "flate", 1, 2, true)]
    public async Task PngDownloadsPreserveAlphaPlanesImageGeometryAndMixedText(
        string handler, string preset, string plane, int pages, int placements, bool hasAlpha)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var filename = handler == "Save" ? "fixed-async-png-images.pdf" : "fixed-png-images.pdf";
        var bytes = await Download(client,
            $"/features/PDF-014/png?handler={handler}&preset={preset}&plane={plane}", filename, 262_144);
        using var oracle = PdfPigDocument.Open(bytes);
        Assert.Equal(pages, oracle.NumberOfPages);
        for (var index = 1; index <= pages; index++)
        {
            var page = oracle.GetPage(index);
            Assert.Equal(preset == "mixed" ? "PNG JPEG H A!" : "", page.Text);
            var images = page.GetImages().ToArray();
            Assert.Equal(placements, images.Length);
            var png = images[0];
            Assert.Equal(4, png.WidthInSamples);
            Assert.Equal(2, png.HeightInSamples);
            Assert.Equal(hasAlpha, png.ImageDictionary.Data.ContainsKey(NameToken.Create("SMask")));
            Assert.Equal(plane == "flate", png.ImageDictionary.Data.ContainsKey(NameToken.Filter));
            if (plane == "flate")
                Assert.Equal(NameToken.FlateDecode, png.ImageDictionary.Data[NameToken.Filter]);
            if (preset == "mixed")
            {
                Assert.Equal(64, images[1].WidthInSamples);
                Assert.Equal(NameToken.Create("DCTDecode"), images[1].ImageDictionary.Data[NameToken.Filter]);
            }
        }
        using var source = new MemoryStream(bytes, writable: false);
        using var reader = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(pages, reader.PageCount);
        for (var index = 0; index < pages; index++)
            Assert.Equal(preset == "mixed" ? "PNG JPEG H A!" : "",
                reader.GetPageText(index, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    [Theory]
    [InlineData("SubsettingBudgetLimit", "The subset exceeds the fixed sample subset-byte limit.")]
    [InlineData("ByteLimit", "The font exceeds the sample input-byte limit.")]
    public async Task FontLimitsReturnOnlyTheirFixedSafeRefusals(string handler, string message)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-012?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        AssertSafeHeaders(response);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal(message, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/features/PDF-010", "PixelLimit", "PDF-080", "AddJpeg", "MaxPixels")]
    [InlineData("/features/PDF-010", "JpegInputLimit", "PDF-080", "AddJpegAsync", "MaxInputBytes")]
    [InlineData("/features/PDF-010", "ImageOutputLimit", "PDF-080", "SaveAsync", "MaxOutputBytes")]
    [InlineData("/features/PDF-014/png", "BadCrc", "PDF-014", "AddPng", null)]
    [InlineData("/features/PDF-014/png", "AsyncBadCrc", "PDF-014", "AddPngAsync", null)]
    [InlineData("/features/PDF-014/png", "PixelLimit", "PDF-080", "AddPng", "MaxPixels")]
    [InlineData("/features/PDF-014/png", "AsyncDecodedLimit", "PDF-080", "AddPngAsync", "MaxDecodedBytes")]
    [InlineData("/features/PDF-014/png", "OutputLimit", "PDF-080", "Save", "MaxOutputBytes")]
    [InlineData("/features/PDF-014/png", "AsyncOutputLimit", "PDF-080", "SaveAsync", "MaxOutputBytes")]
    public async Task ImageRefusalsPublishTypedDiagnosticsWithoutPartialPdf(
        string route, string handler, string feature, string operation, string? limit)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route + "?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        AssertSafeHeaders(response);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(feature, json.RootElement.GetProperty("featureId").GetString());
        Assert.Equal(operation, json.RootElement.GetProperty("operation").GetString());
        Assert.Equal(limit, json.RootElement.GetProperty("limitName").GetString());
    }

    [Theory]
    [InlineData("font-sync")]
    [InlineData("font-async")]
    [InlineData("jpeg-sync")]
    [InlineData("jpeg-async")]
    [InlineData("png-sync")]
    [InlineData("png-async")]
    public async Task PreCancelledPublicHandlersPreserveTokenWithoutPublishingHeadersOrBody(string recipe)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var pageContext = new PageContext { HttpContext = context };
        var fonts = new TrueTypeFontsModel { PageContext = pageContext };
        var jpeg = new VectorPathsModel { PageContext = pageContext };
        var png = new PngImagesModel { PageContext = pageContext };
        Task<IActionResult> Invoke() => recipe switch
        {
            "font-sync" => fonts.OnGetFontSubsetDownload(),
            "font-async" => fonts.OnGetFontSubsetAsyncDownload(),
            "jpeg-sync" => Task.FromResult(jpeg.OnGetRgbDownload()),
            "jpeg-async" => jpeg.OnGetSaveRgbAsync(),
            "png-sync" => Task.FromResult(png.OnGetDownload()),
            _ => png.OnGetSaveAsync()
        };
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(Invoke);
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static async Task<byte[]> Download(HttpClient client, string route, string filename, int limit)
    {
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
            Assert.Fail(route + "\n" + await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertSafeHeaders(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(filename, response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, limit);
        Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes, 0, Math.Min(8, bytes.Length)));
        return bytes;
    }

    private static void AssertSafeHeaders(HttpResponseMessage response)
    {
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.False(response.Headers.Contains("Accept-Ranges"));
    }
}
