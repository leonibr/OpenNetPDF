using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class FormPasswordClearSample
{
    internal static readonly string[] Recipes = ["rv-style-null", "rv-style-empty", "style-null", "empty-style-null",
        "no-rich-null", "fdf-style-null", "fdf-empty-style-null"];

    private static PdfFormAppearanceOptions Appearance(PdfFont font, string name, bool regenerate = false) => new()
    {
        FieldNames = regenerate ? [name] : null, ReplaceNativeAppearance = true,
        Styles = [new(name) { TextStyle = new(font, 8) }]
    };

    internal static async Task<FormFillSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string name = recipe.Contains("empty-style", StringComparison.Ordinal) ? "password-empty-style"
            : recipe is "style-null" or "fdf-style-null" ? "password-style-only"
            : recipe == "no-rich-null" ? "password-no-rich-data" : "password-rich";
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfForm? before, after, regenerated; PdfFormDataImportResult? imported = null;
        using (var builder = FormAuthoringSample.Builder())
        {
            var font = await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
            using var input = typeof(FormPasswordClearSample).Assembly.GetManifestResourceStream("sample-forms/password-rich.pdf")
                ?? throw new InvalidOperationException("The fixed synthetic private-metadata input is missing.");
            var source = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
            try
            {
                var options = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262144,
                    MaxClosureObjects = 256, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30) };
                if (asynchronous) await builder.ImportPagesAsync(source, [0, 1], options, token).ConfigureAwait(false);
                else builder.ImportPages(source, [0, 1], options, token);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            before = builder.GetForm(token);
            if (recipe.StartsWith("fdf-", StringComparison.Ordinal))
            {
                // The name comes only from the fixed recipe table above.
                byte[] data = Encoding.ASCII.GetBytes("%FDF-1.2\n1 0 obj\n<< /FDF << /Fields [<< /T (" + name
                    + ") /V null >>] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n");
                using var wire = new MemoryStream(data, writable: false);
                var options = new PdfFormDataImportOptions
                {
                    LeaveOpen = true, Appearances = Appearance(font, name), MaxInputBytes = 8192,
                    MaxFields = 8, MaxDepth = 16, MaxValues = 16, MaxTextBytes = 65536, MaxNodes = 16384,
                    MaxIndirectObjects = 64, MaxTokenBytes = 8192, MaxWork = 50000000,
                    MaxAccountedStorageBytes = 33554432, Deadline = TimeSpan.FromSeconds(30)
                };
                imported = asynchronous ? await builder.ImportFormDataAsync(wire, PdfFormDataFormat.Fdf, options, token).ConfigureAwait(false)
                    : builder.ImportFormData(wire, PdfFormDataFormat.Fdf, options, token);
            }
            else builder.FillForm([new PdfFormTextUpdate(name, recipe == "rv-style-empty" ? "" : null)], Appearance(font, name), token);
            after = builder.GetForm(token);
            builder.RegenerateFormAppearances(Appearance(font, name, regenerate: true), token);
            regenerated = builder.GetForm(token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reader = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfForm? reopened;
        try { reopened = asynchronous ? await reader.GetFormAsync(token).ConfigureAwait(false) : reader.GetForm(token); }
        finally { await ContentInventorySample.Close(reader, asynchronous).ConfigureAwait(false); }
        return new(output.ToArray(), new { status = "Implemented — verification deferred", recipe, asynchronous, imported,
            before = FormInventorySample.Project(before), after = FormInventorySample.Project(after),
            regenerated = FormInventorySample.Project(regenerated), reopened = FormInventorySample.Project(reopened),
            repeatedSaveBytes = repeated.Length,
            note = "Synthetic native password metadata only; no real secret or secret input. The PDF source closes before null/empty clearing. Private RV is removed by clearing, retained DS including an empty string keeps its redaction-presence flag, and empty-value regeneration does not read private XML. DV, other fields and historical/caller copies can remain. Snapshots are redacted observations, not executed equality, privacy or rollback assertions. Clearing is not sanitization or secure erasure." });
    }
}
