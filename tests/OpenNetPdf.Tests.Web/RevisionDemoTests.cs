using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class RevisionDemoTests
{
    [Theory]
    [InlineData("RevisionInspect")]
    [InlineData("RevisionCycleRefusal")]
    public void PreCancelledHandlersPreserveExactTokenAndEmitNoResponse(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new OpenNetPdf.Samples.Web.Pages.FlateStreamsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler == "RevisionInspect" ? page.OnGetRevisionInspect() : page.OnGetRevisionCycleRefusal());
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers); Assert.Equal(0, context.Response.Body.Length);
    }

    [Theory]
    [InlineData("ordinary-small", 473, "68C60FB2BF2EF56E1FB7955124FC095B277E20C8F56E68FDD55CB785BAC60DDF")]
    [InlineData("revision-small", 789, "9561E14172ED77AE8975975F8C62FE9A5058BD0579A99FF71B881EF145AFB9DE")]
    [InlineData("hybrid-small", 1011, "207CB67E41906AF7D0F8B4093566E9E330F9D393F959768736247849795E3C9E")]
    public void PinnedInputsHaveIndependentBlankLatestValuesAndBoundedBorrowedOwnership(string profile, int length, string hash)
    {
        var bytes = Read(profile);
        Assert.Equal(length, bytes.Length);
        Assert.Equal(hash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        using var oracle = UglyToad.PdfPig.PdfDocument.Open(bytes);
        Assert.Equal("Latest revision", oracle.Information.Title);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(120, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(140, oracle.GetPage(1).MediaBox.Bounds.Top);
        Assert.Empty(oracle.GetPage(1).Paths);
        Assert.DoesNotContain("/Contents", System.Text.Encoding.Latin1.GetString(bytes));
        using var source = new MemoryStream(bytes, writable: false);
        PdfDocumentInfo? info; PdfPageInfo page;
        using (var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 65536, LeaveOpen = true }, TestContext.Current.CancellationToken))
        {
            page = reader.GetPageInfo(0, TestContext.Current.CancellationToken);
            info = reader.GetDocumentInfo(TestContext.Current.CancellationToken);
        }
        Assert.True(source.CanRead);
        Assert.Equal(new PdfPageBox(0, 0, 120, 140), page.MediaBox);
        Assert.Equal("Latest revision", info?.Title);
        source.Position = 0;
        var limit = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = length - 1, LeaveOpen = true }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", limit.Code); Assert.Equal("PDF-080", limit.FeatureId);
        Assert.Equal("Open", limit.Operation); Assert.Equal("MaxInputBytes", limit.LimitName);
    }

    [Fact]
    public void PinnedRefusalHasLatestSelfPointerAndHonorsBorrowedAndOwnedFailureDisposal()
    {
        var bytes = Read("cycle-refusal");
        Assert.Equal(681, bytes.Length);
        Assert.Equal("AE8B678E899E83984BED4E2BC91B022120FCC368FF0EA8F2D5D026036A195BBF", Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)));
        var literal = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Contains("/Prev 576", literal); Assert.Contains("startxref\n576\n%%EOF", literal);
        foreach (var borrowed in new[] { true, false })
        {
            using var source = new MemoryStream(bytes, writable: false);
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 65536, LeaveOpen = borrowed }, TestContext.Current.CancellationToken));
            Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-001", error.FeatureId); Assert.Equal("Open", error.Operation);
            Assert.NotNull(error.SourceOffset);
            Assert.Equal(borrowed, source.CanRead);
        }
    }

    private static byte[] Read(string profile)
    {
        using var resource = typeof(OpenNetPdf.Samples.Web.Pages.FlateStreamsModel).Assembly.GetManifestResourceStream("sample-revision/revision-measurement-" + profile + ".pdf");
        Assert.NotNull(resource);
        var bytes = new byte[resource.Length]; resource.ReadExactly(bytes);
        Assert.Equal(-1, resource.ReadByte()); return bytes;
    }

    [Fact]
    public async Task HtmlLinksLatestInspectionAndCycleRefusalWithBlankGeometryAndDetachedUsage()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/features/PDF-002", TestContext.Current.CancellationToken);
        Assert.Contains("handler=RevisionInspect", html);
        Assert.Contains("handler=RevisionCycleRefusal", html);
        Assert.Contains("Latest revisions", html);
        Assert.Contains("Blank page: 120 × 140 points", html);
        Assert.Contains("revisionInfo = document.GetDocumentInfo", html);
        Assert.Contains("revisionPageInfo = document.GetPageInfo", html);
        Assert.Contains("incremental writing, signatures or historical snapshots", html);
        Assert.DoesNotContain("Incremental revisions, hybrid indexes and encrypted bootstrap remain unsupported", html);
        Assert.DoesNotContain("incremental or hybrid revisions remain unsupported", html);
    }

    [Fact]
    public async Task LatestSelfPointerReturnsOnlySafeTypedRevisionRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=RevisionCycleRefusal", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("The PDF contains an invalid revision chain.", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Fact]
    public async Task InspectReturnsDetachedLatestValuesForThreeFixedRepresentations()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync("/features/PDF-002?handler=RevisionInspect", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Latest revisions", json.RootElement.GetProperty("preset").GetString());
        var inputs = json.RootElement.GetProperty("inputs").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Standalone latest values", "Incremental latest values", "Hybrid latest values" }, inputs.Select(input => input.GetProperty("label").GetString()));
        foreach (var input in inputs)
        {
            Assert.Equal(1, input.GetProperty("pageCount").GetInt32());
            var box = input.GetProperty("mediaBox");
            Assert.Equal(0, box.GetProperty("left").GetDouble());
            Assert.Equal(0, box.GetProperty("bottom").GetDouble());
            Assert.Equal(120, box.GetProperty("right").GetDouble());
            Assert.Equal(140, box.GetProperty("top").GetDouble());
            var info = input.GetProperty("info");
            Assert.Equal("Latest revision", info.GetProperty("title").GetString());
            foreach (var field in new[] { "author", "subject", "keywords", "creator", "producer" })
                Assert.Equal(JsonValueKind.Null, info.GetProperty(field).ValueKind);
        }
    }
}
