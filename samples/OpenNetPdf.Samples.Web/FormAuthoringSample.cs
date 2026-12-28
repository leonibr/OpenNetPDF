namespace OpenNetPdf.Samples.Web;

internal static class FormAuthoringSample
{
    internal static readonly string[] Recipes = ["basic", "multiline", "password-empty", "file-select", "comb",
        "widgetless", "flags", "no-scroll", "unicode-value", "auto-size", "replace-remove"];
    internal static readonly string[] Controls = ["duplicate-name", "prefix-collision", "length", "foreign-font",
        "password-value", "comb-flags", "invalid-length", "subset-font", "fields-cap", "widgets-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    internal static PdfDocumentBuilder Builder(string? control = null) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxFonts = 2, MaxIndirectObjects = 256,
        MaxFormFields = control == "fields-cap" ? 1 : 64, MaxFormWidgets = control == "widgets-cap" ? 1 : 64,
        MaxFormDepth = 16, MaxFormOptions = 256,
        MaxFormTextBytes = 65_536, MaxFormAppearanceBytes = 65_536, MaxFormNodes = 4096,
        MaxContentBytesPerStream = 65_536, MaxAccountedStorageBytes = 33_554_432,
        MaxWorkPerOperation = 50_000_000, MaxLifetimeWork = 250_000_000, Deadline = TimeSpan.FromSeconds(30)
    });

    internal static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token,
        PdfFontEmbeddingMode mode = PdfFontEmbeddingMode.Full)
    {
        using var input = typeof(FormAuthoringSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed licensed form font is missing.");
        var options = new PdfFontOptions { LeaveOpen = true, EmbeddingMode = mode,
            MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512 };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, token).ConfigureAwait(false)
            : builder.EmbedTrueTypeFont(input, options, token);
    }

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var style = new PdfFormTextStyle(font, recipe == "auto-size" ? 0 : 12, .15m, .25m, .4m);
        var flags = recipe switch
        {
            "multiline" => PdfFormFieldFlags.Multiline | PdfFormFieldFlags.DoNotSpellCheck,
            "password-empty" => PdfFormFieldFlags.Password,
            "file-select" => PdfFormFieldFlags.FileSelect,
            "comb" => PdfFormFieldFlags.Comb,
            "flags" => PdfFormFieldFlags.ReadOnly | PdfFormFieldFlags.Required | PdfFormFieldFlags.NoExport,
            "no-scroll" => PdfFormFieldFlags.DoNotScroll | PdfFormFieldFlags.DoNotSpellCheck,
            _ => PdfFormFieldFlags.None
        };
        string? value = recipe switch
        {
            "multiline" => "First line\nSecond line", "password-empty" => "",
            "file-select" => "example-only.txt", "flags" => null, "comb" => "FORM",
            "unicode-value" => "資料 — ação", _ => "Initial field value"
        };
        PdfFormWidgetDefinition[] widgets = recipe == "widgetless" ? [] :
            [new(0, new(30, 650, 300, 710)), new(1, new(30, 650, 300, 710))
                { Rotation = 90, Flags = PdfFormWidgetFlags.Print | PdfFormWidgetFlags.NoZoom }];
        return new([new PdfTextFieldDefinition("profile.name", style)
        {
            Value = value, DefaultValue = recipe == "password-empty" ? "" : recipe == "comb" ? "DATA" : "Reset default",
            AlternateName = "Display name", MappingName = "profile-name", Flags = flags,
            MaximumLength = recipe == "comb" ? 12 : 200, Quadding = PdfFormQuadding.Left, Widgets = widgets
        }]);
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? authored, replaced = null, removed = null;
        using (var builder = Builder())
        {
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
            builder.SetForm(Definition(recipe, font), token);
            authored = builder.GetForm(token);
            if (recipe == "replace-remove")
            {
                builder.SetForm(new([new PdfTextFieldDefinition("replacement", new(font))
                    { Value = "Whole-form replacement", Widgets = [new(0, new(30, 650, 300, 710))] }]), token);
                replaced = builder.GetForm(token);
                builder.SetForm(null, token); removed = builder.GetForm(token);
                builder.SetForm(Definition("basic", font), token);
            }
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfForm? roundtrip;
        try { roundtrip = asynchronous ? await source.GetFormAsync(token).ConfigureAwait(false) : source.GetForm(token); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous, authored, replaced, removed, roundtrip,
            repeatedSaveBytes = repeated.Length,
            note = "Structural text authoring: canonical DA/DR, explicit owned Full font, absent AP and viewer-dependent NeedAppearances. No visible AP generation, reflow/filling, host font lookup or external file access. Values are fixed examples; password authoring uses empty values only. ReadOnly/Required/NoExport are metadata, not automatic submission. Fields may have zero widgets. The replacement recipe removes the whole form before restoring a fixed definition for output. Snapshots are observations after source owners close, not appearance or round-trip assertions."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = Builder(control); using var other = Builder();
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await Font(builder, asynchronous, token).ConfigureAwait(false);
        var candidateFont = control == "foreign-font" ? await Font(other, asynchronous, token).ConfigureAwait(false)
            : control == "subset-font" ? await Font(builder, asynchronous, token, PdfFontEmbeddingMode.Subset).ConfigureAwait(false) : font;
        var style = new PdfFormTextStyle(font);
        builder.SetForm(new([new PdfTextFieldDefinition("initial", style)
            { Value = "Initial", Widgets = [new(0, new(30, 650, 300, 710))] }]), token);
        var before = builder.GetForm(token);
        PdfTextFieldDefinition candidate = new("candidate", new(candidateFont))
        {
            Value = control == "password-value" ? "synthetic-refused-example" : "Long",
            MaximumLength = control == "invalid-length" ? 0 : control == "length" ? 1 : 200,
            Flags = control == "password-value" ? PdfFormFieldFlags.Password
                : control == "comb-flags" ? PdfFormFieldFlags.Comb | PdfFormFieldFlags.Multiline : PdfFormFieldFlags.None,
            Widgets = control == "widgets-cap" ? [new(0, new(30, 650, 300, 710)), new(1, new(30, 650, 300, 710))]
                : [new(0, new(30, 650, 300, 710))]
        };
        var definition = control switch
        {
            "duplicate-name" => new PdfFormDefinition([candidate, candidate]),
            "prefix-collision" => new PdfFormDefinition([new PdfTextFieldDefinition("profile", style),
                new PdfTextFieldDefinition("profile.child", style)]),
            "fields-cap" => new PdfFormDefinition([new PdfTextFieldDefinition("first", style),
                new PdfTextFieldDefinition("second", style)]),
            _ => new PdfFormDefinition([candidate])
        };
        var limit = control == "fields-cap" ? "MaxFormFields" : control == "widgets-cap" ? "MaxFormWidgets" : null;
        object diagnostic;
        try { builder.SetForm(definition, token); }
        catch (ArgumentException error) when (limit is null && control != "subset-font" && error.GetType() ==
            (control == "invalid-length" ? typeof(ArgumentOutOfRangeException) : typeof(ArgumentException)) && error.ParamName == "form")
        {
            diagnostic = new { exception = error.GetType().Name, error.ParamName };
            return new { control, asynchronous, refused = true, diagnostic, before, after = builder.GetForm(token),
                note = "Prepared invalid definition; exact SetForm catch. Before/after are unexecuted rollback observations, not comparisons." };
        }
        catch (PdfException error) when (control == "subset-font" && error.Operation == "SetForm" && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-041" && error.LimitName is null)
        {
            diagnostic = new { error.Code, error.FeatureId, error.Operation };
            return new { control, asynchronous, refused = true, diagnostic, before, after = builder.GetForm(token),
                note = "Initial authored DA requires an explicit Full basic font, without silently changing embedding mode." };
        }
        catch (PdfException error) when (limit is not null && error.Operation == "SetForm" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.LimitName == limit)
        {
            diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName };
            return new { control, asynchronous, refused = true, diagnostic, before, after = builder.GetForm(token),
                note = "Finite candidate cap; setup outside catch. Unrelated errors/cancellation propagate." };
        }
        throw new InvalidOperationException("The text-form refusal unexpectedly succeeded.");
    }
}
