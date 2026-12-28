namespace OpenNetPdf.Samples.Web;

internal static class FormTextLayoutSample
{
    internal static readonly string[] Recipes = ["multiline", "comb", "auto-size", "arabic",
        "japanese", "chinese", "korean", "file-select", "password-clear"];
    internal static readonly string[] Controls = ["multiline-auto-size", "contextual-auto-size", "joining-comb", "fixed-overflow", "rounded-compound"];

    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 8, MaxIndirectObjects = 1024,
        MaxFormFields = 16, MaxFormWidgets = 16, MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 524_288, MaxFormNodes = 8192,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 65_536,
        MaxContentBytesPerStream = 524_288, MaxLifetimeContentBytes = 8_388_608,
        MaxAccountedStorageBytes = 268_435_456, MaxWorkPerOperation = 300_000_000,
        MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 2, MaxIndirectObjects = 1024,
        MaxFormFields = 16, MaxFormWidgets = 16, MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 262_144, MaxFormAppearanceBytes = 524_288, MaxFormNodes = 8192,
        MaxTokenBytes = 65_536, MaxCollectionEntries = 65_536, MaxDirectNesting = 32,
        MaxContentBytesPerStream = 524_288, MaxLifetimeContentBytes = 8_388_608,
        MaxContentOperatorsPerPage = 8192, MaxGraphicsStateDepth = 32,
        MaxAccountedStorageBytes = 268_435_456, MaxWorkPerOperation = 300_000_000,
        MaxLifetimeWork = 2_000_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    internal static async Task<PdfFont> RegisterFont(PdfDocumentBuilder builder, string name,
        bool asynchronous, CancellationToken token)
    {
        // Fixed Arabic/Korean inputs fit the same admitted Subset profiles.
        // Original typography inputs and other consumers stay intact.
        if (name is not ("arabic" or "korean"))
            return await TypographySample.RegisterFormFont(builder, name, asynchronous, token).ConfigureAwait(false);
        string resource = name == "arabic" ? "sample-form-arabic.ttf" : "sample-form-korean.ttf";
        using var source = typeof(FormTextLayoutSample).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("The fixed licensed form font is missing.");
        var options = new PdfFontOptions
        {
            LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
            MaxInputBytes = 4_194_304, MaxSubsetBytes = 4_194_304, MaxTables = 64,
            MaxGlyphs = 32_768, MaxSubsetDepth = 64, MaxSubsetEdges = 1_000_000
        };
        return asynchronous ? await builder.EmbedOpenTypeFontAsync(source, options, token).ConfigureAwait(false)
            : builder.EmbedOpenTypeFont(source, options, token);
    }

    internal static async Task<FormFillSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? before, after;
        string value = recipe switch
        {
            "comb" => "FORM", "auto-size" => "Largest bounded text", "arabic" => "للّه", "japanese" => "日本語",
            "chinese" => "简体中文", "korean" => "한국어 한국어",
            "file-select" => "example-only.txt", "password-clear" => "",
            _ => "Row one\nWords wrap over several rows."
        };
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            var seedFont = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            var flags = recipe switch
            {
                "comb" => PdfFormFieldFlags.Comb, "file-select" => PdfFormFieldFlags.FileSelect,
                "password-clear" => PdfFormFieldFlags.Password, "auto-size" => PdfFormFieldFlags.None, _ => PdfFormFieldFlags.Multiline
            };
            builder.SetForm(new([new PdfTextFieldDefinition("profile.layout", new(seedFont))
            {
                Flags = flags, Value = recipe == "password-clear" ? "" : "Before",
                DefaultValue = recipe == "password-clear" ? "" : "Reset", MaximumLength = recipe == "comb" ? 8 : 512,
                Widgets = [new(0, new(30, 450, recipe is "japanese" or "chinese" or "korean" ? 104 : 250, 710)),
                    new(1, new(30, 450, recipe is "japanese" or "chinese" or "korean" ? 104 : 250, 710))]
            }]), token);
            before = builder.GetForm(token);
            var profile = recipe switch
            {
                "arabic" => PdfParagraphTextProfile.Arabic, "japanese" => PdfParagraphTextProfile.Japanese,
                "chinese" => PdfParagraphTextProfile.ChineseSimplified, "korean" => PdfParagraphTextProfile.Korean,
                _ => PdfParagraphTextProfile.Latin
            };
            var font = recipe is "japanese" or "chinese" or "korean"
                ? await RegisterFont(builder, recipe, asynchronous, token).ConfigureAwait(false)
                : seedFont;
            PdfFont[] fallback = recipe == "arabic"
                ? [await RegisterFont(builder, "arabic", asynchronous, token).ConfigureAwait(false)] : [];
            builder.FillForm([new PdfFormTextUpdate("profile.layout", value)], new()
            {
                Styles = [new("profile.layout")
                {
                    TextStyle = new(font, recipe == "auto-size" ? 0 : 18), Profile = profile,
                    BaseDirection = recipe == "arabic" ? PdfParagraphBaseDirection.RightToLeft : PdfParagraphBaseDirection.LeftToRight,
                    FallbackFonts = fallback
                }]
            }, token);
            after = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(output, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, OpenOptions(), token);
        PdfForm? roundtrip;
        try { roundtrip = asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token); }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous,
            logicalTextEscaped = TypographySample.Display(value), before = FormInventorySample.Project(before),
            after = FormInventorySample.Project(after), roundtrip = FormInventorySample.Project(roundtrip), repeatedSaveBytes = repeated.Length,
            note = "Bounded Unicode17 legal wrapping and existing I29 shaping profiles; no normalization, whitespace deletion, host fonts or general script coverage. Arabic uses explicit ordered whole-context fallback to fixed AMFormArabic and the literal LAM/LAM/SHADDA/HEH joining context, preserving its actual GSUB/GPOS closure. Other mapped composite glyph profiles can still refuse. CJK uses the existing licensed Subset profiles; Full is never substituted. Comb is LTR/nonjoining only; file-select is an inert string; password clearing supplies no secret. Entire text must fit, auto-size trials share one budget, and observations are not independent layout/render/roundtrip verification." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var builder = Builder(); builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var seedFont = await FormFillSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        var flags = control == "multiline-auto-size" ? PdfFormFieldFlags.Multiline
            : control == "joining-comb" ? PdfFormFieldFlags.Comb : PdfFormFieldFlags.None;
        builder.SetForm(new([new PdfTextFieldDefinition("profile.layout", new(seedFont))
        {
            Flags = flags, Value = "Before", DefaultValue = "Reset", MaximumLength = control == "joining-comb" ? 8 : 512,
            Widgets = [new(0, new(30, 450, 250, 710)), new(1, new(30, 450, 250, 710))]
        }]), token);
        var before = builder.GetForm(token);
        bool arabic = control is "contextual-auto-size" or "joining-comb" or "rounded-compound";
        var font = arabic ? await RegisterFont(builder, "arabic", asynchronous, token).ConfigureAwait(false) : seedFont;
        string value = control == "fixed-overflow" ? new('W', 150) : control == "rounded-compound" ? "ب" : arabic ? "للّه" : "First\nSecond";
        var style = new PdfFormAppearanceOptions { Styles = [new("profile.layout")
        {
            TextStyle = new(font, control.EndsWith("auto-size", StringComparison.Ordinal) ? 0 : 18),
            Profile = arabic ? PdfParagraphTextProfile.Arabic : PdfParagraphTextProfile.Latin,
            BaseDirection = arabic ? PdfParagraphBaseDirection.RightToLeft : PdfParagraphBaseDirection.LeftToRight
        }] };
        PdfFormFieldUpdate[] updates = [new PdfFormTextUpdate("profile.layout", value)];
        try { builder.FillForm(updates, style, token); }
        catch (PdfException error) when (error.Operation == "FillForm" && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-041" && error.LimitName is null)
        {
            return new { control, asynchronous, refused = true, diagnostic = new { error.Code, error.FeatureId, error.Operation },
                before = FormInventorySample.Project(before), after = FormInventorySample.Project(builder.GetForm(token)),
                note = "Valid setup before exact FillForm catch. Multiline/contextual auto-size awaits its guaranteed-search extension; complex joining comb, fixed-size overflow and the retained BEH ROUND_XY_TO_GRID compound refuse explicitly. The positive Arabic example uses its actual admitted marked joining context. Snapshots are observations; unrelated failures/cancellation propagate." };
        }
        throw new InvalidOperationException("The text-layout refusal unexpectedly succeeded.");
    }
}
