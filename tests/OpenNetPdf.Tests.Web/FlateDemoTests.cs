using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class FlateDemoTests
{
    [Fact]
    public async Task OfflinePreviewServesTheAcceptedLiteralSquareAsset()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/images/compressed-square.png", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 24, 1048576);
        Assert.Equal("1067320796B829000E66C98DCB662421BB0C5B2377E4A9FF0F4DB639A1A43019", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        Assert.Equal(100, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(100, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
        var html = await client.GetStringAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Contains("src=\"/images/compressed-square.png\"", html);
    }
    [Theory]
    [InlineData("Download")]
    [InlineData("Inspect")]
    [InlineData("DecodedLimit")]
    public void PreCancelledHandlersPreserveExactCallerAndEmitNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.FlateStreamsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler switch
        {
            "Download" => page.OnGetDownload(), "Inspect" => page.OnGetInspect(), _ => page.OnGetDecodedLimit()
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("square-tiff2", 2)]
    [InlineData("square-png10", 10)]
    [InlineData("square-png11", 11)]
    [InlineData("square-png12", 12)]
    [InlineData("square-png13", 13)]
    [InlineData("square-png14", 14)]
    [InlineData("square-png15", 15)]
    public void FixedServerPredictorsDecodeIndependentLiteralAndRequireSixOperators(string name, int predictor)
    {
        using var resource = typeof(OpenNetPdf.Samples.Web.Pages.FlateStreamsModel).Assembly.GetManifestResourceStream("sample-flate/" + name + ".pdf");
        Assert.NotNull(resource); Assert.InRange(resource.Length, 1, 4096);
        var bytes = new byte[(int)resource.Length]; resource.ReadExactly(bytes);
        var text = System.Text.Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf("\nstream\n", StringComparison.Ordinal) + 8;
        var length = int.Parse(text[..start].Split("/Length ", StringSplitOptions.None)[^1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        var parameters = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>
        {
            [UglyToad.PdfPig.Tokens.NameToken.Predictor] = new UglyToad.PdfPig.Tokens.NumericToken(predictor),
            [UglyToad.PdfPig.Tokens.NameToken.Colors] = new UglyToad.PdfPig.Tokens.NumericToken(1),
            [UglyToad.PdfPig.Tokens.NameToken.BitsPerComponent] = new UglyToad.PdfPig.Tokens.NumericToken(8),
            [UglyToad.PdfPig.Tokens.NameToken.Columns] = new UglyToad.PdfPig.Tokens.NumericToken(3)
        });
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>
        {
            [UglyToad.PdfPig.Tokens.NameToken.DecodeParms] = parameters,
            [UglyToad.PdfPig.Tokens.NameToken.Filter] = UglyToad.PdfPig.Tokens.NameToken.FlateDecode
        });
        var decoded = new UglyToad.PdfPig.Filters.FlateFilter().Decode(bytes.AsMemory(start, length), dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0);
        Assert.Equal("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n", System.Text.Encoding.ASCII.GetString(decoded.Span));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken))
            Assert.Equal(100, reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox.Right);
        source.Position = 0;
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
    }
    [Fact]
    public async Task DecodedLimitReturnsOnlyTheSpecificSafePlainTextRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=DecodedLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("The PDF exceeds the sample decoded-data limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
    [Fact]
    public async Task InspectReportsDetachedGeometryForPlainTiffAndAllSixPngDeclarations()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=Inspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Compressed vector paths", root.GetProperty("preset").GetString());
        Assert.Equal(1, root.GetProperty("pageCount").GetInt32());
        Assert.Equal(new[] { "Plain Flate", "TIFF2", "PNG10", "PNG11", "PNG12", "PNG13", "PNG14", "PNG15" },
            root.GetProperty("supportedInputs").EnumerateArray().Select(x => x.GetString()));
        var results = root.GetProperty("inputs").EnumerateArray().ToArray(); Assert.Equal(8, results.Length);
        foreach (var input in results)
        {
            Assert.Equal(1, input.GetProperty("pageCount").GetInt32());
            var box = input.GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDecimal()); Assert.Equal(0, box.GetProperty("bottom").GetDecimal());
            Assert.Equal(100, box.GetProperty("right").GetDecimal()); Assert.Equal(100, box.GetProperty("top").GetDecimal());
        }
        Assert.False(root.TryGetProperty("operators", out _));
    }
    [Fact]
    public async Task DownloadReturnsBoundedFlateSquareWithIndependentGeometryAndSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=Download", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("compressed-vector.pdf", response.Content.Headers.ContentDisposition?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 65536);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        var page = oracle.GetPage(1);
        Assert.Equal(0, page.MediaBox.Bounds.Left); Assert.Equal(0, page.MediaBox.Bounds.Bottom);
        Assert.Equal(100, page.MediaBox.Bounds.Right); Assert.Equal(100, page.MediaBox.Bounds.Top);
        Assert.Single(page.Paths);
        var text = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Filter /FlateDecode", text);
        var start = text.IndexOf("\nstream\n", StringComparison.Ordinal) + 8;
        var lengthText = text[..start].Split("/Length ", StringSplitOptions.None)[^1].Split(' ')[0];
        var length = int.Parse(lengthText, System.Globalization.CultureInfo.InvariantCulture);
        using var member = new MemoryStream(bytes, start, length, writable: false);
        using var decoder = new System.IO.Compression.ZLibStream(member, System.IO.Compression.CompressionMode.Decompress);
        var decoded = new byte[37]; var count = 0;
        while (count < decoded.Length)
        {
            var read = decoder.Read(decoded.AsSpan(count)); if (read == 0) break; count += read;
        }
        Assert.Equal(36, count);
        Assert.Equal("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n", System.Text.Encoding.ASCII.GetString(decoded, 0, count));
    }
    [Fact]
    public async Task CompressionPageProvidesFixedDownloadInspectionAndLimitExamples()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("/features/PDF-002?handler=Download", html);
        Assert.Contains("/features/PDF-002?handler=Inspect", html);
        Assert.Contains("/features/PDF-002?handler=DecodedLimit", html);
    }
}
