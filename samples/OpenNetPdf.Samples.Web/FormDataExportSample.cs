namespace OpenNetPdf.Samples.Web;

internal static class FormDataExportSample
{
    internal static readonly string[] Recipes = ["authored", "native", "absent", "name-only", "selection", "empty-selection", "rich-text"];
    internal static readonly string[] Controls = ["ambiguous-list", "rich-mismatch", "xml-control-character", "output-cap"];
    internal sealed record Result(byte[] Data, object Description);

    private static PdfFormDataExportOptions Options(string recipe) => new()
    {
        LeaveOpen = true, MaxOutputBytes = 65_536, MaxFields = 64, MaxDepth = 16,
        MaxValues = 256, MaxTextBytes = 65_536, MaxNodes = 4096, MaxIndirectObjects = 256,
        MaxTokenBytes = 8192, MaxWork = 10_000_000, MaxAccountedStorageBytes = 4_194_304,
        Deadline = TimeSpan.FromSeconds(30),
        FieldNames = recipe == "empty-selection" ? [] : recipe == "selection" ? ["profile.name", "preferences.combo"]
            : recipe == "native" ? ["profile", "check", "radio", "combo", "password", "inert-button", "unsigned", "widgetless"] : null
    };

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var style = new PdfFormTextStyle(font);
        if (recipe == "ambiguous-list") return new([new PdfListBoxFieldDefinition("ambiguous", [new("a", "Same"), new("b", "Same")], style)
            { SelectedIndexes = [0] }]);
        if (recipe == "xml-control-character") return new([new PdfTextFieldDefinition("control", style) { Value = "Before\u0001After" }]);
        if (recipe == "name-only") return new([new PdfTextFieldDefinition("profile.absent", style),
            new PdfTextFieldDefinition("profile.empty", style) { Value = "" },
            new PdfListBoxFieldDefinition("preferences.none", [new("one-id", "One")], style)]);
        if (recipe is "rich-text" or "rich-mismatch") return new([new PdfTextFieldDefinition("profile.rich", style)
        {
            Value = recipe == "rich-mismatch" ? "Different fallback" : "Rich text", DefaultValue = "Independent default",
            RichText = new("<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p><b>Rich</b> text</p></body>", "font-size:12pt")
        }]);
        return new([
            new PdfTextFieldDefinition("profile.name", style) { Value = "Ashley & <example> — ação\r\nSecond line", Flags = PdfFormFieldFlags.Multiline },
            new PdfTextFieldDefinition("profile.readonly", style) { Value = "Read-only data is exportable", Flags = PdfFormFieldFlags.ReadOnly },
            new PdfTextFieldDefinition("private.password", style) { Flags = PdfFormFieldFlags.Password, Value = "" },
            new PdfTextFieldDefinition("private.noexport", style) { Flags = PdfFormFieldFlags.NoExport, Value = "Fixed omitted example" },
            new PdfCheckBoxFieldDefinition("preferences.check", [new(new(0, new(30, 650, 80, 680)), "Yes")]) { Value = "Yes" },
            new PdfRadioFieldDefinition("preferences.radio", [new(new(0, new(90, 650, 140, 680)), "One"), new(new(1, new(90, 650, 140, 680)), "Two")]) { Value = "Two" },
            new PdfComboBoxFieldDefinition("preferences.combo", [new("first-id", "First"), new("second-id", "Second")], style) { Value = "Second" },
            new PdfListBoxFieldDefinition("preferences.list", [new("first-id", "First"), new("second-id", "Second")], style) { MultiSelect = true, SelectedIndexes = [0, 1] },
            new PdfPushButtonFieldDefinition("commands.inert"), new PdfUnsignedSignatureFieldDefinition("approval.unsigned")
        ]);
    }

    internal static async Task<Result> Run(string recipe, PdfFormDataFormat format, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab();
        PdfFormDataExportResult report;
        if (recipe == "native")
        {
            using var input = typeof(FormDataExportSample).Assembly.GetManifestResourceStream("sample-forms/all-types.pdf")
                ?? throw new InvalidOperationException("The fixed form input is missing.");
            var source = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
            try
            {
                report = asynchronous ? await source.ExportFormDataAsync(output, format, Options(recipe), token).ConfigureAwait(false)
                    : source.ExportFormData(output, format, Options(recipe), token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        }
        else
        {
            using var builder = FormAuthoringSample.Builder();
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            if (recipe != "absent")
            {
                var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
                builder.SetForm(Definition(recipe, font), token);
            }
            report = asynchronous ? await builder.ExportFormDataAsync(output, format, Options(recipe), token).ConfigureAwait(false)
                : builder.ExportFormData(output, format, Options(recipe), token);
        }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, format = format.ToString(), asynchronous, report,
            observedOutputBytes = output.Length,
            note = "Current values only. Password, NoExport, pushbutton and unsigned-signature omissions are explicit. Defaults, widget/AP/font data, source paths and private rich password bytes are never exchanged. Names and values are escaped; no actions, resources or URIs are emitted. Native selection intentionally excludes the ambiguous duplicate-display list. Rich fallback equals the fixed XML plain projection. Outputs are prepared demo artifacts, not executed verification or interoperability evidence." });
    }

    internal static async Task<object> Control(string control, PdfFormDataFormat format, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0 || control == "xml-control-character" && format != PdfFormDataFormat.Xfdf)
            throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        builder.SetForm(Definition(control, font), token);
        using var output = ContentInventorySample.Slab(); output.WriteByte(42);
        long before = output.Length;
        var options = control == "output-cap" ? new PdfFormDataExportOptions { LeaveOpen = true, MaxOutputBytes = 1 } : Options(control);
        try
        {
            if (asynchronous) await builder.ExportFormDataAsync(output, format, options, token).ConfigureAwait(false);
            else builder.ExportFormData(output, format, options, token);
        }
        catch (PdfException error) when (error.Operation == (asynchronous ? "ExportFormDataAsync" : "ExportFormData")
            && (control == "output-cap" ? error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxOutputBytes"
                : error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-042" && error.LimitName is null))
        {
            return new { control, format = format.ToString(), asynchronous, refused = true,
                diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName },
                beforeBytes = before, afterBytes = output.Length,
                note = "A fully admitted form and existing destination prefix precede the narrow export catch. Preflight should write nothing on representability/quota failure; lengths are observations, not executed comparisons. Unrelated failures and cancellation propagate." };
        }
        throw new InvalidOperationException("The form export refusal unexpectedly succeeded.");
    }
}
