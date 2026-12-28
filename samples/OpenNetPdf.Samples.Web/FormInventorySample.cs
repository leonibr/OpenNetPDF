namespace OpenNetPdf.Samples.Web;

internal static class FormInventorySample
{
    internal static readonly string[] Recipes = ["all-types", "inheritance", "unnamed", "unnamed-buttons", "rich-text", "password-rich", "absent", "empty"];
    internal static readonly string[] Controls = ["name", "parent", "page", "cycle", "action", "xfa", "signed", "lock", "unsafe-xml",
        "fields-cap", "widgets-cap", "depth-cap", "options-cap", "text-cap", "appearance-cap", "nodes-cap"];
    internal sealed record PreservationResult(byte[] Pdf, object Description);

    private static Stream Fixture(string recipe) => typeof(FormInventorySample).Assembly
        .GetManifestResourceStream($"sample-forms/{recipe}.pdf")
        ?? throw new InvalidOperationException("The fixed original form input is missing.");

    private static PdfOpenOptions Options(string? control = null) => new()
    {
        LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 2, MaxIndirectObjects = 128,
        MaxFormFields = control == "fields-cap" ? 1 : 64,
        MaxFormWidgets = control == "widgets-cap" ? 1 : 64,
        MaxFormDepth = control == "depth-cap" ? 1 : 16,
        MaxFormOptions = control == "options-cap" ? 1 : 256,
        MaxFormTextBytes = control == "text-cap" ? 1 : 65_536,
        MaxFormAppearanceBytes = control == "appearance-cap" ? 1 : 65_536,
        MaxFormNodes = control == "nodes-cap" ? 1 : 4096,
        MaxContentBytesPerStream = 65_536, MaxNavigationNodes = 256, MaxLinksPerPage = 16,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 20_000_000,
        MaxLifetimeWork = 100_000_000, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token, string? control = null)
        => asynchronous ? await PdfDocument.OpenAsync(source, Options(control), token).ConfigureAwait(false)
            : PdfDocument.Open(source, Options(control), token);

    private static async Task<PdfForm?> Read(PdfDocument document, bool asynchronous, CancellationToken token)
        => asynchronous ? await document.GetFormAsync(token).ConfigureAwait(false) : document.GetForm(token);

    internal static object? Project(PdfForm? form) => form is null ? null : new
    {
        form.NeedAppearances, form.SignatureFlags, form.Hierarchy,
        fields = form.Fields.Select(field => new
        {
            kind = field.GetType().Name, field.HierarchyIndex, field.FullName, field.AlternateName,
            field.MappingName, field.Flags, field.Widgets, values = Values(field)
        }).ToArray()
    };

    private static object? Values(PdfFormFieldInfo field) => field switch
    {
        PdfTextFieldInfo text => new
        {
            value = text.Flags.HasFlag(PdfFormFieldFlags.Password) ? null : text.Value,
            defaultValue = text.Flags.HasFlag(PdfFormFieldFlags.Password) ? null : text.DefaultValue,
            text.ValueRedacted, text.DefaultValueRedacted, text.RichTextRedacted, text.MaximumLength, text.Quadding,
            richText = text.Flags.HasFlag(PdfFormFieldFlags.Password) ? null : text.RichText,
            text.DefaultAppearance
        },
        PdfCheckBoxFieldInfo check => new { check.Value, check.DefaultValue },
        PdfRadioFieldInfo radio => new { radio.Value, radio.DefaultValue },
        PdfComboBoxFieldInfo combo => new { combo.Options, combo.Value, combo.DefaultValue,
            combo.Editable, combo.Quadding, combo.DefaultAppearance },
        PdfListBoxFieldInfo list => new { list.Options, list.Value, list.DefaultValue,
            list.SelectedIndexes, list.DefaultSelectedIndexes, list.TopIndex, list.MultiSelect,
            list.Quadding, list.DefaultAppearance },
        PdfPushButtonFieldInfo or PdfUnsignedSignatureFieldInfo => null,
        _ => throw new InvalidOperationException("The form sample does not project this field type.")
    };

    internal static async Task<object> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var source = Fixture(recipe);
        var document = await Open(source, asynchronous, token).ConfigureAwait(false);
        PdfForm? first, repeated;
        object navigation;
        try
        {
            first = await Read(document, asynchronous, token).ConfigureAwait(false);
            repeated = await Read(document, asynchronous, token).ConfigureAwait(false);
            navigation = asynchronous ? await document.GetNavigationAsync(token).ConfigureAwait(false)
                : document.GetNavigation(token);
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        source.Dispose(); token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred", recipe, asynchronous,
            first = Project(first), repeated = Project(repeated), navigation,
            note = "Detached metadata projected after reader/source closure. Null form differs from a present form with empty Fields. Password V/DV stay redacted; fixed source contains synthetic example strings only. Widget AP state metadata does not prove usable appearances. Link inventory excludes widgets. No fill, appearance generation, flattening, signing, actions, host font lookup or external resource resolution."
        };
    }

    internal static async Task<PreservationResult> Preserve(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = Fixture(recipe);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxPages = 2, MaxFonts = 8, MaxIndirectObjects = 256,
            MaxFormFields = 64, MaxFormWidgets = 64, MaxFormDepth = 16, MaxFormOptions = 256,
            MaxFormTextBytes = 65_536, MaxFormAppearanceBytes = 65_536, MaxFormNodes = 4096,
            MaxContentBytesPerStream = 65_536, MaxAccountedStorageBytes = 33_554_432,
            MaxWorkPerOperation = 50_000_000, MaxLifetimeWork = 250_000_000, Deadline = TimeSpan.FromSeconds(30)
        });
        PdfForm? original;
        try
        {
            original = await Read(document, asynchronous, token).ConfigureAwait(false);
            var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxClosureObjects = 256,
                MaxCopiedBytes = 262_144, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await builder.ImportPagesAsync(document, [0, 1], options, token).ConfigureAwait(false);
            else builder.ImportPages(document, [0, 1], options, token);
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        var owned = builder.GetForm(token);
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        output.Position = 0;
        var reopened = await Open(output, asynchronous, token).ConfigureAwait(false);
        PdfForm? roundtrip;
        try { roundtrip = await Read(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous,
            original = Project(original), owned = Project(owned), roundtrip = Project(roundtrip), repeatedSaveBytes = repeated.Length,
            note = "Minimal ordinary unchanged import: every source page once in original order into an empty destination. Native form topology/resources own their copies after source closure. This report is an unexecuted observation, not byte/appearance preservation proof. Password snapshots redact values and rich data, but native private form values survive and the generated PDF contains synthetic password examples; native preservation is not sanitization. Broader merge/prefix/page-edit/replacement scenarios are demonstrated at /forms/assembly with explicit representability refusals. Ordinary import retains its existing navigation policy."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        var limit = control switch
        {
            "fields-cap" => "MaxFormFields", "widgets-cap" => "MaxFormWidgets", "depth-cap" => "MaxFormDepth",
            "options-cap" => "MaxFormOptions", "text-cap" => "MaxFormTextBytes",
            "appearance-cap" => "MaxFormAppearanceBytes", "nodes-cap" => "MaxFormNodes", _ => null
        };
        var recipe = limit is null ? control : control == "depth-cap" ? "inheritance" : "all-types";
        var code = limit is not null ? "ResourceLimitExceeded" : control is "name" or "parent" or "page" or "cycle"
            ? "MalformedInput" : "UnsupportedFeature";
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var source = Fixture(recipe);
        PdfDocument? document = null;
        try
        {
            document = await Open(source, asynchronous, token, control).ConfigureAwait(false);
            _ = await Read(document, asynchronous, token).ConfigureAwait(false);
        }
        catch (PdfException error) when (error.Code == code && error.FeatureId == (limit is null ? "PDF-041" : "PDF-080")
            && error.LimitName == limit && error.Operation is "Open" or "OpenAsync" or "GetForm" or "GetFormAsync")
        {
            return new { control, asynchronous, refused = true, error.Code, error.FeatureId, error.Operation,
                error.LimitName, note = "Fixed input and narrow catch; unrelated errors and cancellation propagate. No hostile contents are echoed." };
        }
        finally { if (document is not null) await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("The fixed form refusal unexpectedly succeeded.");
    }
}
