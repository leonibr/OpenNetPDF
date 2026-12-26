using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class AsciiDemoTests
{
    [Fact]
    public async Task SharedPageOffersBoundedAsciiActionsAndCopiedChainOwnershipExample()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Contains("/features/PDF-002?handler=AsciiInspect", html);
        Assert.Contains("/features/PDF-002?handler=IntermediateLimit", html);
        Assert.Contains("MaxFilterChainLength = 4", html);
        Assert.Contains("147", html); Assert.Contains("73", html);
        Assert.Contains("src=\"/images/compressed-square.png\"", html);
        Assert.DoesNotContain("filter chains and arbitrary uploaded documents are planned", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AsciiInspect")]
    [InlineData("IntermediateLimit")]
    public void PreCancelledAsciiHandlersPreserveExactCallerAndEmitNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.FlateStreamsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler == "AsciiInspect" ? page.OnGetAsciiInspect() : page.OnGetIntermediateLimit());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("asciihex-square", "hex", "73,36")]
    [InlineData("ascii85-square", "85", "47,36")]
    [InlineData("chain-hex-flate-square", "hex,flate", "95,47,36")]
    [InlineData("chain-hex-hex-square", "hex,hex", "147,73,36")]
    public void FixedEmbeddedAsciiInputsMatchIndependentLiteralStagesAndRequiredOperators(string name, string filters, string lengths)
    {
        using var resource = typeof(OpenNetPdf.Samples.Web.Pages.FlateStreamsModel).Assembly.GetManifestResourceStream("sample-ascii/" + name + ".pdf");
        Assert.NotNull(resource); Assert.InRange(resource.Length, 1, 65536);
        var bytes = new byte[(int)resource.Length]; resource.ReadExactly(bytes);
        var text = System.Text.Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf("\nstream\n", StringComparison.Ordinal) + 8;
        var length = int.Parse(text[..start].Split("/Length ", StringSplitOptions.None)[^1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        var payload = bytes.AsSpan(start, length).ToArray();
        var actualLengths = new List<int> { payload.Length };
        var dictionary = new UglyToad.PdfPig.Tokens.DictionaryToken(new Dictionary<UglyToad.PdfPig.Tokens.NameToken, UglyToad.PdfPig.Tokens.IToken>());
        foreach (var filter in filters.Split(','))
        {
            payload = filter switch
            {
                "hex" => new UglyToad.PdfPig.Filters.AsciiHexDecodeFilter().Decode(payload, dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0).ToArray(),
                "85" => new UglyToad.PdfPig.Filters.Ascii85Filter().Decode(payload, dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0).ToArray(),
                _ => new UglyToad.PdfPig.Filters.FlateFilter().Decode(payload, dictionary, UglyToad.PdfPig.Filters.DefaultFilterProvider.Instance, 0).ToArray()
            };
            actualLengths.Add(payload.Length);
        }
        Assert.Equal(lengths.Split(',').Select(value => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)), actualLengths);
        Assert.Equal("10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n"u8.ToArray(), payload);
        using (var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes)) Assert.Single(oracle.GetPage(1).Paths);
        using var source = new MemoryStream(bytes, writable: false);
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 65536, LeaveOpen = true, MaxContentOperatorsPerPage = 6 }, TestContext.Current.CancellationToken))
            Assert.Equal(new PdfPageBox(0, 0, 100, 100), reader.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
        source.Position = 0;
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions
        { MaxInputBytes = 65536, LeaveOpen = true, MaxContentOperatorsPerPage = 5 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxContentOperatorsPerPage", error.LimitName);
        if (name == "chain-hex-hex-square")
        {
            source.Position = 0;
            var quota = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions
            { MaxInputBytes = 65536, LeaveOpen = true, MaxContentBytesPerStream = 36 }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", quota.Code); Assert.Equal("PDF-080", quota.FeatureId);
            Assert.Equal("Open", quota.Operation); Assert.Equal("MaxContentBytesPerStream", quota.LimitName);
        }
    }

    [Fact]
    public async Task IntermediateLimitRefusesUpstreamBytesWhileTheFinalSquareFits()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=IntermediateLimit", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("The PDF exceeds the sample decoded-data limit.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task AsciiInspectReturnsThreeDetachedFixedSquareGeometries()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=AsciiInspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("ASCII and ordered filters", root.GetProperty("preset").GetString());
        Assert.Equal(1, root.GetProperty("pageCount").GetInt32());
        var labels = new[] { "ASCIIHex", "ASCII85", "ASCIIHex → Flate" };
        Assert.Equal(labels, root.GetProperty("supportedInputs").EnumerateArray().Select(item => item.GetString()));
        var inputs = root.GetProperty("inputs").EnumerateArray().ToArray();
        Assert.Equal(3, inputs.Length);
        for (var index = 0; index < inputs.Length; index++)
        {
            Assert.Equal(labels[index], inputs[index].GetProperty("label").GetString());
            Assert.Equal(1, inputs[index].GetProperty("pageCount").GetInt32());
            var box = inputs[index].GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
            Assert.Equal(100, box.GetProperty("right").GetDouble()); Assert.Equal(100, box.GetProperty("top").GetDouble());
        }
    }
}
