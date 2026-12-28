namespace OpenNetPdf.Samples.Web;

internal static class FormFillSample
{
    internal static readonly string[] Recipes = ["text", "aligned", "native-tx", "native-redesign", "native-offset",
        "native-reflected", "native-rotated", "native-group-layer", "cff", "native-cff", "widgetless", "regenerate"];
    internal static readonly string[] Controls = ["overflow", "unknown-field", "duplicate-update", "wrong-kind", "password-value",
        "native-ambiguous", "native-outside-text"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 2, MaxIndirectObjects = 256,
        MaxFormFields = 64, MaxFormWidgets = 64, MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 65536, MaxFormAppearanceBytes = 65536, MaxFormNodes = 4096,
        MaxContentBytesPerStream = 1048576, MaxAccountedStorageBytes = 33554432,
        MaxWorkPerOperation = 50000000, MaxLifetimeWork = 250000000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfFormDefinition Definition(string recipe, PdfFont font) => new([
        new PdfTextFieldDefinition("profile.name", new(font, 12, .1m, .2m, .4m))
        {
            Value = "Before", DefaultValue = "Independent reset",
            MaximumLength = 200, Quadding = recipe == "aligned" ? PdfFormQuadding.Right : PdfFormQuadding.Left,
            Widgets = recipe == "widgetless" ? [] : [new(0, new(30, 650, 350, 710)), new(1, new(30, 650, 350, 710))]
        }
    ]);

    private static PdfFormAppearanceOptions Style(PdfFont font, bool replace) => new()
    {
        ReplaceNativeAppearance = replace,
        Styles = [new("profile.name") { TextStyle = new(font, 12, .1m, .2m, .4m) }]
    };

    internal static async Task<PdfFont> CffFont(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(FormFillSample).Assembly.GetManifestResourceStream("sample-form-sans-regular.otf")
            ?? throw new InvalidOperationException("The fixed licensed CFF font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Full,
            MaxInputBytes = 4_194_304, MaxTables = 64, MaxGlyphs = 32_768 };
        return asynchronous ? await builder.EmbedOpenTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(input, options, token);
    }

    internal static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(FormFillSample).Assembly.GetManifestResourceStream("sample-form-text-regular.ttf")
            ?? throw new InvalidOperationException("The fixed licensed form font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Full,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(input, options, token);
    }

    private static async Task ImportFixture(PdfDocumentBuilder builder, string kind, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(FormFillSample).Assembly.GetManifestResourceStream($"sample-form-appearances/native-text-{kind}.pdf")
            ?? throw new InvalidOperationException("The fixed original appearance input is missing.");
        var source = asynchronous ? await PdfDocument.OpenAsync(input, FormAppearanceSampleOptions.Open(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, FormAppearanceSampleOptions.Open(), token);
        try
        {
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262_144,
                MaxClosureObjects = 256, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
            else builder.ImportPages(source, [0, 1], options, token);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        using var native = ContentInventorySample.Slab();
        PdfForm? before, after;
        using (var builder = Builder())
        {
            var font = recipe is "cff" or "native-cff" ? await CffFont(builder, asynchronous, token).ConfigureAwait(false)
                : await Font(builder, asynchronous, token).ConfigureAwait(false);
            if (recipe is "native-offset" or "native-reflected" or "native-rotated" or "native-group-layer" or "native-cff")
                await ImportFixture(builder, recipe == "native-cff" ? "offset" : recipe["native-".Length..], asynchronous, token).ConfigureAwait(false);
            else if (recipe is "native-tx" or "native-redesign")
            {
                using (var sourceBuilder = Builder())
                {
                    sourceBuilder.AddPage(PdfPageSize.Letter); sourceBuilder.AddPage(PdfPageSize.Letter);
                    var sourceFont = await Font(sourceBuilder, asynchronous, token).ConfigureAwait(false);
                    sourceBuilder.SetForm(Definition("text", sourceFont), token);
                    if (recipe == "native-tx") sourceBuilder.RegenerateFormAppearances(Style(sourceFont, false), token);
                    await ContentInventorySample.Save(sourceBuilder, native, asynchronous, token).ConfigureAwait(false);
                }
                native.Position = 0;
                var source = asynchronous ? await PdfDocument.OpenAsync(native, FormAppearanceSampleOptions.Open(), token).ConfigureAwait(false)
                    : PdfDocument.Open(native, FormAppearanceSampleOptions.Open(), token);
                try
                {
                    var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262_144, MaxClosureObjects = 256,
                        MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                    if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, [0, 1], options, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            }
            else
            {
                builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
                builder.SetForm(Definition(recipe, font), token);
            }
            before = builder.GetForm(token);
            var appearance = Style(font, recipe == "native-redesign");
            if (recipe == "regenerate") builder.RegenerateFormAppearances(appearance, token);
            else builder.FillForm([new PdfFormTextUpdate("profile.name", "After update")], appearance, token);
            after = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(output, FormAppearanceSampleOptions.Open(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, FormAppearanceSampleOptions.Open(), token);
        PdfForm? roundtrip; PdfOptionalContent graph;
        try
        {
            roundtrip = asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token);
            graph = asynchronous ? await reader.GetOptionalContentAsync(token).ConfigureAwait(false) : reader.GetOptionalContent(token);
        }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
            before = FormInventorySample.Project(before), after = FormInventorySample.Project(after),
            roundtrip = FormInventorySample.Project(roundtrip), graph, repeatedSaveBytes = repeated.Length,
            note = "Fixed plain-text fill/regeneration with an explicit owned Full font. Native Tx imports a generated AP before replacing its variable text; native-redesign imports absent AP and explicitly permits canonical white/background/border replacement. All native sources close before destination edits. Defaults stay independent, widgetless values need no AP, and in-memory mutations remain synchronous. Snapshots and repeated-save lengths are observations, not visual/roundtrip assertions. No secrets, uploads, host fonts or actions." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder();
        bool nativeControl = control is "native-ambiguous" or "native-outside-text";
        if (!nativeControl) { builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter); }
        var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
        if (nativeControl) await ImportFixture(builder, control["native-".Length..], asynchronous, token).ConfigureAwait(false);
        else builder.SetForm(control == "password-value"
            ? new([new PdfTextFieldDefinition("profile.name", new(font)) { Flags = PdfFormFieldFlags.Password, Value = "", DefaultValue = "" }])
            : Definition("text", font), token);
        var before = builder.GetForm(token);
        PdfFormFieldUpdate[] updates = control switch
        {
            "overflow" => [new PdfFormTextUpdate("profile.name", new string('W', 150))],
            "unknown-field" => [new PdfFormTextUpdate("missing", "After")],
            "duplicate-update" => [new PdfFormTextUpdate("profile.name", "First"), new PdfFormTextUpdate("profile.name", "Second")],
            "wrong-kind" => [new PdfFormCheckBoxUpdate("profile.name", "Yes")],
            "password-value" => [new PdfFormTextUpdate("profile.name", "fixed-refused-example")],
            "native-ambiguous" or "native-outside-text" => [new PdfFormTextUpdate("profile.name", "After")],
            _ => throw new ArgumentOutOfRangeException(nameof(control))
        };
        var appearance = Style(font, false); object? diagnostic = null;
        try { builder.FillForm(updates, appearance, token); }
        catch (ArgumentException error) when (control is ("unknown-field" or "duplicate-update" or "wrong-kind" or "password-value")
            && error.GetType() == typeof(ArgumentException) && error.ParamName == "updates")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (PdfException error) when ((control == "overflow" || nativeControl) && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041"
            && error.Operation == "FillForm" && error.LimitName is null)
        { diagnostic = new { error.Code, error.FeatureId, error.Operation }; }
        if (diagnostic is null) throw new InvalidOperationException("The plain-text fill refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused = true, diagnostic,
            before = FormInventorySample.Project(before), after = FormInventorySample.Project(builder.GetForm(token)),
            note = "A valid form, font and immutable candidate are prepared before the narrow FillForm catch. Before/after are observations without atomicity assertions. Overflow is within scalar MaxLen but cannot fit the fixed-size rectangle. Password text is a fixed refused example, never user input; diagnostics do not echo it. Unrelated failures/cancellation propagate." };
    }
}
