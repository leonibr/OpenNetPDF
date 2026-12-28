using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class FormDataImportSample
{
    internal static readonly string[] Recipes = ["all-types", "native-target", "widgetless-unicode", "missing-preserve", "missing-clear", "empty-text", "null-values", "forward-references", "classic-xref"];
    internal static readonly string[] Controls = ["unknown-field", "duplicate-field", "unknown-state", "ambiguous-list", "rich-mismatch", "password-value", "external-file", "input-cap"];
    private const string RichBefore = "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>Before style</p></body>";
    private static string RichAfter => RichBefore.Replace("Before style", "Updated style", StringComparison.Ordinal);
    private const string RichStyle = "font-family:ABeeZee;font-size:12pt";
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 4, MaxIndirectObjects = 1024, MaxFormFields = 32,
        MaxFormWidgets = 32, MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 524_288, MaxFormNodes = 32_768,
        MaxContentBytesPerStream = 524_288, MaxAccountedStorageBytes = 268_435_456,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    });
    private static PdfFormWidgetDefinition Widget(int page, int row) => new(page, new(30, 680 - 70 * row, 350, 730 - 70 * row));

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var style = new PdfFormTextStyle(font, 12);
        if (recipe is "nested-names" or "flat-names" or "duplicate-flat-nested")
            return new([new PdfTextFieldDefinition("profile.name", style) { Value = "Before", DefaultValue = "Reset" }]);
        if (recipe == "cdata-entities") return new([new PdfTextFieldDefinition("text", style)
            { Value = "Before", DefaultValue = "Reset", Flags = PdfFormFieldFlags.Multiline }]);
        if (recipe == "widgetless-unicode") return new([new PdfTextFieldDefinition("text", style) { Value = "Before", DefaultValue = "Reset" }]);
        if (recipe == "ambiguous-list") return new([new PdfListBoxFieldDefinition("list", [new("a", "Same"), new("b", "Same")], style)
            { SelectedIndexes = [0], Widgets = [Widget(0, 0)] }]);
        return new([
            new PdfTextFieldDefinition("text", style) { Value = "Before", DefaultValue = "Reset", Widgets = [Widget(0, 0), Widget(1, 0)] },
            new PdfCheckBoxFieldDefinition("check", [new(Widget(0, 1), "Yes")]) { Value = "Yes", DefaultValue = "Yes" },
            new PdfRadioFieldDefinition("radio", [new(Widget(0, 2), "One"), new(Widget(1, 2), "Two")]) { Value = "One", DefaultValue = "One" },
            new PdfComboBoxFieldDefinition("combo", [new("first-id", "One"), new("second-id", "Second")], style)
                { Value = "One", DefaultValue = "One", Widgets = [Widget(0, 3)] },
            new PdfListBoxFieldDefinition("list", [new("first-id", "One"), new("second-id", "Second")], style)
                { SelectedIndexes = [0], DefaultSelectedIndexes = [0], MultiSelect = true, Widgets = [Widget(1, 3)] },
            new PdfTextFieldDefinition("rich", style) { Value = "Before style", RichText = new(RichBefore, RichStyle), Widgets = [Widget(1, 4)] },
            new PdfTextFieldDefinition("password", style) { Flags = PdfFormFieldFlags.Password, Value = "" },
            new PdfPushButtonFieldDefinition("push"), new PdfUnsignedSignatureFieldDefinition("unsigned")
        ]);
    }

    private static PdfFormDataImportOptions Options(string recipe, PdfFont font) => new()
    {
        LeaveOpen = false,
        MissingValueBehavior = recipe == "missing-clear" ? PdfFormDataMissingValueBehavior.ClearNamedFields : PdfFormDataMissingValueBehavior.Preserve,
        MaxFields = 64, MaxDepth = 16, MaxValues = 256, MaxTextBytes = 65_536,
        MaxNodes = 8192, MaxIndirectObjects = 256, MaxTokenBytes = 16_384,
        MaxInputBytes = recipe == "input-cap" ? 16 : 65_536, MaxWork = 100_000_000,
        MaxAccountedStorageBytes = 134_217_728, Deadline = TimeSpan.FromSeconds(60),
        Appearances = new() { ReplaceNativeAppearance = recipe == "native-target", Styles = recipe == "missing-preserve" ? []
            : recipe is "nested-names" or "flat-names" or "duplicate-flat-nested" ? [new("profile.name") { TextStyle = new(font, 12) }]
            : recipe == "cdata-entities" ? [new("text") { TextStyle = new(font, 12) }]
            : recipe is "widgetless-unicode" or "empty-text" or "forward-references" ? [new("text") { TextStyle = new(font, 12) }]
            : recipe == "ambiguous-list" ? [new("list") { TextStyle = new(font, 12) }]
            : [new("text") { TextStyle = new(font, 12) },
            new("combo") { TextStyle = new(font, 12) }, new("list") { TextStyle = new(font, 12) },
            new("rich") { TextStyle = new(font, 12), RichTextFontFamily = "ABeeZee" }] }
    };

    private static byte[] Input(string recipe)
    {
        string Leaf(string name, string value = "") => "<< /T " + Text(name) + " " + value + " >>";
        const string witness = "/Opt [(One) (Second)]";
        string fields = recipe switch
        {
            "widgetless-unicode" => Leaf("text", "/V " + Text("Ação — 日本語")),
            "missing-preserve" or "missing-clear" => Leaf("text") + Leaf("check") + Leaf("radio")
                + Leaf("combo", witness) + Leaf("list", witness) + Leaf("rich") + Leaf("push") + Leaf("unsigned"),
            "empty-text" => Leaf("text", "/V ()"),
            "null-values" => Leaf("text", "/V null") + Leaf("check", "/V null") + Leaf("radio", "/V null")
                + Leaf("combo", witness + " /V null") + Leaf("list", witness + " /V []") + Leaf("rich", "/V null"),
            "unknown-field" => Leaf("text", "/V (Valid staged change)") + Leaf("missing", "/V (Other)"),
            "duplicate-field" => Leaf("text", "/V (One)") + Leaf("text", "/V (Second)"),
            "unknown-state" => Leaf("check", "/V /NotAState"),
            "ambiguous-list" => Leaf("list", "/Opt [(Same) (Same)] /V (Same)"),
            "rich-mismatch" => Leaf("rich", "/V (Different) /RV " + Text(RichAfter)),
            "password-value" => Leaf("password", "/V (Synthetic prohibited example)"),
            _ => Leaf("text", "/V (Updated text)") + Leaf("check", "/V /Off") + Leaf("radio", "/V /Two")
                + Leaf("combo", witness + " /V (Second)") + Leaf("list", witness + " /V [(Second)]")
                + Leaf("rich", "/V (Updated style) /RV " + Text(RichAfter)) + Leaf("push") + Leaf("unsigned")
        };
        string extra = recipe == "external-file" ? "/F (https://example.invalid/unopened.pdf)" : "";
        string[] objects = recipe == "forward-references"
            ? ["<< /FDF << /Fields [2 0 R] >> >>", Leaf("text", "/V 3 0 R"), "(Updated through forward reference)"]
            : ["<< /FDF << /Fields [" + fields + "] " + extra + " >> /Version /1.5 >>"];
        // Fixed original input authoring. Offsets count emitted ASCII syntax bytes;
        // all Unicode strings are explicit UTF-16BE hex, never raw syntax.
        var output = new StringBuilder("%FDF-1.2\n"); var offsets = new int[objects.Length];
        for (int i = 0; i < objects.Length; i++)
        { offsets[i] = output.Length; output.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        if (recipe == "classic-xref")
        {
            int start = output.Length;
            output.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
            foreach (int offset in offsets) output.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            output.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(start).Append("\n%%EOF\n");
        }
        else output.Append("trailer\n<< /Root 1 0 R >>\n%%EOF\n");
        return Encoding.ASCII.GetBytes(output.ToString());
    }

    private static string Text(string value) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(value)) + ">";

    private static async Task ImportNativeTarget(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var bytes = ContentInventorySample.Slab();
        using (var original = Builder())
        {
            original.AddPage(PdfPageSize.Letter); original.AddPage(PdfPageSize.Letter);
            var sourceFont = await FormFillSample.Font(original, asynchronous, token).ConfigureAwait(false);
            original.SetForm(Definition("all-types", sourceFont), token);
            await ContentInventorySample.Save(original, bytes, asynchronous, token).ConfigureAwait(false);
        }
        bytes.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(bytes, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(bytes, ContentInventorySample.OpenOptions(), token);
        try
        {
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 1_048_576,
                MaxClosureObjects = 1024, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
            else builder.ImportPages(source, [0, 1], options, token);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<FormFillSample.Result> Run(string recipe, PdfFormDataFormat format, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(RecipesFor(format), recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); PdfFormDataImportResult imported;
        object? before, after; bool sourceClosed; long firstSave;
        using (var builder = Builder())
        {
            var font = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            if (recipe == "native-target") await ImportNativeTarget(builder, asynchronous, token).ConfigureAwait(false);
            else
            {
                builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
                builder.SetForm(Definition(recipe, font), token);
            }
            before = FormInventorySample.Project(builder.GetForm(token));
            using var source = new ForwardOnlyInput(Input(recipe, format));
            imported = asynchronous ? await builder.ImportFormDataAsync(source, format, Options(recipe, font), token).ConfigureAwait(false)
                : builder.ImportFormData(source, format, Options(recipe, font), token);
            sourceClosed = source.Closed; after = FormInventorySample.Project(builder.GetForm(token));
            if (asynchronous) await builder.SaveAsync(output, cancellationToken: token).ConfigureAwait(false);
            else builder.Save(output, cancellationToken: token);
            firstSave = output.Length; output.SetLength(0); output.Position = 0;
            if (asynchronous) await builder.SaveAsync(output, cancellationToken: token).ConfigureAwait(false);
            else builder.Save(output, cancellationToken: token);
        }
        output.Position = 0;
        var document = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfForm? reopened;
        try { reopened = asynchronous ? await document.GetFormAsync(token).ConfigureAwait(false) : document.GetForm(token); }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, format = format.ToString(), asynchronous, imported,
            sourceClosedBeforeSave = sourceClosed, nativePdfSourceClosedBeforeApplication = recipe == "native-target" ? (bool?)true : null,
            explicitNativeRedesign = recipe == "native-target", before, after, reopened = FormInventorySample.Project(reopened), firstSaveBytes = firstSave,
            secondSaveBytes = output.Length,
            note = "Fixed original interchange input, explicit owned font, forward-only source, one atomic application, source cleanup before publication and two saves. Snapshots are redacted and detached; observations do not assert correctness or appearance. Current values change independently of defaults/history. No upload, secret, external resource, submission or action execution." });
    }

    internal static async Task<object> Control(string control, PdfFormDataFormat format, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(ControlsFor(format), control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder(); builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        builder.SetForm(Definition(control, font), token);
        var before = FormInventorySample.Project(builder.GetForm(token));
        using var source = new ForwardOnlyInput(Input(control, format));
        try
        {
            if (asynchronous) await builder.ImportFormDataAsync(source, format, Options(control, font), token).ConfigureAwait(false);
            else builder.ImportFormData(source, format, Options(control, font), token);
        }
        catch (PdfException error) when (error.Operation == (asynchronous ? "ImportFormDataAsync" : "ImportFormData")
            && (control == "input-cap" ? error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxInputBytes"
                : error.FeatureId == "PDF-042" && error.LimitName is null
                    && error.Code == ControlCode(control)))
        {
            return new { control, format = format.ToString(), asynchronous, refused = true, diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName },
                sourceClosed = source.Closed, before, after = FormInventorySample.Project(builder.GetForm(token)),
                note = "Valid target setup precedes the narrow importer catch. No value/password/XML is echoed. Before/after reports are observations rather than executed rollback comparisons; unrelated failures propagate." };
        }
        throw new InvalidOperationException("The form import refusal unexpectedly succeeded.");
    }

    private sealed class ForwardOnlyInput(byte[] data) : Stream
    {
        private readonly MemoryStream input = new(data, writable: false);
        internal bool Closed { get; private set; }
        public override bool CanRead => !Closed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => input.Read(buffer, offset, Math.Min(count, 17));
        public override int Read(Span<byte> buffer) => input.Read(buffer[..Math.Min(buffer.Length, 17)]);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            input.ReadAsync(buffer[..Math.Min(buffer.Length, 17)], cancellationToken);
        protected override void Dispose(bool disposing) { if (disposing) input.Dispose(); Closed = true; base.Dispose(disposing); }
        public override async ValueTask DisposeAsync() { await input.DisposeAsync().ConfigureAwait(false); Closed = true; GC.SuppressFinalize(this); }
        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
