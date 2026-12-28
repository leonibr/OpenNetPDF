namespace OpenNetPdf.Samples.Web;

internal static class ContentNestedSample
{
    internal sealed record Recipe(string Id, PdfContentElementKind Kind, bool Native, bool Remove);
    internal static readonly Recipe[] Recipes =
    [
        new("authored-text-replace", PdfContentElementKind.Text, false, false),
        new("authored-text-remove", PdfContentElementKind.Text, false, true),
        new("authored-image-replace", PdfContentElementKind.Image, false, false),
        new("authored-image-remove", PdfContentElementKind.Image, false, true),
        new("authored-path-replace", PdfContentElementKind.Path, false, false),
        new("authored-path-remove", PdfContentElementKind.Path, false, true),
        new("native-text-replace", PdfContentElementKind.Text, true, false),
        new("native-text-remove", PdfContentElementKind.Text, true, true),
        new("native-image-replace", PdfContentElementKind.Image, true, false),
        new("native-image-remove", PdfContentElementKind.Image, true, true),
        new("native-path-replace", PdfContentElementKind.Path, true, false),
        new("native-path-remove", PdfContentElementKind.Path, true, true)
    ];
    internal static readonly string[] Controls = ["stale", "replacement-cap"];
    internal sealed record Result(byte[] Pdf, object Description);

    internal static async Task Author(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        builder.SetOptionalContent(new([new("hidden", "Retained hidden branch", ["View"])], [],
            new("default", OffGroupIds: ["hidden"]), []), token);
        var font = await LayerAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false);
        var image = await LayerAuthoringSample.Image(builder, asynchronous, token).ConfigureAwait(false);
        image = builder.WithImageOptionalContent(image, "hidden", token);
        var child = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 200, 100) }, token);
        child.BeginOptionalContent("hidden", token);
        child.DrawText(font, "NESTED EDIT IMAGE PATH", 5, 80, 10, token);
        child.DrawText(font, "AFTER", 5, 65, 10, token);
        child.DrawImage(image, 5, 5, 40, 40, token);
        child.SetFillRgb(.2m, .4m, .7m, token);
        child.MoveTo(60, 5, token); child.LineTo(100, 5, token);
        child.CurveTo(120, 30, 80, 50, 60, 30, token); child.ClosePath(token);
        child.Fill(PdfFillRule.EvenOdd, token); child.EndOptionalContent(token);
        var leaf = child.Complete(token);
        var parent = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 400, 120) }, token);
        parent.DrawTransparencyGroup(leaf, 1, 0, 0, 1, 0, 0, token);
        parent.DrawTransparencyGroup(leaf, 1, 0, 0, 1, 200, 0, token);
        var shared = parent.Complete(token);
        var page = builder.AddPage(PdfPageSize.Letter);
        page.DrawTransparencyGroup(shared, 1, 0, 0, 1, 30, 600, token);
        page.DrawTransparencyGroup(shared, 1, 0, 0, 1, 30, 400, token);
    }

    private static async Task Populate(PdfDocumentBuilder builder, bool native, bool asynchronous, CancellationToken token)
    {
        if (!native) { await Author(builder, asynchronous, token).ConfigureAwait(false); return; }
        using var encoded = ContentInventorySample.Slab();
        using (var authored = ContentInventorySample.Builder())
        {
            await Author(authored, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(authored, encoded, asynchronous, token).ConfigureAwait(false);
        }
        encoded.Position = 0;
        var source = asynchronous ? await PdfDocument.OpenAsync(encoded, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(encoded, ContentInventorySample.OpenOptions(), token);
        try { await ContentInventorySample.Import(builder, source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    private static PdfContentElement Select(PdfPageContentSnapshot snapshot, PdfContentElementKind kind, int occurrence)
        => snapshot.Elements.Where(element => element.Kind == kind && element.InvocationPath.Count >= 3 &&
            (kind != PdfContentElementKind.Text || element.Text == "NESTED EDIT IMAGE PATH")).Skip(occurrence).First();

    internal static async Task<Result> Run(string recipe, int occurrence, bool asynchronous, CancellationToken token)
    {
        var selectedRecipe = Recipes.Single(item => item.Id == recipe);
        if (occurrence is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(occurrence));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var repeated = ContentInventorySample.Slab();
        PdfPageContentSnapshot before, after, roundtrip;
        PdfContentEditReport edit;
        IReadOnlyList<int> invocation;
        using (var builder = ContentInventorySample.Builder())
        {
            await Populate(builder, selectedRecipe.Native, asynchronous, token).ConfigureAwait(false);
            before = builder.GetPageContent(0, token);
            var selection = Select(before, selectedRecipe.Kind, occurrence); invocation = selection.InvocationPath;
            if (selectedRecipe.Kind == PdfContentElementKind.Text)
                edit = selectedRecipe.Remove ? builder.RemoveText(selection, token) : builder.ReplaceText(selection, "EDITED", token);
            else if (selectedRecipe.Kind == PdfContentElementKind.Image)
                edit = selectedRecipe.Remove ? builder.RemoveImage(selection, token)
                    : builder.ReplaceImage(selection, await LayerAuthoringSample.Image(builder, asynchronous, token).ConfigureAwait(false), token);
            else edit = selectedRecipe.Remove ? builder.RemovePath(selection, token)
                : builder.ReplacePath(selection, new([new PdfPathMoveTo(60, 5), new PdfPathLineTo(130, 5),
                    new PdfPathLineTo(90, 55), new PdfPathClose()]), token);
            after = builder.GetPageContent(0, token);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, repeated, asynchronous, token).ConfigureAwait(false);
        }
        output.Position = 0;
        var reopened = asynchronous ? await PdfDocument.OpenAsync(output, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(output, ContentInventorySample.OpenOptions(), token);
        PdfOptionalContent graph;
        using (var owned = ContentInventorySample.Builder())
        {
            try { await ContentInventorySample.Import(owned, reopened, asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(reopened, asynchronous).ConfigureAwait(false); }
            graph = owned.GetOptionalContent(token); roundtrip = owned.GetPageContent(0, token);
        }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, occurrence, asynchronous, invocation, edit,
            before = ContentInventorySample.Describe(before, token), after = ContentInventorySample.Describe(after, token),
            roundtrip = ContentInventorySample.Describe(roundtrip, token), graph, repeatedSaveBytes = repeated.Length,
            note = "Two child invocations inside a parent invoked twice: select one of four lexical paths. Copy-on-write edits should retain the other three uses, hidden marker, object membership, matrices and styles by contract. Snapshots/reimport are unexecuted observations, not comparisons. Whole-show edits are not reflow; removal is not redaction or erasure."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var builder = ContentInventorySample.Builder(control == "replacement-cap" ? 1 : 16_777_216);
        await Populate(builder, true, asynchronous, token).ConfigureAwait(false);
        var selection = Select(builder.GetPageContent(0, token), PdfContentElementKind.Text, 0);
        if (control == "stale") builder.ReplaceText(selection, "EDITED", token);
        try { builder.ReplaceText(selection, "EDITED", token); }
        catch (InvalidOperationException error) when (control == "stale" && error.GetType() == typeof(InvalidOperationException))
        { return new { control, asynchronous, refused = true, exception = "InvalidOperationException" }; }
        catch (PdfException error) when (control == "replacement-cap" && error.Operation == "ReplaceText" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.LimitName == "MaxContentEditReplacementBytes")
        { return new { control, asynchronous, refused = true, error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        throw new InvalidOperationException("The nested edit refusal unexpectedly succeeded.");
    }
}
