using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2AttachmentDemoTests
{
    private const string ExtractionText = "Attachment extraction — ação, 東京.\n";
    private const string OwnedText = "Owned attachment — ação, 東京.\n";
    private const string NativeText = "Original UTF-8 text — ação, 東京.\n";
    // Literal ZIP file bytes: no archive parser, filesystem extraction or execution.
    private const string ZipHex = "504b03041400000000000048525d99854dd11000000010000000080000006e6f74652e7478745a4950206174746163686d656e742e0a504b010214031400000000000048525d99854dd11000000010000000080000000000000000000000a481000000006e6f74652e747874504b0506000000000100010036000000360000000000";

    [Theory]
    [InlineData("inspect")] [InlineData("extract")] [InlineData("create")]
    [InlineData("portfolio")] [InlineData("assembly")]
    public async Task FixedPagesUseSafeResponseHeadersAndDoNotLinkSourceNames(string area)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/attachments/" + area, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("handler=Run", html); Assert.Contains("asynchronous=false", html);
        Assert.DoesNotContain("href=\"../../", html); Assert.DoesNotContain("href=\"https://example.invalid", html);
        Assert.DoesNotContain("<input type=\"file\"", html);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task NativeInventoryKeepsUnicodeRawNamesAliasesAndDetachedSnapshots(bool asynchronous)
    {
        using var json = await Json("inspect", "Run", asynchronous); var root = json.RootElement;
        Assert.Equal("inspect", root.GetProperty("recipe").GetString());
        Assert.Equal(asynchronous, root.GetProperty("asynchronous").GetBoolean());
        NativeInventory(root.GetProperty("first"), "", false);
        NativeInventory(root.GetProperty("repeated"), "", false);
        Assert.Equal(root.GetProperty("first").GetRawText(), root.GetProperty("repeated").GetRawText());
    }

    public static IEnumerable<object[]> ExtractionCases()
    {
        foreach (string recipe in new[] { "text", "binary", "empty", "zip", "flate" })
            foreach (bool asynchronous in new[] { false, true }) yield return [recipe, asynchronous];
    }

    [Theory] [MemberData(nameof(ExtractionCases))]
    public async Task ExplicitExtractionReturnsExactPayloadAndRetainsCallerDestination(string recipe, bool asynchronous)
    {
        byte[] expected = Payload(recipe);
        using var json = await Json("extract", "Run", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        Assert.Equal(recipe, root.GetProperty("recipe").GetString());
        Assert.Equal(expected.Length, root.GetProperty("bytesWritten").GetInt64());
        Assert.Equal(expected.Length, root.GetProperty("applicationBytes").GetInt32());
        Assert.True(root.GetProperty("destinationStillWritable").GetBoolean());
        Assert.Equal(expected, root.GetProperty("decodedFileBytesBase64").GetBytesFromBase64());
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/attachments/extract?handler=Run&recipe={recipe}&asynchronous={asynchronous}&output=bytes", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/octet-stream", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment-payload.bin", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.Equal(expected, await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task AddOwnsCurrentPositionBytesAndRemovalReplacementSurviveRepeatedSave(bool asynchronous)
    {
        using var json = await Json("create", "Run", asynchronous); var root = json.RootElement;
        Assert.True(root.GetProperty("inputClosedAfterAdd").GetBoolean());
        Keys(root.GetProperty("beforeRemoval"), "logical/path", "notes-copy", "notes-資料");
        Keys(root.GetProperty("afterRemoval"), "logical/path", "notes-資料");
        foreach (string field in new[] { "afterReplacement", "reopened" })
        {
            var inventory = root.GetProperty(field); Keys(inventory, "logical/path", "notes-copy", "notes-資料");
            Info(Find(inventory, "notes-資料"), "relatório.txt", "relatório.txt", "text/plain", Encoding.UTF8.GetByteCount(OwnedText));
            Info(Find(inventory, "notes-copy"), "relatório.txt", "relatório.txt", "text/plain", Encoding.UTF8.GetByteCount("Explicit replacement after removal.\n"));
            Assert.Equal(0, Find(inventory, "logical/path").GetProperty("declaredDecodedBytes").GetInt64());
        }
        foreach (string field in new[] { "builderPayloadBase64", "reopenedPayloadBase64" })
            Assert.Equal(Encoding.UTF8.GetBytes(OwnedText), root.GetProperty(field).GetBytesFromBase64());
        Assert.Equal(Encoding.UTF8.GetByteCount(OwnedText), root.GetProperty("builderBytesWritten").GetInt64());
        Assert.Equal(Encoding.UTF8.GetByteCount(OwnedText), root.GetProperty("reopenedBytesWritten").GetInt64());
        Assert.True(root.GetProperty("firstPdfBytes").GetInt64() > 0); Assert.True(root.GetProperty("repeatedPdfBytes").GetInt64() > 0);
    }

    [Theory]
    [InlineData("create", false)] [InlineData("create", true)]
    [InlineData("source", false)] [InlineData("source", true)]
    [InlineData("scalar-sort", false)] [InlineData("scalar-sort", true)]
    public async Task CollectionsPreserveTypedSchemaExactDecimalsSortAndExplicitRemoval(string recipe, bool asynchronous)
    {
        using var json = await Json("portfolio", "Run", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        if (recipe == "create")
        {
            Portfolio(root.GetProperty("authored"), true, "notes", false);
            Portfolio(root.GetProperty("reopened").GetProperty("portfolio"), true, "notes", false);
            Keys(root.GetProperty("reopened").GetProperty("attachments"), "empty", "notes");
            var removed = root.GetProperty("afterMemberRemoval");
            Assert.Equal(JsonValueKind.Null, removed.GetProperty("initialAttachmentName").ValueKind);
            Assert.Empty(removed.GetProperty("items").EnumerateArray());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("afterCollectionRemoval").ValueKind);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("clearedReopened").GetProperty("portfolio").ValueKind);
            Keys(root.GetProperty("remainingAttachments"), "empty"); Keys(root.GetProperty("clearedReopened").GetProperty("attachments"), "empty");
        }
        else
        {
            var observed = root.GetProperty("observed"); Keys(observed.GetProperty("attachments"), "file");
            Portfolio(observed.GetProperty("portfolio"), false, recipe == "source" ? null : "file", recipe == "scalar-sort");
        }
    }

    [Theory]
    [InlineData("files", false)] [InlineData("files", true)]
    [InlineData("portfolio", false)] [InlineData("portfolio", true)]
    public async Task ExplicitNamespacedAssemblyPreservesPayloadAfterSourceClosureEditsAndRevision(string recipe, bool asynchronous)
    {
        using var json = await Json("assembly", "Run", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        Keys(root.GetProperty("afterPageImport"), "local");
        string copy = recipe == "files" ? "first/alias-a" : "portfolio/file";
        string text = recipe == "files" ? NativeText : "Original portable collection payload.\n";
        var imported = root.GetProperty("imported"); Assert.Equal(recipe == "portfolio", imported.GetProperty("portfolioImported").GetBoolean());
        foreach (string name in recipe == "files" ? new[] { "alias-a", "alias-b", "reserved", "unicode-資料" } : new[] { "file" })
        {
            var mapping = Assert.Single(imported.GetProperty("names").EnumerateArray(), m => m.GetProperty("sourceName").GetString() == name);
            Assert.Equal((recipe == "files" ? "first/" : "portfolio/") + name, mapping.GetProperty("destinationName").GetString());
        }
        Assert.Equal(recipe == "files" ? 4 : 1, imported.GetProperty("names").GetArrayLength());
        Assert.Equal(Encoding.UTF8.GetBytes(text), root.GetProperty("builderFileBase64").GetBytesFromBase64());
        Assert.Equal(Encoding.UTF8.GetByteCount(text), root.GetProperty("bytesWritten").GetInt64());
        var before = root.GetProperty("beforeEdits"); var after = root.GetProperty("afterEdits");
        if (recipe == "files")
        {
            Assert.Equal(10, before.GetArrayLength()); Assert.Equal(9, after.GetArrayLength());
            Assert.DoesNotContain(after.EnumerateArray(), item => item.GetProperty("name").GetString() == "first/alias-b");
            NativeInventory(before, "first/", false, allowExtra: true);
            NativeInventory(after, "repeat/", false, allowExtra: true);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("collectionBeforeEdits").ValueKind);
        }
        else
        {
            Keys(before, "local", "portfolio/file"); Keys(after, "local", "portfolio/file");
            Portfolio(root.GetProperty("collectionBeforeEdits"), false, "portfolio/file", true, "portfolio/file");
            Assert.Equal(JsonValueKind.Null, root.GetProperty("repeated").ValueKind);
        }
        foreach (string field in new[] { "reopened", "revised" })
        {
            var reopened = root.GetProperty(field); Assert.Equal(after.GetArrayLength(), reopened.GetProperty("inventory").GetArrayLength());
            Assert.Equal(Encoding.UTF8.GetBytes(text), reopened.GetProperty("copiedFileBase64").GetBytesFromBase64());
            Assert.Equal(Encoding.UTF8.GetByteCount(text), reopened.GetProperty("bytesWritten").GetInt64());
            Assert.Equal(copy, Find(reopened.GetProperty("inventory"), copy).GetProperty("name").GetString());
            if (recipe == "portfolio") Portfolio(reopened.GetProperty("portfolio"), false, "portfolio/file", true, "portfolio/file");
            else Assert.Equal(JsonValueKind.Null, reopened.GetProperty("portfolio").ValueKind);
        }
        Assert.True(root.GetProperty("repeatedSaveBytes").GetInt64() > 0);
        Assert.True(root.GetProperty("revisionReport").GetProperty("appendedBytes").GetInt64() > 0);
    }

    public static IEnumerable<object[]> Controls()
    {
        foreach (bool asynchronous in new[] { false, true })
        {
            foreach (string value in new[] { "cycle", "unsorted", "external", "alternates", "decoded-collision" }) yield return ["inspect", value, asynchronous];
            foreach (string value in new[] { "size", "checksum", "ratio", "lifetime", "cancel" }) yield return ["extract", value, asynchronous];
            foreach (string value in new[] { "duplicate", "key-control", "traversal", "reserved" }) yield return ["create", value, asynchronous];
            foreach (string value in new[] { "type", "schema", "budget" }) yield return ["portfolio", value, asynchronous];
            foreach (string value in new[] { "collision", "duplicate-names", "portfolio-existing", "portfolio-partial", "portfolio-absent", "prefix-control", "portfolio-unresolved-initial", "portfolio-activated-initial" }) yield return ["assembly", value, asynchronous];
        }
    }

    [Theory] [MemberData(nameof(Controls))]
    public async Task FixedRefusalsKeepOwningDiagnosticAndAtomicPriorInventory(string area, string control, bool asynchronous)
    {
        using var json = await Json(area, "Control", asynchronous, "control=" + control, HttpStatusCode.UnprocessableEntity); var root = json.RootElement;
        Assert.True(root.GetProperty("refused").GetBoolean()); Assert.Equal(control, root.GetProperty("control").GetString());
        if (area == "create" || area == "assembly")
        {
            Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
            if (area == "create") Assert.True(root.GetProperty("candidateStillReadable").GetBoolean());
            else Assert.Equal(root.GetProperty("beforeCollection").GetRawText(), root.GetProperty("afterCollection").GetRawText());
            if (!control.EndsWith("-initial", StringComparison.Ordinal))
            {
                Assert.Equal(area == "create" ? control is "duplicate" or "key-control" ? "name" : "options"
                    : control is "collision" or "duplicate-names" ? "names" : "options", root.GetProperty("paramName").GetString()); return;
            }
        }
        if (control == "cancel") { Assert.True(root.GetProperty("partialOutputDiscarded").GetBoolean()); return; }
        string code = control is "ratio" or "lifetime" or "budget" ? "ResourceLimitExceeded"
            : control is "external" or "alternates" or "decoded-collision" or "portfolio-unresolved-initial" or "portfolio-activated-initial" ? "UnsupportedFeature" : "MalformedInput";
        Assert.Equal(code, root.GetProperty("code").GetString());
        Assert.Equal(code == "ResourceLimitExceeded" ? "PDF-080" : "PDF-023", root.GetProperty("featureId").GetString());
        string? limit = control switch { "ratio" => "MaxAttachmentCompressionRatio", "lifetime" => "MaxLifetimeAttachmentDecodedBytes", "budget" => "MaxPortfolioFields", _ => null };
        Assert.Equal(limit, root.GetProperty("limitName").GetString());
        string operation = root.GetProperty("operation").GetString()!;
        if (area == "extract") { Assert.Equal(asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo", operation); Assert.True(root.GetProperty("partialOutputDiscarded").GetBoolean()); }
        else if (area == "assembly") Assert.Equal(asynchronous ? "ImportAttachmentsAsync" : "ImportAttachments", operation);
        else Assert.Contains(operation, new[] { asynchronous ? "OpenAsync" : "Open", area == "inspect" ? asynchronous ? "GetAttachmentsAsync" : "GetAttachments" : asynchronous ? "GetPortfolioAsync" : "GetPortfolio" });
    }

    [Theory]
    [InlineData("inspect")] [InlineData("create")] [InlineData("portfolio")] [InlineData("assembly")]
    public async Task PdfDownloadsUseConstantNamesAndNeverAttachmentDisplayNames(string area)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/attachments/{area}?handler=Run&output=pdf", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachments-" + (area == "create" ? "created" : area) + ".pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.True(bytes.AsSpan().StartsWith("%PDF-1."u8)); Assert.InRange(bytes.Length, 100, 1_048_576);
    }

    [Theory]
    [InlineData("inspect", "output=path", 400)] [InlineData("create", "output=bytes", 400)]
    [InlineData("extract", "recipe=unknown", 404)] [InlineData("extract", "output=pdf", 400)]
    [InlineData("portfolio", "recipe=unknown", 404)] [InlineData("assembly", "recipe=unknown", 404)]
    [InlineData("inspect", "handler=Control&control=unknown", 404)] [InlineData("extract", "handler=Control&control=unknown", 404)]
    [InlineData("create", "handler=Control&control=unknown", 404)] [InlineData("portfolio", "handler=Control&control=unknown", 404)]
    [InlineData("assembly", "handler=Control&control=unknown", 404)]
    public async Task UnknownSelectorsRefuseBeforeConsumerWork(string area, string query, int status)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/attachments/{area}?{(query.StartsWith("handler=", StringComparison.Ordinal) ? "" : "handler=Run&")}{query}", TestContext.Current.CancellationToken);
        Assert.Equal((HttpStatusCode)status, response.StatusCode); Headers(response);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task PreCanceledRequestPropagatesBeforeAttachmentConsumer(bool asynchronous)
    {
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        var page = new OpenNetPdf.Samples.Web.Pages.Attachments.ExtractModel { PageContext = new PageContext { HttpContext = new DefaultHttpContext { RequestAborted = canceled.Token } } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => page.OnGetRunAsync("text", asynchronous));
    }

    private static byte[] Payload(string recipe) => recipe switch
    { "text" or "flate" => Encoding.UTF8.GetBytes(ExtractionText), "binary" => Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), "empty" => [], "zip" => Convert.FromHexString(ZipHex), _ => throw new ArgumentOutOfRangeException(nameof(recipe)) };
    private static void NativeInventory(JsonElement inventory, string prefix, bool removedAlias, bool allowExtra = false)
    {
        if (!allowExtra) Assert.Equal(removedAlias ? 3 : 4, inventory.GetArrayLength());
        foreach (string key in removedAlias ? new[] { "alias-a" } : new[] { "alias-a", "alias-b" })
        {
            var item = Find(inventory, prefix + key); Info(item, "../../pasta/relatório.txt", ".._.._pasta_relatório.txt", "text/plain", Encoding.UTF8.GetByteCount(NativeText));
            Assert.Equal("../../pasta/relatório.txt", item.GetProperty("unicodeFileName").GetString());
            Assert.Equal("../../original.txt"u8.ToArray(), item.GetProperty("originalFileNameBytes").GetBytesFromBase64());
            Assert.Equal("D:20261018090000Z", item.GetProperty("creationDate").GetString());
        }
        Info(Find(inventory, prefix + "reserved"), "CON.txt", "_CON.txt", "application/octet-stream", 0);
        var zip = Find(inventory, prefix + "unicode-資料");
        Assert.Equal("日本語/資料.zip", zip.GetProperty("displayName").GetString()); Assert.Equal("日本語_資料.zip", zip.GetProperty("suggestedFileName").GetString());
        Assert.Equal("application/zip", zip.GetProperty("mediaType").GetString());
    }
    private static void Info(JsonElement item, string display, string suggestion, string media, long bytes)
    {
        Assert.Equal(display, item.GetProperty("displayName").GetString()); Assert.Equal(suggestion, item.GetProperty("suggestedFileName").GetString());
        Assert.Equal(media, item.GetProperty("mediaType").GetString()); Assert.Equal(bytes, item.GetProperty("declaredDecodedBytes").GetInt64());
    }
    private static void Portfolio(JsonElement portfolio, bool authored, string? initial, bool scalar, string? itemName = null)
    {
        Assert.Equal(scalar ? "Tiles" : "Details", portfolio.GetProperty("view").GetString()); Assert.Equal(initial, portfolio.GetProperty("initialAttachmentName").GetString());
        var fields = portfolio.GetProperty("fields"); Assert.Equal(10, fields.GetArrayLength());
        foreach (var (key, kind) in new[] { ("Title", "Text"), ("EventDate", "Date"), ("Amount", "Number"), ("FileName", "FileName"), ("Description", "Description"), ("Modified", "ModificationDate"), ("Created", "CreationDate"), ("ByteSize", "Size"), ("PrefixOnly", "Text"), ("Empty", "Text") })
            Assert.Equal(kind, Assert.Single(fields.EnumerateArray(), f => f.GetProperty("key").GetString() == key).GetProperty("kind").GetString());
        var title = Assert.Single(fields.EnumerateArray(), f => f.GetProperty("key").GetString() == "Title");
        Assert.Equal(authored ? 0 : 9, title.GetProperty("order").GetInt32()); Assert.Equal(authored, title.GetProperty("visible").GetBoolean()); Assert.True(title.GetProperty("editable").GetBoolean());
        var sort = portfolio.GetProperty("sort"); Assert.Equal(scalar ? 1 : 2, sort.GetArrayLength());
        Assert.Equal("Title", sort[0].GetProperty("fieldKey").GetString()); Assert.False(sort[0].GetProperty("ascending").GetBoolean());
        if (!scalar) { Assert.Equal("Amount", sort[1].GetProperty("fieldKey").GetString()); Assert.True(sort[1].GetProperty("ascending").GetBoolean()); }
        var item = Assert.Single(portfolio.GetProperty("items").EnumerateArray()); Assert.Equal(itemName ?? (authored ? "notes" : "file"), item.GetProperty("attachmentName").GetString());
        var values = item.GetProperty("values"); Assert.Equal(5, values.GetArrayLength());
        JsonElement Value(string key) => Assert.Single(values.EnumerateArray(), v => v.GetProperty("fieldKey").GetString() == key);
        Assert.Equal(authored ? "Owned notes — ação" : "Original collection title — ação", Value("Title").GetProperty("value").GetProperty("value").GetString());
        Assert.Equal("Label: ", Value("Title").GetProperty("prefix").GetString());
        Assert.Equal("D:20261018090000Z", Value("EventDate").GetProperty("value").GetProperty("value").GetString());
        Assert.Equal(authored ? "0.1234567890123456789012345678" : "12.5", Value("Amount").GetProperty("value").GetProperty("exactDecimal").GetString());
        Assert.Equal(JsonValueKind.Null, Value("PrefixOnly").GetProperty("value").ValueKind); Assert.Equal("Pending: ", Value("PrefixOnly").GetProperty("prefix").GetString());
        Assert.Equal(JsonValueKind.Null, Value("Empty").GetProperty("value").ValueKind);
    }
    private static JsonElement Find(JsonElement inventory, string name) => Assert.Single(inventory.EnumerateArray(), i => i.GetProperty("name").GetString() == name);
    private static void Keys(JsonElement inventory, params string[] expected) => Assert.Equal(expected.Order(StringComparer.Ordinal), inventory.EnumerateArray().Select(i => i.GetProperty("name").GetString()).Order(StringComparer.Ordinal));
    private static void Headers(HttpResponseMessage response)
    { Assert.Equal("no-store", response.Headers.CacheControl?.ToString()); Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options"))); }
    private static async Task<JsonDocument> Json(string area, string handler, bool asynchronous, string extra = "", HttpStatusCode status = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/attachments/{area}?handler={handler}&asynchronous={asynchronous}&{extra}", TestContext.Current.CancellationToken);
        Assert.Equal(status, response.StatusCode); Headers(response); Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
}
