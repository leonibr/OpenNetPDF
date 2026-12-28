namespace OpenNetPdf.Samples.Web;

internal static class FormChoiceFillSample
{
    internal static readonly string[] Recipes = ["combo", "editable", "single-list", "multiselect", "scrolled",
        "duplicate-indices", "japanese", "arabic-fallback", "widgetless", "empty", "regenerate"];
    internal static readonly string[] Controls = ["combo-export-value", "combo-ambiguity", "indices-unsorted", "indices-duplicate",
        "indices-range", "single-many", "top-index", "native-ambiguous", "newline-label", "label-overflow"];

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 2, MaxFonts = 8, MaxIndirectObjects = 1024, MaxFormFields = 16, MaxFormWidgets = 16,
        MaxFormDepth = 16, MaxFormOptions = 256, MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 524_288,
        MaxFormNodes = 8192, MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 65_536,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32, MaxContentBytesPerStream = 524_288,
        MaxLifetimeContentBytes = 8_388_608, MaxAccountedStorageBytes = 268_435_456,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var style = new PdfFormTextStyle(font, 12, .15m, .25m, .4m);
        PdfFormChoiceOption[] options = recipe switch {
            "duplicate-indices" or "combo-ambiguity" => [new("first-id", "Same"), new("second-id", "Same"), new("later-id", "Later")],
            "japanese" => [new("first-id", "日本語"), new("second-id", "日本語日本語")],
            "arabic-fallback" => [new("first-id", "للّه"), new("second-id", "للّه للّه")],
            "newline-label" => [new("first-id", "Two\nlines"), new("second-id", "Other")],
            "label-overflow" => [new("first-id", new string('W', 100)), new("second-id", "Other")],
            "empty" => [],
            _ => [new("alpha-id", "Alpha"), new("beta-id", "Beta"), new("gamma-id", "Gamma"), new("delta-id", "Delta"),
                new("epsilon-id", "Eps"), new("zeta-id", "Zeta"), new("eta-id", "Eta"), new("theta-id", "Theta")]
        };
        PdfFormWidgetDefinition[] widgets = recipe == "widgetless" ? [] :
            [new(0, new(30, 613, 300, 680)), new(1, new(30, 470, 130, 740)) { Rotation = 90 }];
        if (recipe is "combo" or "editable" or "combo-export-value" or "combo-ambiguity")
            return new([new PdfComboBoxFieldDefinition("choices.combo", options, style) {
                Editable = recipe == "editable", Value = recipe == "combo-ambiguity" ? null : "Beta",
                DefaultValue = recipe == "combo-ambiguity" ? null : "Alpha", Widgets = widgets
            }]);
        bool multi = recipe is "multiselect" or "scrolled" or "duplicate-indices" or "regenerate" or "indices-unsorted" or "indices-duplicate";
        return new([new PdfListBoxFieldDefinition("choices.list", options, style) {
            MultiSelect = multi, SelectedIndexes = options.Length == 0 ? [] : [0],
            DefaultSelectedIndexes = options.Length == 0 ? [] : [1], TopIndex = 0, Widgets = widgets
        }]);
    }

    internal static async Task<FormFillSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? before, after;
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            var seed = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            builder.SetForm(Definition(recipe, seed), token); before = builder.GetForm(token);
            var font = recipe == "japanese" ? await FormTextLayoutSample.RegisterFont(builder, "japanese", asynchronous, token).ConfigureAwait(false) : seed;
            PdfFont[] fallback = recipe == "arabic-fallback" ? [await FormTextLayoutSample.RegisterFont(builder, "arabic", asynchronous, token).ConfigureAwait(false)] : [];
            string name = recipe is "combo" or "editable" ? "choices.combo" : "choices.list";
            var appearance = new PdfFormAppearanceOptions { Styles = [new(name) {
                TextStyle = new(font, 12, .15m, .25m, .4m), FallbackFonts = fallback,
                BaseDirection = recipe == "arabic-fallback" ? PdfParagraphBaseDirection.RightToLeft : PdfParagraphBaseDirection.FirstStrong,
                Profile = recipe == "japanese" ? PdfParagraphTextProfile.Japanese : recipe == "arabic-fallback" ? PdfParagraphTextProfile.Arabic : PdfParagraphTextProfile.Latin
            }] };
            PdfFormFieldUpdate update = recipe switch {
                "combo" => new PdfFormComboBoxUpdate(name, "Gamma"), "editable" => new PdfFormComboBoxUpdate(name, "Custom stored text"),
                "multiselect" => new PdfFormListBoxUpdate(name, [1, 3]), "scrolled" => new PdfFormListBoxUpdate(name, [0, 3, 7], 2),
                "duplicate-indices" => new PdfFormListBoxUpdate(name, [1, 2], 1), "empty" => new PdfFormListBoxUpdate(name, []),
                _ => new PdfFormListBoxUpdate(name, [1])
            };
            if (recipe == "regenerate") builder.RegenerateFormAppearances(appearance, token);
            else builder.FillForm([update], appearance, token);
            after = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var first = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var second = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
            before = FormInventorySample.Project(before), after = FormInventorySample.Project(after),
            reopened = FormInventorySample.Project(first), repeatedReopened = FormInventorySample.Project(second), repeatedSaveBytes = repeated.Length,
            note = "Stored combo/list values use display text, never export IDs. Explicit indices resolve duplicate displayed list labels. Duplicate default display strings preserve DV but cannot identify a default index after reopening; no separate default-I exists. TI controls first visible row; selected offscreen rows remain selected. AP paints dark-blue/white selected rows, uses 1.2 times actual selected-font ascent-minus-descent for row height and clips the final partial row. Every label is shaped under explicit profiles/fallback, including offscreen labels; no label wraps or interactive scrolling/dropdown is generated. The fixed ASCII AMFormText input supplies the initial DA and Arabic primary; explicit Japanese/AMFormArabic Subset fonts supply the named international examples with no Full retry. Arabic uses literal LAM/LAM/SHADDA/HEH joining contexts and their actual GSUB/GPOS closure; other mapped composite glyph profiles can still refuse. Both saves reopen after builder closure. Snapshots are observations, not independent layout or rendering evidence. No uploads, secrets, host fonts or actions." });
    }

    private static async Task<PdfForm?> Reopen(Stream stream, bool asynchronous, CancellationToken token)
    {
        stream.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(stream, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(stream, ContentInventorySample.OpenOptions(), token);
        try { return asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token); }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
    }

    private static async Task ImportAmbiguous(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(FormChoiceFillSample).Assembly.GetManifestResourceStream("sample-form-appearances/native-choice-ambiguous.pdf")
            ?? throw new InvalidOperationException("The fixed original ambiguous-list input is missing.");
        var reader = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
        try
        {
            var import = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262_144, MaxClosureObjects = 256,
                MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await builder.ImportPagesAsync(reader, [0, 1], import, token).ConfigureAwait(false);
            else builder.ImportPages(reader, [0, 1], import, token);
        }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder();
        var font = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        if (control == "native-ambiguous") await ImportAmbiguous(builder, asynchronous, token).ConfigureAwait(false);
        else { builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter); builder.SetForm(Definition(control, font), token); }
        var before = builder.GetForm(token);
        bool regenerate = control is "native-ambiguous" or "newline-label" or "label-overflow";
        string name = control.StartsWith("combo-", StringComparison.Ordinal) ? "choices.combo" : "choices.list";
        PdfFormFieldUpdate update = control switch {
            "combo-export-value" => new PdfFormComboBoxUpdate(name, "alpha-id"), "combo-ambiguity" => new PdfFormComboBoxUpdate(name, "Same"),
            "indices-unsorted" => new PdfFormListBoxUpdate(name, [1, 0]), "indices-duplicate" => new PdfFormListBoxUpdate(name, [0, 0]),
            "indices-range" => new PdfFormListBoxUpdate(name, [99]), "single-many" => new PdfFormListBoxUpdate(name, [0, 1]),
            "top-index" => new PdfFormListBoxUpdate(name, [0], 99), _ => new PdfFormListBoxUpdate(name, [0])
        };
        var appearance = new PdfFormAppearanceOptions { ReplaceNativeAppearance = control == "native-ambiguous",
            Styles = [new(name) { TextStyle = new(font, 12, .15m, .25m, .4m) }] };
        object? diagnostic = null;
        try { if (regenerate) builder.RegenerateFormAppearances(appearance, token); else builder.FillForm([update], appearance, token); }
        catch (ArgumentException error) when (control is ("combo-export-value" or "indices-unsorted" or "indices-duplicate" or "indices-range" or "single-many" or "top-index")
            && error.GetType() == typeof(ArgumentException) && error.ParamName == "updates")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (PdfException error) when (control is ("combo-ambiguity" or "native-ambiguous" or "newline-label" or "label-overflow")
            && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041" && error.LimitName is null
            && error.Operation == (regenerate ? "RegenerateFormAppearances" : "FillForm"))
        { diagnostic = new { error.Code, error.FeatureId, error.Operation }; }
        if (diagnostic is null) throw new InvalidOperationException("The isolated choice refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused = true, diagnostic, before = FormInventorySample.Project(before),
            after = FormInventorySample.Project(builder.GetForm(token)),
            note = "Valid initial authoring/import and explicit font registration occur outside the narrow mutation catch. Ambiguous native V without I refuses regeneration; explicit list index updates can settle current selection. Newline/too-wide labels remain valid stored inventory but refuse this AP profile. Unrelated errors and cancellation propagate. Before/after snapshots are observations, not rollback assertions." };
    }
}
