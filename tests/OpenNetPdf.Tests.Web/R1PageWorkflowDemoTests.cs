using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;
using UglyToad.PdfPig.Tokens;
using PdfPigDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Web;

public sealed class R1PageWorkflowDemoTests
{
    private const string ImportRoute = "/features/PDF-020";
    private const string EditRoute = "/features/PDF-020/edits";
    private const string StampRoute = "/features/PDF-021";
    private const string Original = "Original font, opaque PNG and filled vector";
    private const string PageA = "Page A - this text remains after cropping.";

    [Theory]
    [InlineData("Reorder", "CAB")]
    [InlineData("Duplicate", "BBA")]
    [InlineData("SplitFirst", "A")]
    [InlineData("SplitSecond", "B")]
    [InlineData("SplitThird", "C")]
    public async Task BlankImportPreservesSelectedOrderAndDuplicateGeometry(string handler, string order)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var bytes = await Download(client, ImportRoute + "?handler=" + handler);
        var pages = Read(bytes);
        Assert.Equal(order.Length, pages.Length);
        for (var i = 0; i < order.Length; i++)
        {
            Assert.Equal(PageBox(order[i]), pages[i].Info.MediaBox);
            Assert.Equal(pages[i].Info.MediaBox, pages[i].Info.CropBox);
            Assert.Equal(0, pages[i].Info.Rotation);
            Assert.Equal("", pages[i].Text.Text);
        }
    }

    [Theory]
    [InlineData("TextFull", false)]
    [InlineData("TextSubset", false)]
    [InlineData("TextFullSplit", true)]
    [InlineData("TextSubsetSplit", true)]
    [InlineData("TextCombine", false)]
    public async Task FontBearingImportSplitAndMergeSurviveSourceDisposalAndBothSaves(string handler, bool split)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        foreach (var asynchronous in new[] { false, true })
        {
            var bytes = await Download(client, $"{ImportRoute}?handler={handler}&asyncSave={asynchronous}");
            var pages = Read(bytes);
            string[] expected = split ? ["H shared page font"]
                : handler == "TextCombine" ? ["H shared page font", "H mixed vector and text", "H mixed vector and text"]
                : ["H shared page font", "H mixed vector and text", ""];
            Assert.Equal(expected, pages.Select(p => p.Text.Text));
            Assert.Equal(PageBox('C'), pages[0].Info.MediaBox);
            if (!split)
            {
                Assert.Equal(PageBox('A'), pages[1].Info.MediaBox);
                Assert.Equal(PageBox(handler == "TextCombine" ? 'A' : 'B'), pages[2].Info.MediaBox);
            }
            using var oracle = PdfPigDocument.Open(bytes);
            Assert.All(oracle.GetPages(), page => Assert.NotEmpty(page.Paths));
        }
    }

    [Theory]
    [InlineData("Geometry")]
    [InlineData("GeometrySave")]
    public async Task GeometryImportMaterializesInheritedAttributesAndFractionalBoxes(string handler)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var pages = Read(await Download(client, ImportRoute + "?handler=" + handler));
        Assert.Equal(3, pages.Length);
        AssertGeometry(pages[0].Info, new(.125, .25, 300.625, 300.875), new(1, 2, 290, 295), 0);
        AssertGeometry(pages[1].Info, new(-10.5, -20.25, 500.75, 700.125), new(-5.25, -10.5, 480.5, 680.75), 90);
        AssertGeometry(pages[2].Info, new(12.125, -3.5, 612.625, 400.75), new(20, -2, 600, 390), 270);
        Assert.Equal(new PdfPageBox(15, -3, 610, 398), pages[2].Info.BleedBox);
        Assert.Equal(new PdfPageBox(22, 0, 590, 380), pages[2].Info.TrimBox);
        Assert.Equal(new PdfPageBox(25.5, 5.25, 580.75, 370.875), pages[2].Info.ArtBox);
    }

    [Theory]
    [InlineData("reorder")]
    [InlineData("remove")]
    [InlineData("insert")]
    [InlineData("rotate")]
    [InlineData("crop")]
    [InlineData("clear-crop")]
    [InlineData("box-resize")]
    [InlineData("scale-resize")]
    [InlineData("fractional-scale")]
    [InlineData("image-scale")]
    [InlineData("repeat-scale")]
    [InlineData("imported-geometry")]
    public async Task StructuralEditsPreservePageIdentityContentAndExplicitGeometryAcrossSavePaths(string preset)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        foreach (var handler in new[] { "Download", "Save" })
        {
            var bytes = await Download(client, $"{EditRoute}?handler={handler}&preset={preset}&embedding=subset");
            var pages = Read(bytes);
            string[] expected = preset switch
            {
                "reorder" => ["Page C", PageA + "Stable A after reorder", "Page B"],
                "remove" => [PageA, "Page CStable C after removal"],
                "insert" => [PageA, "Inserted page", "Page BStable B after insertion", "Page C"],
                "imported-geometry" => [PageA, "Page B", "Page C", ""],
                _ => [PageA, "Page B", "Page C"]
            };
            Assert.Equal(expected, pages.Select(p => p.Text.Text));
            var first = pages[0];
            if (preset == "reorder")
            {
                Assert.Equal(PageBox('C'), first.Info.MediaBox);
                Assert.Equal(PageBox('A'), pages[1].Info.MediaBox);
                Assert.Equal(PageBox('B'), pages[2].Info.MediaBox);
            }
            else
            {
                var media = preset is "box-resize" or "scale-resize" ? new PdfPageBox(0, 0, 306, 396)
                    : preset == "fractional-scale" ? new PdfPageBox(0, 0, 200, 264) : PageBox('A');
                AssertGeometry(first.Info, media,
                    preset == "crop" ? new(24, 24, 300, 400) : media, preset == "rotate" ? 270 : 0);
            }
            if (preset is "box-resize" or "scale-resize" or "fractional-scale" or "repeat-scale" or "crop")
            {
                // Cropping and box-only resizing retain original text and coordinates.
                var baseline = first.Text.Glyphs[0].Baseline;
                Near(preset == "scale-resize" ? 20 : preset == "fractional-scale" ? 13.0718954248366 : 40, baseline.X);
                Near(preset == "scale-resize" ? 350 : preset == "fractional-scale" ? 233.333333333333 : 700, baseline.Y);
            }
            if (preset == "remove") Assert.Equal(PageBox('C'), pages[1].Info.MediaBox);
            if (preset == "insert") Assert.Equal(new PdfPageBox(0, 0, 240, 320), pages[1].Info.MediaBox);
            if (preset == "image-scale")
            {
                Assert.Equal(new PdfPageBox(0, 0, 210, 297.5), pages[1].Info.MediaBox);
                Near(20, pages[1].Text.Glyphs[0].Baseline.X);
                Near(250, pages[1].Text.Glyphs[0].Baseline.Y);
            }
            if (preset == "imported-geometry")
                AssertGeometry(pages[3].Info, new(.125, .25, 601.125, 150.5625), new(1.875, 1.125, 579.875, 147.625), 0);
            using var oracle = PdfPigDocument.Open(bytes);
            Assert.Equal(preset == "remove" ? 0 : preset == "insert" ? 2 : 1,
                oracle.GetPages().Sum(p => p.NumberOfImages));
        }
    }

    [Theory]
    [InlineData("overlay", "subset", false)]
    [InlineData("underlay", "subset", false)]
    [InlineData("order", "subset", false)]
    [InlineData("isolation", "subset", false)]
    [InlineData("imported", "subset", false)]
    [InlineData("imported", "full", false)]
    [InlineData("geometry", "subset", false)]
    [InlineData("rotations", "subset", false)]
    [InlineData("imported", "subset", true)]
    [InlineData("order", "full", true)]
    public async Task StampsKeepUnderlayOriginalOverlayOrderAndIndependentGeometry(string preset, string embedding, bool compressed)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        foreach (var handler in new[] { "Download", "Save" })
        {
            var bytes = await Download(client, $"{StampRoute}?handler={handler}&preset={preset}&embedding={embedding}&compressed={compressed}");
            var page = Assert.Single(Read(bytes));
            var expected = preset switch
            {
                "overlay" => Original + "Opaque black overlayColor over original imageColor over original vector",
                "underlay" => "Visible underlayUnder imageUnder vector" + Original,
                "order" => "Underlay firstUnderlay second" + Original + "Later ordinary textOverlay firstOverlay second",
                "isolation" => "Underlay outside original clip" + Original + "Overlay outside original clip",
                "imported" => "Under copied imageUnder copied vector" + Original + "Copied page overlay",
                "geometry" => "Stamp 90; page Rotate 90Baseline (40,100), stamp 0",
                "rotations" => "Cardinal 180" + Original + "Cardinal 0Cardinal 90Cardinal 270Rounded 33 degrees",
                _ => throw new ArgumentOutOfRangeException(nameof(preset))
            };
            Assert.Equal(expected, page.Text.Text);
            if (preset == "geometry")
            {
                AssertGeometry(page.Info, new(12.125, -3.5, 612.625, 400.75), new(20, -2, 600, 390), 90);
                AssertBaseline(page.Text, "Stamp 90; page Rotate 90", 400, 80);
                AssertBaseline(page.Text, "Baseline (40,100), stamp 0", 40, 100);
            }
            else
            {
                AssertGeometry(page.Info, PageBox('A'), PageBox('A'), 0);
                if (preset == "isolation")
                {
                    AssertBaseline(page.Text, "Underlay outside original clip", 40, 600);
                    AssertBaseline(page.Text, "Overlay outside original clip", 40, 650);
                }
                if (preset == "rotations")
                {
                    AssertBaseline(page.Text, "Cardinal 180", 550, 650);
                    AssertBaseline(page.Text, "Cardinal 90", 330, 420);
                    AssertBaseline(page.Text, "Cardinal 270", 500, 570);
                    AssertBaseline(page.Text, "Rounded 33 degrees", 300, 100);
                }
            }
            using var oracle = PdfPigDocument.Open(bytes);
            Assert.Equal(preset == "geometry" ? 0 : preset == "order" ? 2 : 1, oracle.GetPage(1).NumberOfImages);
        }
    }

    [Theory]
    [InlineData(ImportRoute + "?handler=PageQuota", "ImportPages", "MaxPagesPerImport")]
    [InlineData(EditRoute + "?handler=PageLimit", "InsertPage", "MaxPages")]
    [InlineData(StampRoute + "?handler=StampLimit", "AddTextStamp", "MaxStampsPerPage")]
    [InlineData(StampRoute + "?handler=StampLimit&underlay=true", "AddTextStamp", "MaxStampsPerPage")]
    public async Task QuotaControlsPublishSpecificRefusalsWithoutPdf(string route, string operation, string limit)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        AssertHeaders(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        if (operation == "ImportPages")
        {
            Assert.Equal("PDF-080", root.GetProperty("feature").GetString());
            Assert.Equal(operation, root.GetProperty("operation").GetString());
            Assert.Equal(limit, root.GetProperty("limit").GetString());
            Assert.Equal(3, root.GetProperty("selectionCount").GetInt32());
            Assert.Equal(2, root.GetProperty("maximum").GetInt32());
        }
        else
        {
            Assert.Equal("ResourceLimitExceeded", root.GetProperty("code").GetString());
            Assert.Equal("PDF-080", root.GetProperty("featureId").GetString());
            Assert.Equal(operation, root.GetProperty("operation").GetString());
            Assert.Equal(limit, root.GetProperty("limitName").GetString());
        }
    }

    [Theory]
    [InlineData("RemovedHandle", "DrawText", "InvalidOperationException")]
    [InlineData("LastPage", "SaveAsync", "UnsupportedFeature")]
    public async Task StructuralRefusalsExposeTheDocumentedFailure(string handler, string operation, string code)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(EditRoute + "?handler=" + handler, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        AssertHeaders(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(operation, json.RootElement.GetProperty("operation").GetString());
        Assert.Equal(code, json.RootElement.GetProperty(handler == "RemovedHandle" ? "error" : "code").GetString());
        if (handler == "LastPage") Assert.Equal("PDF-003", json.RootElement.GetProperty("featureId").GetString());
    }

    [Theory]
    [InlineData(EditRoute + "?handler=Download&preset=unknown")]
    [InlineData(EditRoute + "?handler=Save&embedding=unknown")]
    [InlineData(StampRoute + "?handler=Download&preset=unknown")]
    [InlineData(StampRoute + "?handler=Save&embedding=unknown")]
    [InlineData(ImportRoute + "?handler=Images&preset=unknown")]
    [InlineData(ImportRoute + "?handler=AsyncImport&split=true&duplicate=true")]
    public async Task InvalidFixedSelectorsReturnBadRequestWithoutDownload(string route)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentDisposition);
        AssertHeaders(response);
    }

    [Theory]
    [InlineData("import")]
    [InlineData("edit")]
    [InlineData("stamp")]
    public async Task PreCancelledPublicHandlersPreserveTokenAndPublishNoBody(string workflow)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var pageContext = new PageContext { HttpContext = context };
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            if (workflow == "import") await new PageImportModel { PageContext = pageContext }.OnGetTextSubsetAsync();
            else if (workflow == "edit") await new PageEditsModel { PageContext = pageContext }.OnGetSaveAsync();
            else await new TextStampsModel { PageContext = pageContext }.OnGetSaveAsync();
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, context.Response.Body.Length);
        Assert.Null(context.Response.ContentType);
        Assert.False(context.Response.Headers.ContainsKey("Content-Disposition"));
    }

    private sealed record ObservedPage(PdfPageInfo Info, PdfPageText Text);

    private static ObservedPage[] Read(byte[] bytes)
    {
        using var input = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(input, new PdfOpenOptions
        {
            MaxInputBytes = 1_048_576, MaxPages = 8, MaxIndirectObjects = 256,
            MaxTokenBytes = 65_536, MaxContentBytesPerStream = 1_048_576,
            MaxLifetimeContentBytes = 8_388_608, MaxWorkPerOperation = 32_000_000,
            MaxLifetimeWork = 128_000_000, MaxAccountedStorageBytes = 67_108_864
        }, TestContext.Current.CancellationToken);
        using var oracle = PdfPigDocument.Open(bytes);
        Assert.Equal(document.PageCount, oracle.NumberOfPages);
        var pages = new ObservedPage[document.PageCount];
        for (var i = 0; i < pages.Length; i++)
        {
            var info = document.GetPageInfo(i, TestContext.Current.CancellationToken);
            var text = document.GetPageText(i, new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 8192 }, TestContext.Current.CancellationToken);
            var other = oracle.GetPage(i + 1);
            Assert.Equal(other.Text, text.Text);
            Assert.Equal(other.Rotation.Value, info.Rotation);
            // PdfPig's displayed box includes crop/rotation transforms. Compare
            // the serialized page coordinates through its public raw dictionary.
            var media = Assert.IsType<ArrayToken>(other.Dictionary.Data[NameToken.MediaBox]);
            Assert.Equal(4, media.Data.Count);
            Near(Assert.IsType<NumericToken>(media.Data[0]).Double, info.MediaBox.Left);
            Near(Assert.IsType<NumericToken>(media.Data[1]).Double, info.MediaBox.Bottom);
            Near(Assert.IsType<NumericToken>(media.Data[2]).Double, info.MediaBox.Right);
            Near(Assert.IsType<NumericToken>(media.Data[3]).Double, info.MediaBox.Top);
            pages[i] = new(info, text);
        }
        return pages;
    }

    private static PdfPageBox PageBox(char page) => page switch
    {
        'A' => new(0, 0, 612, 792), 'B' => new(0, 0, 420, 595), 'C' => new(0, 0, 300, 300),
        _ => throw new ArgumentOutOfRangeException(nameof(page))
    };

    private static void AssertGeometry(PdfPageInfo info, PdfPageBox media, PdfPageBox crop, int rotation)
    {
        Assert.Equal(media, info.MediaBox);
        Assert.Equal(crop, info.CropBox);
        Assert.Equal(rotation, info.Rotation);
    }

    private static void AssertBaseline(PdfPageText page, string text, double x, double y)
    {
        var start = page.Text.IndexOf(text, StringComparison.Ordinal);
        Assert.True(start >= 0, "The declared stamp text was not extracted.");
        var glyph = Assert.Single(page.Glyphs, g => g.Utf16Start == start);
        Near(x, glyph.Baseline.X); Near(y, glyph.Baseline.Y);
    }

    private static void Near(double expected, double actual) => Assert.InRange(actual, expected - .000001, expected + .000001);

    private static async Task<byte[]> Download(HttpClient client, string route)
    {
        using var response = await client.GetAsync(route, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        AssertHeaders(response);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 1_048_576);
        return bytes;
    }

    private static void AssertHeaders(HttpResponseMessage response)
    {
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
}
