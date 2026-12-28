namespace OpenNetPdf.Samples.Web;

internal static class FormFlattenSample
{
    internal static readonly string[] Recipes = ["remove", "retain", "selective", "existing-normal", "all-types", "rich-text", "unicode",
        "screen", "print", "native-offset", "native-reflected", "native-rotated", "native-group-layer",
        "lifecycle-authored-clear", "lifecycle-authored-replace", "lifecycle-imported-clear", "lifecycle-imported-replace",
        "lifecycle-subset-clear", "lifecycle-subset-replace", "lifecycle-imported-subset-clear", "lifecycle-remove-painted"];
    internal static readonly string[] Controls = ["unknown-field", "duplicate-field", "nested-selection", "existing-with-style",
        "missing-normal", "button-placeholder", "nozoom", "norotate", "toggle-no-view", "annotation-order"];

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 2, MaxFonts = 8, MaxIndirectObjects = 2048, MaxFormFields = 24, MaxFormWidgets = 32,
        MaxFormDepth = 24, MaxFormOptions = 256, MaxFormNodes = 32_768, MaxFormTextBytes = 262_144,
        MaxFormAppearanceBytes = 1_048_576, MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 131_072,
        MaxContentCommandsPerPage = 16_384, MaxGraphicsStateDepth = 64, MaxContentBytesPerStream = 1_048_576,
        MaxLifetimeContentBytes = 16_777_216, MaxAccountedStorageBytes = 268_435_456,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    });

    // Match this recipe's existing producer envelope when reading and copying
    // its font-bearing APs, rather than borrowing a smaller inventory-only profile.
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 2, MaxIndirectObjects = 2048,
        MaxFormFields = 24, MaxFormWidgets = 32, MaxFormDepth = 24, MaxFormOptions = 256,
        MaxFormNodes = 32_768, MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 1_048_576,
        MaxContentOperatorsPerPage = 16_384, MaxGraphicsStateDepth = 64, MaxContentBytesPerStream = 1_048_576,
        MaxLifetimeContentBytes = 16_777_216, MaxAccountedStorageBytes = 268_435_456,
        MaxWorkPerOperation = 300_000_000, MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(60)
    };

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        if (recipe == "button-placeholder") return new([new PdfCheckBoxFieldDefinition("controls.check",
            [new(new(0, new(30, 540, 55, 565)), "Yes")]) { Value = "Yes" }]);
        var style = new PdfFormTextStyle(font, 12, .1m, .2m, .4m);
        PdfFormWidgetFlags flags = recipe switch {
            "nozoom" => PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoZoom,
            "norotate" => PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoRotate,
            "toggle-no-view" => PdfFormWidgetFlags.Print | PdfFormWidgetFlags.ToggleNoView,
            _ => PdfFormWidgetFlags.Print
        };
        var fields = new List<PdfFormFieldDefinition> {
            new PdfTextFieldDefinition("profile.name", style) { Value = recipe == "unicode" ? "日本語" : "Visible text", DefaultValue = "Independent reset",
                RichText = recipe == "rich-text" ? new("<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>Visible text</p></body>", "font:normal normal 12pt Demo;color:#102030") : null,
                Widgets = [new(0, new(30, 690, 330, 730)) { Flags = flags }, new(1, new(30, 400, 70, 700)) { Rotation = 90, Flags = flags }] },
            new PdfTextFieldDefinition("profile.remaining", style) { Value = "Retained value", DefaultValue = "Retained default",
                Widgets = [new(0, new(30, 620, 330, 660)), new(1, new(30, 620, 330, 660))] }
        };
        if (recipe is "screen" or "print") {
            fields.Add(new PdfTextFieldDefinition("policy.screen", style) { Value = "Screen only",
                Widgets = [new(0, new(30, 560, 330, 600)) { Flags = PdfFormWidgetFlags.None }] });
            fields.Add(new PdfTextFieldDefinition("policy.print", style) { Value = "Print only",
                Widgets = [new(1, new(30, 560, 330, 600)) { Flags = PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoView }] });
        }
        if (recipe is "all-types" or "button-placeholder") {
            fields.Add(new PdfCheckBoxFieldDefinition("controls.check", [new(new(0, new(30, 540, 55, 565)), "Yes")]) { Value = "Yes" });
            fields.Add(new PdfRadioFieldDefinition("controls.radio", [new(new(0, new(85, 540, 110, 565)), "First"), new(new(1, new(85, 540, 110, 565)), "Second")]) { Value = "First" });
            fields.Add(new PdfPushButtonFieldDefinition("controls.push") { Widgets = [new(0, new(30, 470, 250, 510)) { Caption = "Neutral button", DownCaption = "Pressed" }] });
            fields.Add(new PdfComboBoxFieldDefinition("controls.combo", [new("a-id", "Alpha"), new("b-id", "Beta")], style) { Value = "Beta", Widgets = [new(0, new(30, 410, 250, 450))] });
            fields.Add(new PdfListBoxFieldDefinition("controls.list", [new("a-id", "Alpha"), new("b-id", "Beta"), new("c-id", "Gamma")], style) {
                MultiSelect = true, SelectedIndexes = [0, 2], DefaultSelectedIndexes = [1], Widgets = [new(1, new(30, 400, 250, 470))] });
            fields.Add(new PdfUnsignedSignatureFieldDefinition("controls.unsigned") { Widgets = [new(1, new(30, 320, 250, 360)), new(0, new(30, 320, 30, 320)) { Flags = PdfFormWidgetFlags.Hidden }] });
        }
        return new(fields);
    }

    private static PdfFormAppearanceOptions Styles(PdfForm? form, PdfFont font, string? selected = null,
        bool japanese = false, PdfFont? latinFont = null, PdfFont? choiceFont = null) => new() {
        ReplaceNativeAppearance = true,
        Styles = form?.Fields.Where(f => f is not PdfCheckBoxFieldInfo and not PdfRadioFieldInfo and not PdfUnsignedSignatureFieldInfo)
            .Where(f => selected is null || f.FullName == selected)
            .Select(f => new PdfFormAppearanceStyle(f.FullName) { TextStyle = new(
                    japanese && f.FullName == "profile.remaining" ? latinFont!
                    : f is PdfComboBoxFieldInfo or PdfListBoxFieldInfo or PdfPushButtonFieldInfo ? choiceFont ?? font : font,
                    12, .1m, .2m, .4m),
                RichTextFontFamily = f is PdfTextFieldInfo { RichText: not null } ? "Demo" : null,
                Profile = japanese && f.FullName != "profile.remaining" ? PdfParagraphTextProfile.Japanese : PdfParagraphTextProfile.Latin }).ToArray() ?? []
    };

    private static async Task Acquire(PdfDocumentBuilder destination, string recipe, bool asynchronous, CancellationToken token)
    {
        using var bytes = ContentInventorySample.Slab();
        if (recipe.StartsWith("native-", StringComparison.Ordinal)) {
            using var input = typeof(FormFlattenSample).Assembly.GetManifestResourceStream($"sample-form-appearances/native-text-{recipe[7..]}.pdf")
                ?? throw new InvalidOperationException("The fixed original appearance input is missing.");
            await input.CopyToAsync(bytes, token).ConfigureAwait(false);
        }
        else using (var sourceBuilder = Builder()) {
            sourceBuilder.AddPage(PdfPageSize.Letter); sourceBuilder.AddPage(PdfPageSize.Letter);
            var sourceFont = await FormFillSample.CffFont(sourceBuilder, asynchronous, token).ConfigureAwait(false);
            sourceBuilder.SetForm(Definition(recipe, sourceFont), token);
            if (recipe == "existing-normal") sourceBuilder.RegenerateFormAppearances(Styles(sourceBuilder.GetForm(token), sourceFont), token);
            await ContentInventorySample.Save(sourceBuilder, bytes, asynchronous, token).ConfigureAwait(false);
        }
        bytes.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(bytes, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(bytes, OpenOptions(), token);
        try {
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 16_777_216, MaxClosureObjects = 1024,
                MaxReferenceDepth = 48, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await destination.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
            else destination.ImportPages(source, [0, 1], options, token);
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<FormFillSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        if (recipe.StartsWith("lifecycle-", StringComparison.Ordinal)) return await Lifecycle(recipe, asynchronous, token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? before, after; PdfFormFlattenResult result;
        using (var builder = Builder()) {
            await Acquire(builder, recipe, asynchronous, token).ConfigureAwait(false);
            var font = await FormFillSample.CffFont(builder, asynchronous, token).ConfigureAwait(false);
            var paintFont = recipe == "unicode" ? await TypographySample.RegisterFormFont(builder, "japanese", asynchronous, token).ConfigureAwait(false) : font;
            var choiceFont = recipe == "all-types" ? await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false) : null;
            before = builder.GetForm(token);
            bool existing = recipe == "existing-normal" || recipe.StartsWith("native-", StringComparison.Ordinal);
            result = builder.FlattenForm(new() {
                FieldNames = recipe == "selective" ? ["profile.name"] : null,
                DataMode = recipe == "retain" ? PdfFormFlattenDataMode.RetainSelectedFields : PdfFormFlattenDataMode.RemoveSelectedFields,
                AppearanceMode = existing ? PdfFormFlattenAppearanceMode.PreserveExistingNormal : PdfFormFlattenAppearanceMode.Regenerate,
                View = recipe == "print" ? PdfFormFlattenView.Print : PdfFormFlattenView.Screen,
                Appearances = existing ? null : Styles(before, paintFont, recipe == "selective" ? "profile.name" : null,
                    recipe == "unicode", latinFont: font, choiceFont: choiceFont)
            }, token);
            after = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, result,
            before = FormInventorySample.Project(before), after = FormInventorySample.Project(after),
            reopened = FormInventorySample.Project(reopened), repeatedReopened = FormInventorySample.Project(repeatedReopened), repeatedSaveBytes = repeated.Length,
            note = "Two fixed pages are imported and their source closes before flattening. Regeneration uses explicit licensed Full fonts and explicit canonical redesign; existing-normal deliberately preserves admitted artwork and does not establish value/display consistency. Screen/Print suppression is deliberate. Retain keeps nonvisual field data; remove prunes selected field data from the ordinary rewrite graph. Flattening is visual conversion, not signing, redaction, sanitization or secure erasure. Text and unrelated copies can remain extractable. Owned flattened-stamp occurrence edits remain an explicit refusal boundary; ordinary inventory follows actual AP provenance. Both saves reopen after builder closure; snapshots and lengths are observations, not rendering or roundtrip verification." });
    }

    private static PdfFormDefinition LifecycleDefinition(PdfFont font, bool unicode) => new([
        new PdfTextFieldDefinition("painted", new(font, 12)) { Value = unicode ? "日本語" : "Surviving painted text",
            DefaultValue = "Independent default", Widgets = [new(0, new(30, 640, 450, 700))] }
    ]);

    private static async Task<FormFillSample.Result> Lifecycle(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        bool imported = recipe.Contains("imported", StringComparison.Ordinal), subset = recipe.Contains("subset", StringComparison.Ordinal);
        bool replacement = recipe.EndsWith("replace", StringComparison.Ordinal), removePainted = recipe == "lifecycle-remove-painted";
        using var input = ContentInventorySample.Slab(); using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? before, afterFlatten, afterSetForm, afterRemoval; PdfFormFlattenResult flattened;
        using (var builder = Builder())
        {
            if (imported)
            {
                using (var sourceBuilder = Builder())
                {
                    sourceBuilder.AddPage(PdfPageSize.Letter); sourceBuilder.AddPage(PdfPageSize.Letter);
                    var seed = await FormFillSample.CffFont(sourceBuilder, asynchronous, token).ConfigureAwait(false);
                    sourceBuilder.SetForm(LifecycleDefinition(seed, subset), token);
                    await ContentInventorySample.Save(sourceBuilder, input, asynchronous, token).ConfigureAwait(false);
                }
                input.Position = 0;
                var source = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                    : PdfDocument.Open(input, OpenOptions(), token);
                try
                {
                    var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 16_777_216, MaxClosureObjects = 1024,
                        MaxReferenceDepth = 48, Deadline = TimeSpan.FromSeconds(60) };
                    if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
                    else builder.ImportPages(source, [0, 1], options, token);
                }
                finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            }
            else
            {
                builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
                var seed = await FormFillSample.CffFont(builder, asynchronous, token).ConfigureAwait(false);
                builder.SetForm(LifecycleDefinition(seed, subset), token);
            }
            var paintFont = subset ? await TypographySample.RegisterFormFont(builder, "japanese", asynchronous, token).ConfigureAwait(false)
                : await FormFillSample.CffFont(builder, asynchronous, token).ConfigureAwait(false);
            before = builder.GetForm(token);
            flattened = builder.FlattenForm(new() { Appearances = Styles(before, paintFont, japanese: subset) }, token);
            afterFlatten = builder.GetForm(token);
            if (replacement)
            {
                // A distinct owned Full font replaces form-scoped pins. The
                // painted AP must retain its own basic/shaped use independently.
                var replacementFont = await FormFillSample.CffFont(builder, asynchronous, token).ConfigureAwait(false);
                builder.SetForm(new([new PdfTextFieldDefinition("replacement", new(replacementFont, 12)) { Value = "New widgetless data" }]), token);
            }
            else builder.SetForm(null, token);
            afterSetForm = builder.GetForm(token);
            builder.RemovePage(removePainted ? 0 : 1, token);
            afterRemoval = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var repeatedReopened = await Reopen(repeated, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, imported, subset, replacement,
            removedPageIndex = removePainted ? 0 : 1, flattened,
            before = FormInventorySample.Project(before), afterFlatten = FormInventorySample.Project(afterFlatten),
            afterSetForm = FormInventorySample.Project(afterSetForm), afterRemoval = FormInventorySample.Project(afterRemoval),
            reopened = FormInventorySample.Project(reopened), repeatedReopened = FormInventorySample.Project(repeatedReopened), repeatedSaveBytes = repeated.Length,
            note = "The only widget starts on page 0; page 1 is blank. Full flatten removes all fields, then SetForm(null) or a new widgetless form clears/replaces form-scoped font pins before page deletion. The regular journeys remove unrelated blank page 1; remove-painted deletes page 0 so paint-only resources can retire. Imported sources close before flattening. Full/basic and explicit licensed Japanese Subset/CID fonts are distinct profiles with no font substitution. Both saves reopen after builder closure. Reports are observations, not assertions, output checks, rendering evidence or secure erasure claims." });
    }

    private static async Task<PdfForm?> Reopen(Stream bytes, bool asynchronous, CancellationToken token)
    {
        bytes.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(bytes, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(bytes, OpenOptions(), token);
        try { return asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token); }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder(); builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await FormFillSample.CffFont(builder, asynchronous, token).ConfigureAwait(false);
        builder.SetForm(Definition(control, font), token); var before = builder.GetForm(token);
        var options = control switch {
            "unknown-field" => new PdfFormFlattenOptions { FieldNames = ["missing"] },
            "duplicate-field" => new PdfFormFlattenOptions { FieldNames = ["profile.name", "profile.name"] },
            "nested-selection" => new PdfFormFlattenOptions { Appearances = new() { FieldNames = ["profile.name"] } },
            "existing-with-style" => new PdfFormFlattenOptions { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal, Appearances = Styles(before, font) },
            "missing-normal" => new PdfFormFlattenOptions { AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal },
            "button-placeholder" => new PdfFormFlattenOptions { FieldNames = ["controls.check"], AppearanceMode = PdfFormFlattenAppearanceMode.PreserveExistingNormal },
            "annotation-order" => new PdfFormFlattenOptions { FieldNames = ["profile.remaining"], Appearances = Styles(before, font, "profile.remaining") },
            _ => new PdfFormFlattenOptions { Appearances = Styles(before, font) }
        };
        object? diagnostic = null;
        try { builder.FlattenForm(options, token); }
        catch (ArgumentException error) when (control is "unknown-field" or "duplicate-field" or "nested-selection" or "existing-with-style"
            && error.GetType() == typeof(ArgumentException) && error.ParamName == "options")
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (PdfException error) when (control is "missing-normal" or "button-placeholder" or "nozoom" or "norotate" or "toggle-no-view" or "annotation-order"
            && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-041" && error.Operation == "FlattenForm" && error.LimitName is null)
        { diagnostic = new { error.Code, error.FeatureId, error.Operation }; }
        if (diagnostic is null) throw new InvalidOperationException("The flatten refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused = true, diagnostic, before = FormInventorySample.Project(before),
            after = FormInventorySample.Project(builder.GetForm(token)),
            note = "Valid form/font setup precedes the narrow FlattenForm catch. The annotation-order control selects the later widget while retaining an earlier visible annotation. Before/after snapshots are observations, not executed atomicity assertions. Unrelated errors and cancellation propagate." };
    }
}
