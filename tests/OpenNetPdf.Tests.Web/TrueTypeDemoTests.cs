using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;
using UglyToad.PdfPig.Tokens;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Web;

public sealed class TrueTypeDemoTests
{
    [Theory]
    [InlineData("printable-latin.png", "510D5D9291CC688317AB0CC21E7B3F33F7A9149825FBB2E9FE993E88C3AAAB1D")]
    [InlineData("text-state-page1.png", "36BCB039B05C1DB48AAA2F7226FD99369ACED7A15D0384797E6C6FB5729BC89D")]
    [InlineData("text-state-page2.png", "C989786C349F11B7A5AF75384E755921D91954759323B1679E0AB1BE79B9E17E")]
    [InlineData("text-state-page3.png", "6EB2FCE77666FDC515F9F86AA0D592DDFF2E30C42B1A9B86D8EED685947ED6B6")]
    public async Task FixedOfflinePreviewHasTheExactReviewedImage(string name, string hash)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/images/" + name, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        Assert.Equal(612, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(792, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
    }

    [Theory]
    [InlineData("Download")]
    [InlineData("FlateDownload")]
    [InlineData("Describe")]
    [InlineData("RepertoireRefusal")]
    [InlineData("ByteLimit")]
    [InlineData("TextDownload")]
    [InlineData("TextFlateDownload")]
    public void PreCancellationPreservesExactTokenAndProducesNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var pageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context };
        var fonts = new OpenNetPdf.Samples.Web.Pages.TrueTypeFontsModel { PageContext = pageContext };
        var vectors = new OpenNetPdf.Samples.Web.Pages.VectorPathsModel { PageContext = pageContext };
        var error = Assert.Throws<OperationCanceledException>(() => handler switch
        {
            "Download" => fonts.OnGetDownload(), "FlateDownload" => fonts.OnGetFlateDownload(),
            "Describe" => fonts.OnGetDescribe(), "RepertoireRefusal" => fonts.OnGetRepertoireRefusal(),
            "ByteLimit" => fonts.OnGetByteLimit(), "TextDownload" => vectors.OnGetTextDownload(),
            _ => vectors.OnGetTextFlateDownload()
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    [Fact]
    public async Task VectorPageExposesTextStateActionsAndMatchingOfflinePreviews()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-010", TestContext.Current.CancellationToken);
        Assert.Contains("?handler=TextDownload", html);
        Assert.Contains("?handler=TextFlateDownload", html);
        for (var page = 1; page <= 3; page++) Assert.Contains("/images/text-state-page" + page + ".png", html);
        Assert.Contains("DrawText", html);
        Assert.Contains("RestoreGraphicsState", html);
        Assert.DoesNotContain("Text, color and images are planned", html);
        Assert.Contains("?handler=Inspect", html);
    }

    [Fact]
    public async Task OwnOriginFontAndLicenseKeepExactApprovedBytesAndSafeTypes()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/fonts/abeezee-regular.ttf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("font/ttf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(46016, bytes.Length);
        Assert.Equal("2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var license = await client.GetAsync("/fonts/abeezee-OFL.txt", TestContext.Current.CancellationToken);
        Assert.Equal("text/plain", license.Content.Headers.ContentType?.MediaType);
        var notice = await license.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal("F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(notice)));
        Assert.Contains("SIL OPEN FONT LICENSE", System.Text.Encoding.UTF8.GetString(notice));
    }

    [Fact]
    public async Task FontPageLabelsBrowserAndPdfPreviewsAndExposesAllFixedActions()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-012", TestContext.Current.CancellationToken);
        foreach (var handler in new[] { "Download", "FlateDownload", "Describe", "RepertoireRefusal", "ByteLimit" })
            Assert.Contains("?handler=" + handler, html);
        Assert.Contains("@font-face", html);
        Assert.Contains("document.fonts.load", html);
        Assert.Contains("face.status === 'loaded'", html);
        Assert.Contains("Browser font preview", html);
        Assert.Contains("Offline PDF preview", html);
        Assert.Contains("browser preview unavailable", html);
        Assert.Contains("/fonts/abeezee-OFL.txt", html);
        Assert.Contains("DrawText", html);
        Assert.Contains("ToUnicode", html);
        Assert.Contains("No shaping", html);
    }

    [Theory]
    [InlineData("TextDownload", "product-none.pdf")]
    [InlineData("TextFlateDownload", "product-flate.pdf")]
    public async Task VectorPageTextDownloadMatchesTheReviewedStateRecipe(string handler, string fixture)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-010?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var environment = (Microsoft.AspNetCore.Hosting.IWebHostEnvironment)factory.Services.GetService(typeof(Microsoft.AspNetCore.Hosting.IWebHostEnvironment))!;
        var root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "../.."));
        Assert.True(File.Exists(Path.Combine(root, "Directory.Build.props")));
        var expected = File.ReadAllBytes(Path.Combine(root, "tests/fixtures", fixture));
        AssertReviewedRecipe(expected, bytes);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(3, oracle.NumberOfPages);
        Assert.Equal(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~", oracle.GetPage(1).Text);
        Assert.Contains("After vector", oracle.GetPage(2).Text);
        Assert.NotEmpty(oracle.GetPage(2).Paths);
        Assert.Equal("Shared page font", oracle.GetPage(3).Text);
    }

    [Fact]
    public async Task ByteLimitReturnsOnlyTheSpecificInputQuotaFailure()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-012?handler=ByteLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("The font exceeds the sample input-byte limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RepertoireRefusalIsSpecificSafePlainText()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-012?handler=RepertoireRefusal", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Null(response.Content.Headers.ContentDisposition);
        Assert.Equal("The text is outside the sample character repertoire.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DescribeReturnsDetachedFixedRecipeWithSafeHeaders()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-012?handler=Describe", TestContext.Current.CancellationToken);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var recipe = json.RootElement;
        Assert.Equal("Printable Latin", recipe.GetProperty("label").GetString());
        Assert.Equal(1, recipe.GetProperty("pageCount").GetInt32());
        Assert.Equal(95, recipe.GetProperty("codeUnitCount").GetInt32());
        Assert.Equal(8, recipe.GetProperty("fontSize").GetDecimal());
        Assert.Equal(40, recipe.GetProperty("position").GetProperty("x").GetDecimal());
        Assert.Equal(700, recipe.GetProperty("position").GetProperty("y").GetDecimal());
        Assert.Equal(612, recipe.GetProperty("mediaBox").GetProperty("right").GetDecimal());
        Assert.Equal(792, recipe.GetProperty("mediaBox").GetProperty("top").GetDecimal());
        Assert.Equal("ABeeZee-Regular", recipe.GetProperty("fontName").GetString());
        Assert.Equal(46016, recipe.GetProperty("fullProgramBytes").GetInt32());
        Assert.Equal("2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9", recipe.GetProperty("fontSha256").GetString());
        Assert.Contains("Full-only baseline", recipe.GetProperty("limitations").GetString());
    }

    [Theory]
    [InlineData("Download", "text-measurement-latin95-none.pdf")]
    [InlineData("FlateDownload", "text-measurement-latin95-flate.pdf")]
    public async Task DownloadReturnsTheApprovedPrintableLatinRecipe(string handler, string fixture)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-012?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var environment = (Microsoft.AspNetCore.Hosting.IWebHostEnvironment)factory.Services.GetService(typeof(Microsoft.AspNetCore.Hosting.IWebHostEnvironment))!;
        var root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "../.."));
        AssertReviewedRecipe(File.ReadAllBytes(Path.Combine(root, "tests/fixtures/I11", fixture)), bytes);
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(" !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~", oracle.GetPage(1).Text);
        Assert.Equal(612, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(792, oracle.GetPage(1).MediaBox.Bounds.Top);
    }

    private static void AssertReviewedRecipe(byte[] reviewed, byte[] actual)
    {
        // PDF strings may use literal or hexadecimal syntax. Keep the historical
        // fixture while comparing its page program, font data and decoded values.
        Assert.InRange(actual.Length, 1, 262144);
        using var expectedPdf = PdfPigDocument.Open(reviewed);
        using var actualPdf = PdfPigDocument.Open(actual);
        Assert.Equal(expectedPdf.NumberOfPages, actualPdf.NumberOfPages);
        for (var number = 1; number <= expectedPdf.NumberOfPages; number++)
        {
            var expectedPage = expectedPdf.GetPage(number);
            var actualPage = actualPdf.GetPage(number);
            Assert.Equal(expectedPage.MediaBox.Bounds, actualPage.MediaBox.Bounds);
            Assert.Equal(expectedPage.CropBox.Bounds, actualPage.CropBox.Bounds);
            Assert.Equal(expectedPage.Rotation.Value, actualPage.Rotation.Value);
            Assert.Equal(expectedPage.Letters.Select(letter => (letter.Value, letter.FontName, letter.FontSize,
                letter.StartBaseLine, letter.EndBaseLine, letter.Width, letter.BoundingBox)),
                actualPage.Letters.Select(letter => (letter.Value, letter.FontName, letter.FontSize,
                letter.StartBaseLine, letter.EndBaseLine, letter.Width, letter.BoundingBox)));
            var expectedContent = Assert.IsType<StreamToken>(Resolve(expectedPdf, expectedPage.Dictionary, "Contents"));
            var actualContent = Assert.IsType<StreamToken>(Resolve(actualPdf, actualPage.Dictionary, "Contents"));
            AssertEquivalentStream(expectedContent, actualContent);
        }

        var expectedFont = Font(expectedPdf);
        var actualFont = Font(actualPdf);
        Assert.Equal(expectedFont, actualFont);
        AssertStream("ToUnicode", expectedFont, actualFont);
        var expectedCid = Descendant(expectedPdf, expectedFont);
        var actualCid = Descendant(actualPdf, actualFont);
        Assert.Equal(expectedCid.Without("CIDSystemInfo"), actualCid.Without("CIDSystemInfo"));
        var expectedSystem = Assert.IsType<DictionaryToken>(Resolve(expectedPdf, expectedCid, "CIDSystemInfo"));
        var actualSystem = Assert.IsType<DictionaryToken>(Resolve(actualPdf, actualCid, "CIDSystemInfo"));
        Assert.Equal(expectedSystem.Without("Registry").Without("Ordering"), actualSystem.Without("Registry").Without("Ordering"));
        foreach (var key in new[] { "Registry", "Ordering" })
            Assert.Equal(StringBytes(Resolve(expectedPdf, expectedSystem, key)), StringBytes(Resolve(actualPdf, actualSystem, key)));
        AssertStream("CIDToGIDMap", expectedCid, actualCid);
        var expectedDescriptor = Assert.IsType<DictionaryToken>(Resolve(expectedPdf, expectedCid, "FontDescriptor"));
        var actualDescriptor = Assert.IsType<DictionaryToken>(Resolve(actualPdf, actualCid, "FontDescriptor"));
        Assert.Equal(expectedDescriptor, actualDescriptor);
        AssertStream("FontFile2", expectedDescriptor, actualDescriptor);

        void AssertStream(string key, DictionaryToken expectedOwner, DictionaryToken actualOwner)
        {
            var expectedStream = Assert.IsType<StreamToken>(Resolve(expectedPdf, expectedOwner, key));
            var actualStream = Assert.IsType<StreamToken>(Resolve(actualPdf, actualOwner, key));
            AssertEquivalentStream(expectedStream, actualStream);
        }

        void AssertEquivalentStream(StreamToken expectedStream, StreamToken actualStream)
        {
            Assert.Equal(expectedStream.Data.Length,
                Assert.IsType<NumericToken>(Resolve(expectedPdf, expectedStream.StreamDictionary, "Length")).Double);
            Assert.Equal(actualStream.Data.Length,
                Assert.IsType<NumericToken>(Resolve(actualPdf, actualStream.StreamDictionary, "Length")).Double);
            if (expectedStream.StreamDictionary.TryGet(NameToken.Create("Filter"), out var filter)
                && NameToken.Create("FlateDecode").Equals(filter))
            {
                // Keep all stream metadata, including the filter, while allowing
                // the managed codec to choose a different compressed representation.
                Assert.Equal(expectedStream.StreamDictionary.Without("Length"), actualStream.StreamDictionary.Without("Length"));
                Assert.Equal(DecodeFlate(expectedStream), DecodeFlate(actualStream));
            }
            else
            {
                Assert.Equal(expectedStream.StreamDictionary, actualStream.StreamDictionary);
                Assert.Equal(expectedStream.Data.ToArray(), actualStream.Data.ToArray());
            }
        }

        static byte[] DecodeFlate(StreamToken stream)
        {
            using var encoded = new MemoryStream(stream.Data.ToArray(), writable: false);
            using var decoder = new System.IO.Compression.ZLibStream(encoded, System.IO.Compression.CompressionMode.Decompress);
            using var decoded = new MemoryStream();
            decoder.CopyTo(decoded);
            return decoded.ToArray();
        }

        static DictionaryToken Font(PdfPigDocument pdf)
        {
            var resources = Assert.IsType<DictionaryToken>(Resolve(pdf, pdf.GetPage(1).Dictionary, "Resources"));
            var fonts = Assert.IsType<DictionaryToken>(Resolve(pdf, resources, "Font"));
            return Assert.IsType<DictionaryToken>(Resolve(pdf, fonts, Assert.Single(fonts.Data).Key));
        }

        static DictionaryToken Descendant(PdfPigDocument pdf, DictionaryToken font)
        {
            var fonts = Assert.IsType<ArrayToken>(Resolve(pdf, font, "DescendantFonts"));
            var reference = Assert.IsType<IndirectReferenceToken>(Assert.Single(fonts.Data));
            return Assert.IsType<DictionaryToken>(pdf.Structure.GetObject(reference.Data).Data);
        }

        static byte[] StringBytes(IToken token) => token switch
        {
            StringToken literal => literal.GetBytes().ToArray(),
            HexToken hex => hex.Bytes.ToArray(),
            _ => throw new InvalidOperationException("Expected a PDF string.")
        };

        static IToken Resolve(PdfPigDocument pdf, DictionaryToken owner, string key)
        {
            Assert.True(owner.TryGet(NameToken.Create(key), out var value));
            return value is IndirectReferenceToken reference ? pdf.Structure.GetObject(reference.Data).Data : value;
        }
    }
}
