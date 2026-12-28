namespace OpenNetPdf.Samples.Web;

internal static class ContentTextSample
{
    internal static readonly string[] Recipes = ["authored", "Tj", "TJ", "quote", "double-quote", "remove", "empty-replacement"];
    internal static readonly string[] Controls = ["foreign", "stale", "unmapped", "actual-text", "replacement-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static async Task Populate(PdfDocumentBuilder builder, bool authored, bool asynchronous, CancellationToken token)
    {
        if (authored) { await ContentInventorySample.Author(builder, asynchronous, token).ConfigureAwait(false); return; }
        using var input = typeof(ContentTextSample).Assembly.GetManifestResourceStream("sample-content/inventory-ordinary.pdf")
            ?? throw new InvalidOperationException("The original text-edit input is missing.");
        var source = asynchronous
            ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
        try { await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static PdfContentElement Select(PdfPageContentSnapshot snapshot, string recipe)
    {
        var text = recipe switch
        {
            "authored" => "Authored text, image and complete path occurrences",
            "TJ" => "ROOT-TJ", "quote" => "QUOTE", "double-quote" => "DOUBLE-QUOTE", _ => "ROOT-Tj"
        };
        return snapshot.Elements.Single(element => element.Kind == PdfContentElementKind.Text && element.Text == text);
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab();
        PdfPageContentSnapshot before, after;
        PdfContentEditReport edit;
        using (var builder = ContentInventorySample.Builder())
        {
            await Populate(builder, recipe == "authored", asynchronous, token).ConfigureAwait(false);
            before = builder.GetPageContent(0, token);
            var selection = Select(before, recipe);
            edit = recipe == "remove" ? builder.RemoveText(selection, token)
                : builder.ReplaceText(selection, recipe == "empty-replacement" ? "" : recipe == "authored" ? "Edited text" : "ROOT REPLACED", token);
            after = builder.GetPageContent(0, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reopened = asynchronous
            ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfPageText extracted;
        try
        {
            var options = new PdfTextExtractionOptions { MaxTextCodeUnits = 8192, MaxGlyphs = 4096,
                MaxCMapEntries = 4096, MaxCMapCodeUnits = 8192, MaxFormDepth = 8,
                MaxFormInvocations = 64, Deadline = TimeSpan.FromSeconds(30) };
            extracted = asynchronous ? await reopened.GetPageTextAsync(0, options, token).ConfigureAwait(false)
                : reopened.GetPageText(0, options, token);
        }
        finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred",
            recipe, asynchronous, edit, before = ContentInventorySample.Describe(before, token),
            after = ContentInventorySample.Describe(after, token), extracted.Text, extracted.Glyphs,
            note = "Source closed before editing; builder and reopened reader closed before metadata projection. Whole-show edits are not reflow or secure erasure. Later glyph positions are observations, not checked comparisons." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = ContentInventorySample.Builder(control == "replacement-cap" ? 1 : 16_777_216);
        await Populate(builder, false, asynchronous, token).ConfigureAwait(false);
        var snapshot = builder.GetPageContent(0, token);
        var selection = control switch
        {
            "actual-text" => snapshot.Elements.Single(element => element.Kind == PdfContentElementKind.Text && element.Text == "RAW-GLYPHS"),
            _ => Select(snapshot, "Tj")
        };
        using var other = ContentInventorySample.Builder();
        if (control == "stale") builder.ReplaceText(selection, "ROOT REPLACED", token);
        bool refused = false; object? diagnostic = null;
        try
        {
            if (control == "foreign") other.RemoveText(selection, token);
            else if (control == "stale") builder.RemoveText(selection, token);
            else builder.ReplaceText(selection, control == "unmapped" ? "\u2603" : "ROOT REPLACED", token);
        }
        catch (ArgumentException error) when (control == "foreign" && error.GetType() == typeof(ArgumentException) && error.ParamName == "element")
        { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
        catch (InvalidOperationException error) when (control == "stale" && error.GetType() == typeof(InvalidOperationException))
        { refused = true; diagnostic = new { exception = "InvalidOperationException" }; }
        catch (PdfException error) when ((control is "unmapped" or "actual-text") && error.Code == "UnsupportedFeature" &&
            error.FeatureId == "PDF-024" && error.Operation == "ReplaceText" && error.LimitName is null)
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation }; }
        catch (PdfException error) when (control == "replacement-cap" && error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.Operation == "ReplaceText" && error.LimitName == "MaxContentEditReplacementBytes")
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The intended text-edit refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused, diagnostic, note = "Unexecuted consumer. Setup is outside the narrow catch; unrelated errors and cancellation propagate." };
    }
}
