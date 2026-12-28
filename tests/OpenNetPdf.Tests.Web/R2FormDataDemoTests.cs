using System.Net;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages.Forms;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2FormDataDemoTests
{
    private static readonly string[] ExportNames = ["authored", "native", "absent", "name-only", "selection", "empty-selection", "rich-text"];
    private static readonly string[] FdfImports = ["all-types", "native-target", "widgetless-unicode", "missing-preserve", "missing-clear", "empty-text", "null-values", "forward-references", "classic-xref"];
    private static readonly string[] XfdfImports = ["all-types", "native-target", "widgetless-unicode", "missing-preserve", "missing-clear", "empty-text", "utf8-bom", "utf16-be", "utf16-le", "nested-names", "flat-names", "cdata-entities"];
    private static readonly string[] CommonControls = ["unknown-field", "duplicate-field", "unknown-state", "ambiguous-list", "rich-mismatch", "password-value", "external-file", "input-cap"];
    private static readonly string[] XmlControls = ["dtd", "xdp", "unknown-namespace", "processing-instruction", "multiple-values", "rich-without-value", "duplicate-flat-nested", "invalid-utf8", "rich-cdata"];
    private const string AuthoredText = "Ashley & <example> — ação\r\nSecond line";

    public static IEnumerable<object[]> Exports() => Cases(ExportNames, ExportNames);
    public static IEnumerable<object[]> Imports() => Cases(FdfImports, XfdfImports);
    public static IEnumerable<object[]> ImportControls() => Cases(CommonControls, CommonControls.Concat(XmlControls));
    public static IEnumerable<object[]> ExportControls() => Cases(["ambiguous-list", "rich-mismatch", "output-cap"], ["ambiguous-list", "rich-mismatch", "output-cap", "xml-control-character"]);
    private static IEnumerable<object[]> Cases(IEnumerable<string> fdf, IEnumerable<string> xfdf)
    {
        foreach (string format in new[] { "fdf", "xfdf" })
            foreach (string recipe in format == "fdf" ? fdf : xfdf)
                foreach (bool asynchronous in new[] { false, true }) yield return [format, recipe, asynchronous];
    }

    [Fact]
    public async Task PageAdvertisesEveryFixedJourneyWithoutAcceptingUploadsOrExecutingExternalReferences()
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/forms/interchange", TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.OK); Headers(response);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        foreach (string format in new[] { "fdf", "xfdf" })
        {
            foreach (string recipe in ExportNames)
                Assert.Contains($"handler=Report&amp;format={format}&amp;recipe={recipe}", html);
            foreach (string recipe in format == "fdf" ? FdfImports : XfdfImports)
                Assert.Contains($"handler=ImportReport&amp;format={format}&amp;recipe={recipe}", html);
        }
        Assert.Contains("asynchronous=false", html);
        Assert.DoesNotContain("type=\"file\"", html); Assert.DoesNotContain("href=\"https://example.invalid", html);
        Assert.DoesNotContain("synthetic-example-only", html);
    }

    [Theory]
    [MemberData(nameof(Exports))]
    public async Task ExportReportsAndDownloadedValuesHaveIndependentLiteralExpectations(string format, string recipe, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(Url("Report", format, recipe, asynchronous), TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.OK); Headers(response);
        using var report = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = report.RootElement; var result = root.GetProperty("report");
        Assert.Equal(recipe, root.GetProperty("recipe").GetString()); Assert.Equal(asynchronous, root.GetProperty("asynchronous").GetBoolean());
        string[] written = recipe switch
        {
            "absent" or "empty-selection" => [],
            "selection" => ["profile.name", "preferences.combo"],
            "name-only" => ["profile.absent", "profile.empty", "preferences.none"],
            "rich-text" => ["profile.rich"],
            "native" => ["profile", "check", "radio", "combo", "widgetless"],
            _ => ["profile.name", "profile.readonly", "preferences.check", "preferences.radio", "preferences.combo", "preferences.list"]
        };
        Strings(result.GetProperty("writtenFieldNames"), written);
        Strings(result.GetProperty("nameOnlyFieldNames"), recipe == "name-only" ? ["profile.absent", "preferences.none"] : recipe == "native" ? ["widgetless"] : []);
        var omissions = result.GetProperty("omittedFields").EnumerateArray().ToArray();
        string[] omittedNames = recipe == "authored" ? ["private.password", "private.noexport", "commands.inert", "approval.unsigned"]
            : recipe == "native" ? ["inert-button", "unsigned", "password"] : [];
        Assert.Equal(omittedNames, omissions.Select(o => o.GetProperty("fullName").GetString()));
        Assert.Equal(recipe == "authored" ? [0, 1, 2, 2] : recipe == "native" ? [2, 2, 0] : Array.Empty<int>(),
            omissions.Select(o => o.GetProperty("reason").GetInt32()));
        using var download = await client.GetAsync(Url("Download", format, recipe, asynchronous), TestContext.Current.CancellationToken);
        await Status(download, HttpStatusCode.OK); Headers(download);
        Assert.Equal(format == "fdf" ? "application/vnd.fdf" : "application/vnd.adobe.xfdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("form-values." + format, download.Content.Headers.ContentDisposition?.FileNameStar
            ?? download.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        byte[] bytes = await download.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(bytes.LongLength, result.GetProperty("bytesWritten").GetInt64());
        Assert.Equal(bytes.LongLength, root.GetProperty("observedOutputBytes").GetInt64());
        ExportWire(bytes, format, recipe);
        Assert.DoesNotContain("synthetic-example-only", root.GetRawText());
    }

    private static void ExportWire(byte[] bytes, string format, string recipe)
    {
        string text = new UTF8Encoding(false, true).GetString(bytes);
        foreach (string forbidden in new[] { "synthetic-example-only", "Fixed omitted example", "Independent default", "/AcroForm", "/SubmitForm", "example.invalid" })
            Assert.DoesNotContain(forbidden, text);
        Dictionary<string, string[]> expected = recipe switch
        {
            "absent" or "empty-selection" => [],
            "name-only" => new() { ["profile.absent"] = [], ["profile.empty"] = [""], ["preferences.none"] = [] },
            "selection" => new() { ["profile.name"] = [AuthoredText], ["preferences.combo"] = ["Second"] },
            "rich-text" => new() { ["profile.rich"] = ["Rich text"] },
            "native" => new() { ["profile"] = ["Ashley"], ["check"] = ["Yes"], ["radio"] = ["0"], ["combo"] = ["Blue"], ["widgetless"] = [] },
            _ => new() { ["profile.name"] = [AuthoredText], ["profile.readonly"] = ["Read-only data is exportable"], ["preferences.check"] = ["Yes"],
                ["preferences.radio"] = ["Two"], ["preferences.combo"] = ["Second"], ["preferences.list"] = ["First", "Second"] }
        };
        if (format == "xfdf")
        {
            XNamespace ns = "http://ns.adobe.com/xfdf/";
            var xml = XDocument.Parse(text, LoadOptions.PreserveWhitespace);
            Assert.Equal(ns + "xfdf", xml.Root!.Name);
            var fields = xml.Root.Element(ns + "fields")!;
            var leaves = fields.Descendants(ns + "field").Where(f => !f.Elements(ns + "field").Any()).ToArray();
            Assert.Equal(expected.Count, leaves.Length);
            foreach (var field in leaves)
            {
                string name = string.Join(".", field.AncestorsAndSelf(ns + "field").Reverse().Select(f => f.Attribute("name")!.Value));
                Assert.True(expected.ContainsKey(name), name);
                Assert.Equal(expected[name], field.Elements(ns + "value").Select(v => v.Value));
                if (recipe == "rich-text") Assert.Equal("Rich text", field.Element(ns + "value-richtext")!.Value);
            }
            if (recipe is "authored" or "selection")
            { Assert.Contains("&amp;", text); Assert.Contains("&lt;example&gt;", text); Assert.Contains("&#xD;", text); }
        }
        else
        {
            Assert.StartsWith("%FDF-1.2\n1 0 obj\n", text);
            Assert.EndsWith("%%EOF\n", text);
            Assert.DoesNotContain("\nxref\n", text); Assert.DoesNotContain("stream", text);
            foreach (var pair in expected)
            {
                foreach (string segment in pair.Key.Split('.')) Assert.Contains("/T " + Hex(segment), text);
                foreach (string value in pair.Value)
                {
                    if (pair.Key is "check" or "radio" or "preferences.check" or "preferences.radio") Assert.Contains("/V /" + value, text);
                    else Assert.Contains(Hex(value), text);
                }
            }
            if (expected.Count == 0) Assert.DoesNotContain("/T ", text);
            if (recipe == "rich-text") { Assert.Contains("/Version /1.5", text); Assert.Contains("/RV <FEFF", text); }
            if (recipe is "authored" or "selection" or "native") Assert.Contains("/Opt [", text);
            foreach (string forbidden in new[] { "synthetic-example-only", "Fixed omitted example", "Independent default" })
                Assert.DoesNotContain(Hex(forbidden), text);
        }
    }

    [Theory]
    [MemberData(nameof(Imports))]
    public async Task AppliedJourneysKeepLiteralTypedValuesDefaultsAndSourceOwnership(string format, string recipe, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(Url("ImportReport", format, recipe, asynchronous), TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.OK); Headers(response);
        using var report = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = report.RootElement;
        Assert.True(root.GetProperty("sourceClosedBeforeSave").GetBoolean());
        Assert.True(root.GetProperty("firstSaveBytes").GetInt64() > 0); Assert.True(root.GetProperty("secondSaveBytes").GetInt64() > 0);
        Assert.Equal(recipe == "native-target", root.GetProperty("explicitNativeRedesign").GetBoolean());
        if (recipe == "native-target") Assert.True(root.GetProperty("nativePdfSourceClosedBeforeApplication").GetBoolean());
        var imported = root.GetProperty("imported"); Assert.True(imported.GetProperty("bytesRead").GetInt64() > 0);
        string[] applied = recipe switch
        {
            "missing-preserve" => [],
            "nested-names" or "flat-names" => ["profile.name"],
            "widgetless-unicode" or "empty-text" or "forward-references" or "cdata-entities" => ["text"],
            _ => ["text", "check", "radio", "combo", "list", "rich"]
        };
        Strings(imported.GetProperty("appliedFieldNames"), applied);
        Strings(imported.GetProperty("unchangedFieldNames"), recipe == "missing-preserve"
            ? ["text", "check", "radio", "combo", "list", "rich", "push", "unsigned"]
            : recipe is "widgetless-unicode" or "empty-text" or "forward-references" or "cdata-entities" or "nested-names" or "flat-names" or "null-values" ? [] : ["push", "unsigned"]);
        foreach (string stage in new[] { "before", "after", "reopened" }) ImportSnapshot(root.GetProperty(stage), recipe, format, stage == "before");
        Assert.DoesNotContain("Synthetic prohibited example", root.GetRawText());
        using var download = await client.GetAsync(Url("ImportDownload", format, recipe, asynchronous), TestContext.Current.CancellationToken);
        await Status(download, HttpStatusCode.OK); Headers(download);
        Assert.Equal("application/pdf", download.Content.Headers.ContentType?.MediaType);
        Assert.Equal("applied-form-values.pdf", download.Content.Headers.ContentDisposition?.FileNameStar
            ?? download.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        byte[] pdf = await download.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        using var source = new MemoryStream(pdf, writable: false);
        using var reader = PdfDocument.Open(source, new PdfOpenOptions { MaxInputBytes = 4_194_304, MaxPages = 2,
            MaxIndirectObjects = 2048, MaxFormFields = 64, MaxFormWidgets = 64, MaxFormNodes = 32768,
            MaxFormTextBytes = 262144, MaxFormAppearanceBytes = 524288, MaxContentBytesPerStream = 524288,
            MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, MaxAccountedStorageBytes = 268_435_456 }, cancellationToken: TestContext.Current.CancellationToken);
        var form = reader.GetForm(cancellationToken: TestContext.Current.CancellationToken); Assert.NotNull(form);
        string name = recipe is "nested-names" or "flat-names" ? "profile.name" : "text";
        var text = Assert.IsType<PdfTextFieldInfo>(Assert.Single(form.Fields, f => f.FullName == name));
        Assert.Equal(ExpectedText(recipe, before: false), text.Value); Assert.Equal("Reset", text.DefaultValue);
    }

    private static string? ExpectedText(string recipe, bool before) => before ? "Before" : recipe switch
    {
        "widgetless-unicode" => "Ação — 日本語", "nested-names" => "Nested name", "flat-names" => "Flat name",
        "cdata-entities" => "  A & <B>\rC \"D\" 'E'  ", "missing-preserve" => "Before", "missing-clear" or "null-values" => null,
        "empty-text" => "", "forward-references" => "Updated through forward reference", _ => "Updated text"
    };

    private static void ImportSnapshot(JsonElement form, string recipe, string format, bool before)
    {
        string name = recipe is "nested-names" or "flat-names" ? "profile.name" : "text";
        var field = Field(form, name); Assert.Equal("PdfTextFieldInfo", field.GetProperty("kind").GetString());
        var values = field.GetProperty("values"); Assert.Equal(ExpectedText(recipe, before), values.GetProperty("value").GetString());
        Assert.Equal("Reset", values.GetProperty("defaultValue").GetString());
        bool small = recipe is "widgetless-unicode" or "nested-names" or "flat-names" or "cdata-entities";
        Assert.Equal(small ? 0 : 2, field.GetProperty("widgets").GetArrayLength());
        if (small) { Assert.Single(form.GetProperty("fields").EnumerateArray()); return; }
        Assert.Equal(9, form.GetProperty("fields").GetArrayLength());
        bool unchanged = before || recipe is "missing-preserve" or "empty-text" or "forward-references";
        bool cleared = !before && recipe is "missing-clear" or "null-values";
        Assert.Equal(unchanged ? "Yes" : cleared ? null : "Off", Field(form, "check").GetProperty("values").GetProperty("value").GetString());
        Assert.Equal("Yes", Field(form, "check").GetProperty("values").GetProperty("defaultValue").GetString());
        Assert.Equal(unchanged ? "One" : cleared ? null : "Two", Field(form, "radio").GetProperty("values").GetProperty("value").GetString());
        Assert.Equal(unchanged ? "One" : cleared ? null : "Second", Field(form, "combo").GetProperty("values").GetProperty("value").GetString());
        var list = Field(form, "list").GetProperty("values");
        int[] indices = unchanged ? [0] : cleared ? [] : format == "fdf" ? [1] : [0, 1];
        Assert.Equal(indices, list.GetProperty("selectedIndexes").EnumerateArray().Select(i => i.GetInt32()));
        Assert.Equal(new[] { 0 }, list.GetProperty("defaultSelectedIndexes").EnumerateArray().Select(i => i.GetInt32()));
        var rich = Field(form, "rich").GetProperty("values");
        Assert.Equal(unchanged ? "Before style" : cleared ? null : "Updated style", rich.GetProperty("value").GetString());
        if (cleared) Assert.Equal(JsonValueKind.Null, rich.GetProperty("richText").ValueKind);
        else Assert.Contains(unchanged ? "Before style" : "Updated style", rich.GetProperty("richText").GetProperty("xml").GetString());
        var password = Field(form, "password").GetProperty("values");
        Assert.Equal(JsonValueKind.Null, password.GetProperty("value").ValueKind);
        // The projection hides every password value. An admitted empty password
        // has no nonempty private value, so the inventory flag stays false.
        Assert.False(password.GetProperty("valueRedacted").GetBoolean());
    }

    [Theory]
    [MemberData(nameof(ImportControls))]
    public async Task ImportControlsExposeOnlyExactDiagnosticsAndPreserveSnapshots(string format, string control, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(Url("ImportControl", format, control, asynchronous, control: true), TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.UnprocessableEntity); Headers(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement; Assert.True(root.GetProperty("refused").GetBoolean()); Assert.True(root.GetProperty("sourceClosed").GetBoolean());
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
        Diagnostic(root.GetProperty("diagnostic"), control, asynchronous, importing: true);
        foreach (string secret in new[] { "Valid staged change", "Synthetic prohibited example", "never expanded", "unopened.pdf", "NotAState", "<!DOCTYPE" })
            Assert.DoesNotContain(secret, root.GetRawText());
    }

    [Theory]
    [MemberData(nameof(ExportControls))]
    public async Task ExportControlsFailBeforeWritingOverAnExistingPrefix(string format, string control, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(Url("Control", format, control, asynchronous, control: true), TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.UnprocessableEntity); Headers(response);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = document.RootElement; Assert.True(root.GetProperty("refused").GetBoolean());
        Assert.Equal(1, root.GetProperty("beforeBytes").GetInt64()); Assert.Equal(1, root.GetProperty("afterBytes").GetInt64());
        Diagnostic(root.GetProperty("diagnostic"), control, asynchronous, importing: false);
    }

    private static void Diagnostic(JsonElement error, string control, bool asynchronous, bool importing)
    {
        bool cap = control is "input-cap" or "output-cap";
        bool unsupported = !importing || control is "ambiguous-list" or "external-file" or "dtd" or "xdp" or "unknown-namespace" or "processing-instruction" or "rich-cdata";
        Assert.Equal(cap ? "ResourceLimitExceeded" : unsupported ? "UnsupportedFeature" : "MalformedInput", error.GetProperty("code").GetString());
        Assert.Equal(cap ? "PDF-080" : "PDF-042", error.GetProperty("featureId").GetString());
        Assert.Equal((importing ? "ImportFormData" : "ExportFormData") + (asynchronous ? "Async" : ""), error.GetProperty("operation").GetString());
        Assert.Equal(cap ? importing ? "MaxInputBytes" : "MaxOutputBytes" : null, error.GetProperty("limitName").GetString());
    }

    [Theory]
    [InlineData("Report&recipe=../private")] [InlineData("Download&format=FDF")]
    [InlineData("ImportReport&recipe=null-values&format=xfdf")] [InlineData("ImportDownload&recipe=utf16-be&format=fdf")]
    [InlineData("Control&control=xml-control-character&format=fdf")] [InlineData("ImportControl&control=dtd&format=fdf")]
    [InlineData("ImportControl&control=unknown")] [InlineData("Report&format=pdf")]
    public async Task UnknownSelectorsCannotChooseAResourceOrFormat(string selector)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/forms/interchange?handler=" + selector, TestContext.Current.CancellationToken);
        await Status(response, HttpStatusCode.NotFound); Headers(response);
    }

    [Theory]
    [InlineData("page")] [InlineData("report")] [InlineData("download")] [InlineData("control")]
    [InlineData("import-report")] [InlineData("import-download")] [InlineData("import-control")]
    public async Task PrecanceledHandlersPropagateCancellationBeforeAnyRecipeWork(string kind)
    {
        using var cancel = new CancellationTokenSource(); cancel.Cancel();
        var page = new InterchangeModel { PageContext = new PageContext { HttpContext = new DefaultHttpContext { RequestAborted = cancel.Token } } };
        if (kind == "page") Assert.ThrowsAny<OperationCanceledException>(page.OnGet);
        else await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            _ = kind switch
            {
                "report" => await page.OnGetReportAsync(), "download" => await page.OnGetDownloadAsync(),
                "control" => await page.OnGetControlAsync(), "import-report" => await page.OnGetImportReportAsync(),
                "import-download" => await page.OnGetImportDownloadAsync(), _ => await page.OnGetImportControlAsync()
            };
        });
    }

    private static JsonElement Field(JsonElement form, string name) => Assert.Single(form.GetProperty("fields").EnumerateArray(), f => f.GetProperty("fullName").GetString() == name);
    private static void Strings(JsonElement values, string[] expected) => Assert.Equal(expected, values.EnumerateArray().Select(v => v.GetString()));
    private static string Hex(string value) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value)) + ">";
    private static string Url(string handler, string format, string recipe, bool asynchronous, bool control = false)
        => $"/forms/interchange?handler={handler}&format={format}&{(control ? "control" : "recipe")}={recipe}&asynchronous={asynchronous}";
    private static void Headers(HttpResponseMessage response)
    {
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
    private static async Task Status(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode == expected) return;
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Fail($"{response.RequestMessage?.RequestUri}: expected {expected}, received {response.StatusCode}: {body[..Math.Min(body.Length, 1800)]}");
    }
}
