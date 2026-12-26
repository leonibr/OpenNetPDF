using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2AdditionalFilterDemoTests
{
    private const string Route = "/features/PDF-006/stream-features";

    [Fact]
    public async Task PageAdvertisesAllFixedDrawingWorkflowsAndTheInspectionBoundary()
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(Route, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (object[] row in DrawingRecipes())
            Assert.Contains($"handler=Describe&amp;preset={row[0]}&amp;workflow={row[1]}", html);
        Assert.Contains("Parameter presence does not prove supported parameter semantics", html);
        Assert.Contains("not codec conformance or performance evidence", html);
    }

    // Literal consumer expectations; no sample preset list or encoder is an oracle.
    public static IEnumerable<object[]> DrawingRecipes()
    {
        foreach (string workflow in new[] { "sync", "async", "scratch" })
            foreach (string preset in new[] { "run", "lzw0", "lzw1", "lzw-special", "lzw0-widths", "lzw1-widths", "mixed",
                "tiff1", "tiff2", "tiff4", "tiff8", "tiff16", "png10", "png11", "png12", "png13", "png14", "png15" })
                yield return [preset, workflow];
    }

    [Theory]
    [MemberData(nameof(DrawingRecipes))]
    public async Task FixedDrawingReportsRetainTheirFiltersThroughImportAndRotationRevision(string preset, string workflow)
    {
        using var report = await Request("Describe", preset, workflow);
        var root = report.RootElement;
        Assert.Equal(preset, root.GetProperty("preset").GetString());
        Assert.Equal(workflow, root.GetProperty("workflow").GetString());
        Geometry(root.GetProperty("geometry"), 0);
        Geometry(root.GetProperty("importedGeometry"), 0);
        Geometry(root.GetProperty("revisionGeometry"), 90);
        // The drawing contains no text; that alone says nothing about blankness.
        Assert.Equal("", root.GetProperty("text").GetString());
        Assert.Equal(0, root.GetProperty("glyphCount").GetInt32());
        Assert.Contains("Empty extracted text does not prove", root.GetProperty("drawing").GetString());
        foreach (string field in new[] { "sourceInventory", "importedInventory", "revisionInventory" })
            DrawingInventory(root.GetProperty(field), preset);
        var revision = root.GetProperty("revision");
        Assert.Equal(1, revision.GetProperty("pageCount").GetInt32());
        Assert.True(revision.GetProperty("originalBytes").GetInt64() > 0);
        Assert.True(revision.GetProperty("appendedBytes").GetInt64() > 0);
        Assert.True(revision.GetProperty("latestCrossReferenceOffset").GetInt64() >= revision.GetProperty("originalBytes").GetInt64());
        Assert.True(revision.GetProperty("replacedObjects").GetInt32() > 0);
        Assert.Equal(0, revision.GetProperty("freedObjects").GetInt32());
        Assert.False(revision.GetProperty("cleanupFailed").GetBoolean());
        var independent = root.GetProperty("independentControl");
        Assert.Equal(new[] { 256, 45, 258, 258, 65, 259, 66, 257 }, independent.GetProperty("table7Codes").EnumerateArray().Select(c => c.GetInt32()));
        Assert.Equal("800B6050220C0C8501", independent.GetProperty("packedHex").GetString());
        Assert.Equal("-----A---B", independent.GetProperty("decodedAscii").GetString());
        Assert.False(independent.GetProperty("executedByThisRecipe").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(DrawingRecipes))]
    public async Task ImportedDownloadsHaveSafeHeadersAndActualPathPaintAfterSourceDisposal(string preset, string workflow)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{Route}?handler=Download&preset={preset}&workflow={workflow}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal("fixed-filter-import.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 5, 1_048_576);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        using var source = new MemoryStream(bytes, false);
        using var document = PdfDocument.Open(source, new PdfOpenOptions
        {
            LeaveOpen = true, MaxInputBytes = 1_048_576, MaxPages = 8, MaxIndirectObjects = 128,
            MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 1_048_576,
            MaxContentOperatorsPerPage = 2048, MaxPredictorRowBytes = 4096,
            MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 40_000_000
        }, TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        var page = document.GetPageInfo(0, TestContext.Current.CancellationToken);
        Assert.Equal(new PdfPageBox(0, 0, 200, 200), page.MediaBox);
        Assert.Equal(page.MediaBox, page.CropBox);
        Assert.Equal(0, page.Rotation);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxPages = 8, MaxIndirectObjects = 128, MaxContentCommandsPerPage = 2048,
            MaxContentBytesPerStream = 65_536, MaxLifetimeContentBytes = 1_048_576,
            MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 40_000_000
        });
        builder.ImportPages(document, [0], new PdfImportOptions
        { MaxPagesPerImport = 1, MaxCopiedBytes = 1_048_576, MaxClosureObjects = 128, MaxReferenceDepth = 32 }, TestContext.Current.CancellationToken);
        var content = builder.GetPageContent(0, TestContext.Current.CancellationToken);
        int expectedPaints = preset is "lzw0-widths" or "lzw1-widths" ? 64 : preset.StartsWith("png", StringComparison.Ordinal) ? 5 : 1;
        Assert.Equal(expectedPaints, content.Elements.Count);
        Assert.All(content.Elements, element =>
        {
            Assert.Equal(PdfContentElementKind.Path, element.Kind);
            Assert.Equal("f", element.Operator);
            Assert.Null(element.Text);
        });
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("async")]
    [InlineData("scratch")]
    public async Task InventorySeparatesKnownUnknownAndUnsupportedExtensionSemantics(string workflow)
    {
        using var known = await Request("Inventory", "mixed", workflow, "&complete=true");
        Assert.True(known.RootElement.GetProperty("requireComplete").GetBoolean());
        DrawingInventory(known.RootElement.GetProperty("inventory"), "mixed");
        using var unknown = await Request("Inventory", "unknown", workflow, "&complete=true");
        var unknownInventory = unknown.RootElement.GetProperty("inventory");
        Complete(unknownInventory, true, true, 0);
        Assert.Empty(unknownInventory.GetProperty("extensions").EnumerateArray());
        var unknownStream = Assert.Single(unknownInventory.GetProperty("streams").EnumerateArray());
        Assert.Equal(4, unknownStream.GetProperty("objectNumber").GetInt32());
        Stage(Assert.Single(unknownStream.GetProperty("stages").EnumerateArray()), "AMUnknownCodec", false, "Undecoded");
        using var extension = await Request("Inventory", "extension", workflow, "&complete=true");
        var extensionInventory = extension.RootElement.GetProperty("inventory");
        Complete(extensionInventory, true, true, 0);
        var declaration = Assert.Single(extensionInventory.GetProperty("extensions").EnumerateArray());
        Assert.Equal("AM", Name(declaration.GetProperty("prefixBytes")));
        Assert.Equal(1, declaration.GetProperty("baseVersionMajor").GetInt32());
        Assert.Equal(7, declaration.GetProperty("baseVersionMinor").GetInt32());
        Assert.Equal(0, declaration.GetProperty("extensionLevel").GetInt32());
        Assert.False(declaration.GetProperty("semanticsSupported").GetBoolean());
        Assert.True(declaration.GetProperty("sourceOffset").GetInt64() > 0);
        var stream = Assert.Single(extensionInventory.GetProperty("streams").EnumerateArray());
        Stage(Assert.Single(stream.GetProperty("stages").EnumerateArray()), "RunLengthDecode", false, "GeneralDecoder");
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("async")]
    [InlineData("scratch")]
    public async Task UnresolvedCatalogReportsIncompleteExtensionScopeAndRequireCompleteRefuses(string workflow)
    {
        using var report = await Request("Inventory", "incomplete", workflow);
        var inventory = report.RootElement.GetProperty("inventory");
        Complete(inventory, true, false, 1);
        Assert.Empty(inventory.GetProperty("extensions").EnumerateArray());
        var container = Assert.Single(inventory.GetProperty("streams").EnumerateArray(), s => s.GetProperty("objectNumber").GetInt32() == 7);
        Stage(Assert.Single(container.GetProperty("stages").EnumerateArray()), "AMUnknownCodec", false, "Undecoded");
        using var refusal = await Request("Inventory", "incomplete", workflow, "&complete=true", HttpStatusCode.UnprocessableEntity);
        Diagnostic(refusal.RootElement, "UnsupportedFeature", "PDF-006", workflow == "sync" ? "InspectStreamFeatures" : "InspectStreamFeaturesAsync");
    }

    public static IEnumerable<object[]> RefusalRecipes()
    {
        foreach (string workflow in new[] { "sync", "async", "scratch" })
            foreach (string preset in new[] { "unknown", "extension", "run-trailing", "run-truncated", "lzw-no-clear", "lzw-padding", "lzw-trailing" })
                yield return [preset, workflow];
    }

    [Theory]
    [MemberData(nameof(RefusalRecipes))]
    public async Task FixedRefusalsExposeOnlyTheirCodecOrExtensionContext(string preset, string workflow)
    {
        using var report = await Request("Refusal", preset, workflow, expected: HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement;
        Assert.Equal(preset, root.GetProperty("preset").GetString());
        Assert.Equal(workflow, root.GetProperty("workflow").GetString());
        string code = preset is "run-truncated" or "lzw-no-clear" or "lzw-padding" ? "MalformedInput" : "UnsupportedFeature";
        // These fixed page streams are validated during acquisition, before
        // extraction can start. Keep the observed owning operation exact.
        string operation = "Open";
        if (workflow != "sync") operation += "Async";
        Diagnostic(root, code, preset == "extension" ? "PDF-006" : "PDF-002", operation);
        Assert.Contains("not executed or stripped", root.GetProperty("note").GetString());
    }

    [Theory]
    [InlineData("sync")]
    [InlineData("async")]
    [InlineData("scratch")]
    public async Task UnknownExtensionRefusesRotationRevisionBeforeAnyOutput(string workflow)
    {
        using var report = await Request("RevisionRefusal", "extension", workflow, expected: HttpStatusCode.UnprocessableEntity);
        Diagnostic(report.RootElement, "UnsupportedFeature", "PDF-006", workflow == "sync" ? "SaveRevision" : "SaveRevisionAsync");
        Assert.Equal(0, report.RootElement.GetProperty("destinationBytes").GetInt64());
    }

    [Theory]
    [InlineData("Describe", "unlisted", "sync")]
    [InlineData("Download", "unlisted", "sync")]
    [InlineData("Inventory", "unlisted", "sync")]
    [InlineData("Refusal", "unlisted", "sync")]
    [InlineData("Describe", "run", "invalid")]
    [InlineData("Download", "run", "invalid")]
    [InlineData("Inventory", "run", "invalid")]
    [InlineData("Refusal", "unknown", "invalid")]
    [InlineData("RevisionRefusal", "extension", "invalid")]
    [InlineData("Describe", "unknown", "sync")]
    [InlineData("Download", "extension", "sync")]
    [InlineData("Refusal", "run", "sync")]
    [InlineData("Refusal", "incomplete", "sync")]
    public async Task BadSelectorsAreRejectedWithSafeHeaders(string handler, string preset, string workflow)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"{Route}?handler={handler}&preset={preset}&workflow={workflow}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Headers(response);
        Assert.Null(response.Content.Headers.ContentDisposition);
    }

    [Theory]
    [InlineData("Page")]
    [InlineData("Describe")]
    [InlineData("Download")]
    [InlineData("Inventory")]
    [InlineData("Refusal")]
    [InlineData("RevisionRefusal")]
    public async Task PreCancelledHandlersPreserveCallerCancellationBeforeWritingHeaders(string handler)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new AdditionalFiltersModel { PageContext = new PageContext { HttpContext = context } };
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            switch (handler)
            {
                case "Page": page.OnGet(); break;
                case "Describe": await page.OnGetDescribeAsync(); break;
                case "Download": await page.OnGetDownloadAsync(); break;
                case "Inventory": await page.OnGetInventoryAsync(); break;
                case "Refusal": await page.OnGetRefusalAsync(); break;
                default: await page.OnGetRevisionRefusalAsync(); break;
            }
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }

    private static void DrawingInventory(JsonElement inventory, string preset)
    {
        Complete(inventory, true, true, 0);
        Assert.Empty(inventory.GetProperty("extensions").EnumerateArray());
        var stream = Assert.Single(inventory.GetProperty("streams").EnumerateArray(), s => s.GetProperty("stages").GetArrayLength() != 0);
        Assert.True(stream.GetProperty("sourceOffset").GetInt64() > 0);
        Assert.Equal(0, stream.GetProperty("generation").GetInt32());
        var stages = stream.GetProperty("stages");
        if (preset == "mixed")
        {
            Assert.Equal(3, stages.GetArrayLength());
            Stage(stages[0], "ASCIIHexDecode", false, "GeneralDecoder");
            Stage(stages[1], "RunLengthDecode", false, "GeneralDecoder");
            Stage(stages[2], "LZWDecode", true, "GeneralDecoder");
        }
        else Stage(Assert.Single(stages.EnumerateArray()), preset == "run" ? "RunLengthDecode" : "LZWDecode", preset is not ("run" or "lzw-special"), "GeneralDecoder");
    }

    private static void Complete(JsonElement inventory, bool filters, bool extensions, int uninspected)
    {
        Assert.Equal(filters, inventory.GetProperty("filterInventoryComplete").GetBoolean());
        Assert.Equal(extensions, inventory.GetProperty("extensionInspectionComplete").GetBoolean());
        Assert.Equal(uninspected, inventory.GetProperty("uninspectedObjectCount").GetInt32());
        Assert.Contains("ParameterPresent does not validate parameters", inventory.GetProperty("scope").GetString());
    }

    private static void Stage(JsonElement stage, string name, bool parameters, string capability)
    {
        Assert.Equal(name, Name(stage.GetProperty("nameBytes")));
        Assert.Equal(parameters, stage.GetProperty("parameterPresent").GetBoolean());
        Assert.Equal(capability, stage.GetProperty("capability").GetString());
    }

    private static string Name(JsonElement bytes) => Encoding.ASCII.GetString(bytes.EnumerateArray().Select(b => b.GetByte()).ToArray());
    private static void Geometry(JsonElement geometry, int rotation)
    {
        Assert.Equal(0, geometry.GetProperty("pageIndex").GetInt32());
        Assert.Equal(rotation, geometry.GetProperty("rotation").GetInt32());
        foreach (string name in new[] { "mediaBox", "cropBox" })
        {
            var box = geometry.GetProperty(name);
            Assert.Equal(0, box.GetProperty("left").GetDouble()); Assert.Equal(0, box.GetProperty("bottom").GetDouble());
            Assert.Equal(200, box.GetProperty("right").GetDouble()); Assert.Equal(200, box.GetProperty("top").GetDouble());
        }
    }
    private static void Diagnostic(JsonElement report, string code, string feature, string operation)
    {
        Assert.Equal(code, report.GetProperty("code").GetString());
        Assert.Equal(feature, report.GetProperty("featureId").GetString());
        Assert.Equal(operation, report.GetProperty("operation").GetString());
    }
    private static void Headers(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
    private static async Task<JsonDocument> Request(string handler, string preset, string workflow, string extra = "", HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        client.Timeout = TimeSpan.FromMinutes(3);
        using var response = await client.GetAsync($"{Route}?handler={handler}&preset={preset}&workflow={workflow}{extra}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == expected, $"{handler}/{preset}/{workflow}: {response.StatusCode}: {body}");
        Headers(response);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Null(response.Content.Headers.ContentDisposition);
        return JsonDocument.Parse(body);
    }
}
