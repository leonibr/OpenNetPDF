namespace OpenNetPdf.Samples.Web;

internal static class FormButtonAuthoringSample
{
    internal static readonly string[] Recipes = ["checkbox", "checkbox-exports", "radio", "radio-exports", "radio-unison", "radio-no-off", "pushbutton", "widgetless"];
    internal static readonly string[] Controls = ["reserved-off", "mixed-exports", "ordinal-export", "checkbox-states", "ambiguous-radio", "no-toggle-off", "invalid-value", "button-flags"];

    private static PdfFormWidgetDefinition Widget(int page = 0) => new(page, new(30, 650, 180, 700));

    private static PdfFormDefinition Definition(string recipe)
    {
        PdfFormFieldDefinition field = recipe switch
        {
            "checkbox" => new PdfCheckBoxFieldDefinition("buttons.agree", [new(Widget(), "Yes"), new(Widget(1), "Yes")])
                { Value = "Yes", DefaultValue = "Off" },
            "checkbox-exports" => new PdfCheckBoxFieldDefinition("buttons.export", [new(Widget(), "0", "first"), new(Widget(1), "1", "second")])
                { Value = "1", DefaultValue = "0" },
            "radio" => new PdfRadioFieldDefinition("buttons.choice", [new(Widget(), "First"), new(Widget(1), "Second")])
                { Value = "Second", DefaultValue = "First" },
            "radio-exports" => new PdfRadioFieldDefinition("buttons.export", [new(Widget(), "0", "red"), new(Widget(1), "1", "blue")])
                { Value = "1", DefaultValue = "0" },
            "radio-unison" => new PdfRadioFieldDefinition("buttons.unison", [new(Widget(), "Same"), new(Widget(1), "Same")])
                { Value = "Same", DefaultValue = "Off", Flags = PdfFormFieldFlags.RadiosInUnison },
            "radio-no-off" => new PdfRadioFieldDefinition("buttons.requiredSelection", [new(Widget(), "On")])
                { Value = "On", DefaultValue = "On", Flags = PdfFormFieldFlags.NoToggleToOff },
            "pushbutton" => new PdfPushButtonFieldDefinition("buttons.inert")
                { Widgets = [new(0, new(30, 650, 300, 710)) { Caption = "No action", RolloverCaption = "Inert", DownCaption = "Still inert", Rotation = 90 }] },
            "widgetless" => new PdfCheckBoxFieldDefinition("buttons.data", []) { Value = null, DefaultValue = "Off" },
            _ => throw new ArgumentOutOfRangeException(nameof(recipe))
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
            builder.SetForm(Definition(recipe), token); authored = builder.GetForm(token);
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
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, authored, roundtrip,
            repeatedSaveBytes = repeated.Length,
            note = "Structural buttons only. Checkbox/radio AP maps contain empty Off/on placeholders; selected AS/V/DV are explicit, not visible marks. Opt uses ordinal state names and independent export strings. Pushbutton captions have no action or generated appearance. No viewer/interoperability assertion or runtime verification." });
    }

    internal static Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var builder = FormAuthoringSample.Builder();
        builder.AddPage(PdfPageSize.Letter); builder.AddPage(PdfPageSize.Letter);
        builder.SetForm(Definition("checkbox"), token); var before = builder.GetForm(token);
        PdfFormFieldDefinition invalid = control switch
        {
            "reserved-off" => new PdfCheckBoxFieldDefinition("bad", [new(Widget(), "Off")]),
            "mixed-exports" => new PdfRadioFieldDefinition("bad", [new(Widget(), "0", "first"), new(Widget(1), "1")]),
            "ordinal-export" => new PdfCheckBoxFieldDefinition("bad", [new(Widget(), "Yes", "export")]),
            "checkbox-states" => new PdfCheckBoxFieldDefinition("bad", [new(Widget(), "One"), new(Widget(1), "Two")]),
            "ambiguous-radio" => new PdfRadioFieldDefinition("bad", [new(Widget(), "Same"), new(Widget(1), "Same")]) { Value = "Same" },
            "no-toggle-off" => new PdfRadioFieldDefinition("bad", [new(Widget(), "On")]) { Flags = PdfFormFieldFlags.NoToggleToOff },
            "invalid-value" => new PdfCheckBoxFieldDefinition("bad", [new(Widget(), "Yes")]) { Value = "Missing" },
            "button-flags" => new PdfPushButtonFieldDefinition("bad") { Flags = PdfFormFieldFlags.Password },
            _ => throw new ArgumentOutOfRangeException(nameof(control))
        };
        var candidate = new PdfFormDefinition([invalid]);
        try { builder.SetForm(candidate, token); }
        catch (ArgumentException error) when (error.GetType() == typeof(ArgumentException) && error.ParamName == "form")
        {
            return Task.FromResult<object>(new { control, asynchronous, refused = true, error.ParamName,
                exception = error.GetType().Name, before, after = builder.GetForm(token),
                note = "Only SetForm is caught; valid initial form was established first. Before/after are observations, not rollback assertions. SetForm is synchronous in both I/O modes." });
        }
        throw new InvalidOperationException("The button-form refusal unexpectedly succeeded.");
    }
}
