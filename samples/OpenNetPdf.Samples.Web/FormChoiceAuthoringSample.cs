namespace OpenNetPdf.Samples.Web;

internal static class FormChoiceAuthoringSample
{
    internal static readonly string[] Recipes = ["combo", "editable-unicode", "single-list",
        "multiselect-duplicates", "widgetless", "empty", "sorted"];
    internal static readonly string[] Controls = ["combo-ambiguity", "combo-export-value", "indices-unsorted",
        "indices-duplicate", "indices-range", "single-many", "top-index", "discriminator-flags",
        "spellcheck-list", "sort-order", "options-cap"];

    private static PdfFormDefinition Definition(string recipe, PdfFont font)
    {
        var style = new PdfFormTextStyle(font, 12, .15m, .25m, .4m);
        PdfFormChoiceOption[] options = [new("alpha-id", "Alpha"), new("beta-id", "Beta"), new("gamma-id", "Gamma")];
        PdfFormWidgetDefinition[] widgets = recipe == "widgetless" ? [] :
            [new(0, new(30, 650, 300, 710)), new(1, new(30, 650, 300, 710)) { Rotation = 90 }];
        PdfFormFieldDefinition field = recipe switch
        {
            "editable-unicode" => new PdfComboBoxFieldDefinition("choices.editable", options, style)
            {
                Editable = true, Value = "資料 — ação", DefaultValue = "Other structural text",
                Flags = PdfFormFieldFlags.DoNotSpellCheck | PdfFormFieldFlags.CommitOnSelectionChange,
                Widgets = widgets
            },
            "single-list" => new PdfListBoxFieldDefinition("choices.single", options, style)
            {
                SelectedIndexes = [1], DefaultSelectedIndexes = [2], TopIndex = 1,
                Quadding = PdfFormQuadding.Center, Widgets = widgets
            },
            "multiselect-duplicates" => new PdfListBoxFieldDefinition("choices.multiple",
                [new("same-export", "Same"), new("same-export", "Same"), new("later-id", "Later")], style)
            {
                MultiSelect = true, SelectedIndexes = [0, 2], DefaultSelectedIndexes = [1], TopIndex = 1,
                Flags = PdfFormFieldFlags.NoExport, Widgets = widgets
            },
            "empty" => new PdfListBoxFieldDefinition("choices.empty", [], style)
                { MultiSelect = true, Widgets = widgets },
            "sorted" => new PdfListBoxFieldDefinition("choices.sorted", options, style)
            {
                MultiSelect = true, SelectedIndexes = [0, 2], DefaultSelectedIndexes = [1],
                Flags = PdfFormFieldFlags.Sort | PdfFormFieldFlags.CommitOnSelectionChange, Widgets = widgets
            },
            _ => new PdfComboBoxFieldDefinition("choices.combo", options, style)
            {
                Value = "Beta", DefaultValue = "Alpha", AlternateName = "Fixed choice",
                MappingName = "choice-export-key", Widgets = widgets
            }
        };
        return new([field]);
    }

    internal static async Task<FormAuthoringSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? authored;
        using (var builder = FormAuthoringSample.Builder())
        {
            builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
            var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
            builder.SetForm(Definition(recipe, font), token); authored = builder.GetForm(token);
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
            status = "Implemented — verification deferred", recipe, asynchronous, authored, roundtrip,
            repeatedSaveBytes = repeated.Length,
            note = "Two-page structural choices, explicit Full basic font and canonical DA/DR; no AP. Stored V/DV use display/name strings, not export strings. Current list I retains exact selected indices. Duplicate display names make native DV default indices ambiguous: authored defaults remain exact, reopened DefaultSelectedIndexes is empty rather than guessed. Editable Unicode is stored data without a matching-glyph/display guarantee. Snapshots are retained after builder/document close; repeated save and reopen are observations, not assertions."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        var font = await FormAuthoringSample.Font(builder, asynchronous, token, PdfFontEmbeddingMode.Full).ConfigureAwait(false);
        var style = new PdfFormTextStyle(font);
        builder.SetForm(new([new PdfComboBoxFieldDefinition("initial", [new("initial-export", "Initial")], style)
            { Value = "Initial", Widgets = [new(0, new(30, 650, 300, 710))] }]), token);
        var before = builder.GetForm(token);
        PdfFormChoiceOption[] options = [new("alpha-id", "Alpha"), new("beta-id", "Beta")];
        PdfFormFieldDefinition candidate;
        if (control == "options-cap")
        {
            var capped = new PdfFormChoiceOption[257];
            for (int i = 0; i < capped.Length; i++) capped[i] = new("fixed-export", "Fixed");
            candidate = new PdfListBoxFieldDefinition("candidate", capped, style);
        }
        else if (control is "combo-ambiguity" or "combo-export-value")
            candidate = new PdfComboBoxFieldDefinition("candidate", control == "combo-ambiguity"
                ? [new("first", "Same"), new("second", "Same")] : options, style)
                { Value = control == "combo-ambiguity" ? "Same" : "alpha-id" };
        else
            candidate = new PdfListBoxFieldDefinition("candidate", control == "sort-order"
                ? [new("beta-id", "Beta"), new("alpha-id", "Alpha")] : options, style)
            {
                MultiSelect = control != "single-many",
                SelectedIndexes = control switch
                {
                    "indices-unsorted" => [1, 0], "indices-duplicate" => [0, 0],
                    "indices-range" => [2], "single-many" => [0, 1], _ => []
                },
                TopIndex = control == "top-index" ? 2 : 0,
                Flags = control switch
                {
                    "discriminator-flags" => PdfFormFieldFlags.MultiSelect,
                    "spellcheck-list" => PdfFormFieldFlags.DoNotSpellCheck,
                    "sort-order" => PdfFormFieldFlags.Sort, _ => PdfFormFieldFlags.None
                }
            };
        var definition = new PdfFormDefinition([candidate]);
        try { builder.SetForm(definition, token); }
        catch (ArgumentException error) when (control != "options-cap" && error.ParamName == "form"
            && error.GetType() == (control == "top-index" ? typeof(ArgumentOutOfRangeException) : typeof(ArgumentException)))
        {
            return new { control, asynchronous, refused = true,
                diagnostic = new { exception = error.GetType().Name, error.ParamName },
                before, after = builder.GetForm(token),
                note = "Fixed invalid candidate; valid initial form established outside the exact SetForm catch. Before/after are rollback observations, without equality assertions. Unrelated errors and cancellation propagate." };
        }
        catch (PdfException error) when (control == "options-cap" && error.Operation == "SetForm"
            && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxFormOptions")
        {
            return new { control, asynchronous, refused = true,
                diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName },
                before, after = builder.GetForm(token),
                note = "257 fixed options exceed the sample's aggregate 256-option ceiling; initial form setup is outside the narrow candidate catch. Cancellation and unrelated failures propagate." };
        }
        throw new InvalidOperationException("The choice-form refusal unexpectedly succeeded.");
    }
}
