using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Web;

public sealed class R1LayoutWorkflowDemoTests
{
    private const string Paragraphs = "/features/PDF-011";
    private const string Invoices = "/features/PDF-011/invoices";
    private const string Streams = "/features/PDF-081/workflows";
    private const string Product = "/features/PDF-003/product-workflow";

    [Theory]
    [InlineData("full")]
    [InlineData("subset")]
    public async Task HardLinesPreserveBlankGeometryAndEmitOnlyNormalizedNonemptyLines(string embedding)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var description = await Json(client, Paragraphs + "?handler=Describe&preset=hardline&embedding=" + embedding);
        var plan = description.RootElement;
        Assert.Equal(1, plan.GetProperty("pageCount").GetInt32());
        Assert.Equal("First hard line.\n\nSecond hard line.\nFinal line.\n",
            Assert.Single(plan.GetProperty("normalizedParagraphs").EnumerateArray()).GetString());
        var lines = plan.GetProperty("lines").EnumerateArray().ToArray();
        Assert.Equal(new[] { "First hard line.", "", "Second hard line.", "Final line.", "" },
            lines.Select(line => line.GetProperty("text").GetString()));
        for (var i = 0; i < lines.Length; i++)
        {
            Assert.Equal(i, lines[i].GetProperty("hardLineIndex").GetInt32());
            Assert.Equal(0, lines[i].GetProperty("pageIndex").GetInt32());
            Assert.Equal(24m, lines[i].GetProperty("x").GetDecimal());
            Assert.Equal(18m, lines[i].GetProperty("lineHeight").GetDecimal());
            if (i != 0) Assert.Equal(18m, lines[i - 1].GetProperty("baselineY").GetDecimal()
                - lines[i].GetProperty("baselineY").GetDecimal());
        }
        using var document = PdfPigDocument.Open(await Download(client,
            Paragraphs + "?handler=Download&preset=hardline&embedding=" + embedding, "fixed-paragraph-layout.pdf"));
        Assert.Equal(1, document.NumberOfPages);
        var page = document.GetPage(1);
        Box(page, 360, 240);
        Assert.Equal("Firsthardline.Secondhardline.Finalline.", Compact(page.Text));
        var baselines = page.Letters.GroupBy(letter => letter.StartBaseLine.Y).OrderByDescending(group => group.Key).ToArray();
        Assert.Equal(3, baselines.Length);
        Assert.Equal(36d, baselines[0].Key - baselines[1].Key, 5);
        Assert.Equal(18d, baselines[1].Key - baselines[2].Key, 5);
        foreach (var line in baselines) Assert.Equal(24d, line.First().StartBaseLine.X, 5);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("subset")]
    public async Task ParagraphPaginationKeepsAllTwelveParagraphsWithinTheFixedPageBox(string embedding)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            Paragraphs + "?handler=Download&preset=multipage&embedding=" + embedding, "fixed-paragraph-layout.pdf"));
        Assert.InRange(document.NumberOfPages, 2, 16);
        var all = "";
        for (var i = 1; i <= document.NumberOfPages; i++)
        {
            var page = document.GetPage(i); Box(page, 360, 240);
            Assert.NotEmpty(page.Letters);
            Assert.All(page.Letters, letter =>
            {
                Assert.InRange(letter.StartBaseLine.X, 24d, 336d);
                Assert.InRange(letter.StartBaseLine.Y, 24d, 216d);
                Assert.InRange(letter.EndBaseLine.X, 24d, 336.000001d);
            });
            all += Compact(page.Text);
        }
        Assert.Equal(12, Occurrences(all, "Thisparagraphcontinuesacrosspages."));
        Assert.Equal(12, Occurrences(all, "Paragraphspacingisappliedonce."));
    }

    [Theory]
    [InlineData("full")]
    [InlineData("subset")]
    public async Task FullInvoiceKeepsFortyEightRowsHeadersFootersAndClosingTotals(string embedding)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            Invoices + "?handler=Download&preset=multipage&embedding=" + embedding, "fixed-layout-sample.pdf"));
        // 36-point rows: first page fits eight; four continuations fit ten each.
        // The indivisible 56-point closing band therefore needs its own sixth page.
        Assert.Equal(6, document.NumberOfPages);
        int[] rowsPerPage = [8, 10, 10, 10, 10, 0];
        var all = "";
        for (var i = 1; i <= document.NumberOfPages; i++)
        {
            var page = document.GetPage(i); Box(page, 612, 500);
            var text = Compact(page.Text); all += text;
            Assert.Equal(rowsPerPage[i - 1], Occurrences(text, "Originalcardsample."));
            Assert.Equal(1, Occurrences(text, "Fixedlibrarysample-nopaymentisrequested."));
            Assert.Equal(1, Occurrences(text, $"Page{i}of6"));
            Assert.Equal(i <= 5 ? 1 : 0, Occurrences(text, "ArtDescriptionQtyAmount"));
            Assert.Equal(i == 1 ? 1 : 0, Occurrences(text, "Sampledataonly;nobusinesscalculations."));
            Assert.Equal(i == 6 ? 1 : 0, Occurrences(text, "Suppliedtotal:$432.00"));
        }
        Assert.Equal(48, Occurrences(all, "Originalcardsample."));
        Assert.Equal(1, Occurrences(all, "Taxsupplied:$0.00.Allamountsareillustrative."));
    }

    [Fact]
    public async Task EmptyReportPublishesOneHeaderAndClosingPageWithoutFabricatedRows()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            Invoices + "?handler=Download&preset=empty&embedding=subset", "fixed-layout-sample.pdf"));
        Assert.Equal(1, document.NumberOfPages);
        var text = Compact(document.GetPage(1).Text);
        Assert.Contains("ArtDescriptionQtyAmount", text);
        Assert.Contains("Suppliedtotal:$0.00", text);
        Assert.Contains("Page1of1", text);
        Assert.DoesNotContain("Originalcardsample.", text);
    }

    [Theory]
    [InlineData("sync", "full", false)]
    [InlineData("async", "subset", true)]
    [InlineData("scratch", "full", true)]
    public async Task StreamWorkflowsPublishOrderedDuplicatePagesAfterSourceCleanup(string workflow, string embedding, bool compressed)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            $"{Streams}?handler=Download&workflow={workflow}&embedding={embedding}&compressed={compressed}", "fixed-stream-workflow.pdf"));
        Assert.Equal(3, document.NumberOfPages);
        string[] expected = ["Image page C", "Image page A", "Image page C"];
        for (var i = 0; i < expected.Length; i++)
        {
            var page = document.GetPage(i + 1); Box(page, 612, 792);
            Assert.Equal(expected[i], page.Text);
            Assert.Equal(40d, page.Letters[0].StartBaseLine.X, 5);
            Assert.Equal(700d, page.Letters[0].StartBaseLine.Y, 5);
            Assert.Single(page.Paths);
        }
    }

    [Theory]
    [InlineData("Download", "full")]
    [InlineData("Save", "subset")]
    [InlineData("Download", "subset")]
    [InlineData("Save", "full")]
    public async Task ComposedMergePreservesInvoiceSelectionsAndAttachmentStampOrder(string handler, string embedding)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            $"{Product}?handler={handler}&preset=merge&embedding={embedding}", "fixed-product-workflow.pdf"));
        Assert.Equal(3, document.NumberOfPages);
        for (var i = 1; i <= 2; i++)
        {
            var page = document.GetPage(i); Box(page, 612, 500);
            var text = Compact(page.Text);
            Assert.Equal(i == 1 ? 8 : 10, Occurrences(text, "Originalcardsample."));
            Assert.Contains($"Page{i}of6", text);
            Assert.DoesNotContain("Workflowoverlay", text);
            Assert.DoesNotContain("Suppliedtotal:", text);
        }
        var attachment = document.GetPage(3); Box(attachment, 612, 792);
        Assert.Equal("UnderoriginalopaqueimageIndependentresource-bearingreportattachmentWorkflowoverlay", Compact(attachment.Text));
        var starts = attachment.Letters.GroupBy(letter => letter.StartBaseLine.Y).ToDictionary(group => group.Key, group => group.First());
        Assert.Equal(60d, starts[400d].StartBaseLine.X, 5);
        Assert.Equal(40d, starts[700d].StartBaseLine.X, 5);
        Assert.Equal(40d, starts[650d].StartBaseLine.X, 5);
    }

    [Theory]
    [InlineData("Download", "subset")]
    [InlineData("Save", "full")]
    [InlineData("Download", "full")]
    [InlineData("Save", "subset")]
    public async Task ComposedSplitImportsOnlySecondInvoicePageWithoutAttachmentOrStamps(string handler, string embedding)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var document = PdfPigDocument.Open(await Download(client,
            $"{Product}?handler={handler}&preset=split&embedding={embedding}", "fixed-invoice-split.pdf"));
        Assert.Equal(1, document.NumberOfPages);
        var page = document.GetPage(1); Box(page, 612, 500);
        var text = Compact(page.Text);
        Assert.Equal(10, Occurrences(text, "Originalcardsample."));
        Assert.Contains("IllustrativeinvoiceAM-001-continued", text);
        Assert.Contains("Page2of6", text);
        Assert.DoesNotContain("Sampledataonly", text);
        Assert.DoesNotContain("Independentresource", text);
        Assert.DoesNotContain("Workflowoverlay", text);
    }

    [Theory]
    [InlineData("/features/PDF-011?handler=Download&preset=overwide", "WordTooWide", "paragraphIndex")]
    [InlineData("/features/PDF-011?handler=Describe&preset=overwide", "WordTooWide", "paragraphIndex")]
    [InlineData("/features/PDF-011/invoices?handler=Download&preset=oversized", "RowTooTall", "rowIndex")]
    [InlineData("/features/PDF-011/invoices?handler=Describe&preset=oversized", "RowTooTall", "rowIndex")]
    public async Task OverflowReturnsSpecificContextWithoutPublishingPdf(string route, string reason, string index)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var json = await Json(client, route, HttpStatusCode.UnprocessableEntity);
        Assert.Equal(reason, json.RootElement.GetProperty("reason").GetString());
        Assert.Equal(0, json.RootElement.GetProperty(index).GetInt32());
    }

    [Theory]
    [InlineData("/features/PDF-011?handler=LineLimit", "PlanParagraphs", "MaxLines")]
    [InlineData("/features/PDF-011/invoices?handler=RowLimit", "PlanTableReport", "MaxRows")]
    public async Task PlanningQuotaRefusalsNameTheirExactPublicBoundary(string route, string operation, string limit)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var json = await Json(client, route, HttpStatusCode.UnprocessableEntity);
        var error = json.RootElement;
        Assert.Equal("ResourceLimitExceeded", error.GetProperty("code").GetString());
        Assert.Equal("PDF-080", error.GetProperty("featureId").GetString());
        Assert.Equal(operation, error.GetProperty("operation").GetString());
        Assert.Equal(limit, error.GetProperty("limitName").GetString());
    }

    [Theory]
    [InlineData("/features/PDF-011?handler=Download&preset=unknown")]
    [InlineData("/features/PDF-011/invoices?handler=Describe&embedding=automatic")]
    [InlineData("/features/PDF-081/workflows?handler=Download&workflow=unknown")]
    [InlineData("/features/PDF-081/workflows?handler=Describe&embedding=automatic")]
    [InlineData("/features/PDF-003/product-workflow?handler=Save&preset=unknown")]
    [InlineData("/features/PDF-003/product-workflow?handler=Describe&embedding=automatic")]
    public async Task InvalidSelectorsReturn400WithoutAnAttachment(string route)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        SafeHeaders(response);
    }

    [Theory]
    [InlineData("paragraph")]
    [InlineData("invoice")]
    [InlineData("stream")]
    [InlineData("product")]
    public async Task PreCancellationPreservesCallerTokenAndPublishesNothing(string route)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var pageContext = new PageContext { HttpContext = context };
        var error = await Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            _ = route switch
            {
                "paragraph" => await new ParagraphsModel { PageContext = pageContext }.OnGetDownloadAsync(),
                "invoice" => await new InvoicesModel { PageContext = pageContext }.OnGetDownloadAsync(),
                "stream" => await new WorkflowsModel { PageContext = pageContext }.OnGetDownloadAsync(),
                _ => await new ProductWorkflowModel { PageContext = pageContext }.OnGetSaveAsync()
            };
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static async Task<byte[]> Download(HttpClient client, string route, string filename)
    {
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        if (response.StatusCode != HttpStatusCode.OK)
            Assert.Fail(route + "\n" + await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains(filename, response.Content.Headers.ContentDisposition?.ToString() ?? "");
        SafeHeaders(response);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 1_048_576);
        return bytes;
    }

    private static async Task<JsonDocument> Json(HttpClient client, string route, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        SafeHeaders(response);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static void SafeHeaders(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }

    private static void Box(UglyToad.PdfPig.Content.Page page, double width, double height)
    {
        var box = page.MediaBox.Bounds;
        Assert.Equal(0d, box.Left); Assert.Equal(0d, box.Bottom);
        Assert.Equal(width, box.Right); Assert.Equal(height, box.Top);
    }

    private static string Compact(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));
    private static int Occurrences(string text, string value) => (text.Length - text.Replace(value, "", StringComparison.Ordinal).Length) / value.Length;
}
