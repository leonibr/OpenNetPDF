namespace OpenNetPdf.Samples.Web;

internal static class ContentPathSample
{
    internal static readonly string[] Recipes = ["authored-replace", "copied-replace", "copied-remove", "clip-remove"];
    internal static readonly string[] Controls = ["clip-replace", "foreign-selection", "stale", "replacement-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfPathGeometry Geometry() => new([
        new PdfPathMoveTo(20, 20), new PdfPathLineTo(200, 20),
        new PdfPathCurveTo(220, 80, 100, 120, 20, 80), new PdfPathClose(),
        new PdfPathMoveTo(70, 40), new PdfPathLineTo(110, 40), new PdfPathLineTo(90, 65), new PdfPathClose() ]);

    private static async Task Populate(PdfDocumentBuilder builder, bool authored, CancellationToken token, bool asynchronous)
    {
        if (authored)
        {
            var page = builder.AddPage(new PdfPageSize(612, 792));
            page.SetFillRgb(.2m, .5m, .8m, token);
            page.MoveTo(30, 30, token); page.LineTo(160, 30, token);
            page.CurveTo(180, 50, 100, 180, 30, 80, token); page.ClosePath(token);
            page.Fill(PdfFillRule.EvenOdd, token);
            page.MoveTo(250, 30, token); page.LineTo(300, 80, token); page.Stroke(token);
            return;
        }
        using var input = typeof(ContentPathSample).Assembly.GetManifestResourceStream("sample-content/inventory-paths.pdf")
            ?? throw new InvalidOperationException("The original path-edit input is missing.");
        var source = asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
        try { await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static PdfContentElement Select(PdfPageContentSnapshot snapshot, bool clip, bool nested = false)
        => snapshot.Elements.First(element => element.Kind == PdfContentElementKind.Path &&
            (clip ? element.Operator == "S" && element.InvocationPath.Count == 1 : !nested || element.InvocationPath.Count > 1));

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab();
        PdfPageContentSnapshot before, after, roundtrip;
        PdfContentEditReport edit;
        var geometry = Geometry();
        using (var builder = ContentInventorySample.Builder())
        {
            await Populate(builder, recipe == "authored-replace", token, asynchronous).ConfigureAwait(false);
            before = builder.GetPageContent(0, token);
            var selected = Select(before, recipe == "clip-remove");
            edit = recipe.EndsWith("remove", StringComparison.Ordinal) ? builder.RemovePath(selected, token)
                : builder.ReplacePath(selected, geometry, token);
            after = builder.GetPageContent(0, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reopened = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        using (var owned = ContentInventorySample.Builder())
        {
            try { await ContentInventorySample.Import(owned, reopened, asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
            roundtrip = owned.GetPageContent(0, token);
        }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred",
            recipe, asynchronous, edit, replacement = geometry.Segments.Select(segment => new { kind = segment.GetType().Name, data = (object)segment }).ToArray(),
            before = ContentInventorySample.Describe(before, token), after = ContentInventorySample.Describe(after, token),
            reopened = ContentInventorySample.Describe(roundtrip, token),
            note = "Source closes before owned edits. Replacements retain selected paint/style by contract. Clip paint removal keeps needed geometry and clipping termination, not coordinate erasure. These are unexecuted observations without pixel/geometry comparisons." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = ContentInventorySample.Builder(control == "replacement-cap" ? 1 : 16_777_216);
        await Populate(builder, false, token, asynchronous).ConfigureAwait(false);
        var selected = Select(builder.GetPageContent(0, token), control == "clip-replace");
        var geometry = Geometry();
        using var other = ContentInventorySample.Builder();
        if (control == "stale") builder.RemovePath(selected, token);
        bool refused = false; object? diagnostic = null;
        try
        {
            if (control == "foreign-selection") other.RemovePath(selected, token);
            else builder.ReplacePath(selected, geometry, token);
        }
        catch (ArgumentException error) when (control == "foreign-selection" && error.GetType() == typeof(ArgumentException) && error.ParamName == "element")
        { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
        catch (InvalidOperationException error) when (control == "stale" && error.GetType() == typeof(InvalidOperationException))
        { refused = true; diagnostic = new { exception = "InvalidOperationException" }; }
        catch (PdfException error) when (error.Operation == "ReplacePath" &&
            ((control == "clip-replace" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-024" && error.LimitName is null) ||
             (control == "replacement-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxContentEditReplacementBytes")))
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The path-edit refusal unexpectedly succeeded.");
        return new { control, asynchronous, refused, diagnostic, note = "Unexecuted consumer; setup outside catch, unrelated errors/cancellation propagate." };
    }
}
