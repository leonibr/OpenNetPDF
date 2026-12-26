namespace OpenNetPdf.Samples.Web;

internal static partial class NavigationSample
{
    internal static bool HasSource(string recipe) => recipe is "destinations" or "links";
    private static Stream Fixture(string name) => typeof(NavigationSample).Assembly
        .GetManifestResourceStream($"sample-navigation/{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original navigation fixture is missing.");

    internal static async Task<Result> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (!HasSource(recipe)) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = Fixture(recipe == "links" ? "links-native-style" : "destinations-native");
        using var builder = Builder();
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfNavigation original; PdfNavigationImportReport report;
        try
        {
            original = await Read(source, asynchronous, token).ConfigureAwait(false);
            report = await Import(builder, source, [1, 0], "native/", false, asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        object? nonuniformRefusal = null, beforeRefusal = null, afterRefusal = null;
        if (recipe == "links")
        {
            beforeRefusal = View(builder.GetNavigation(token));
            try { builder.ResizePage(1, new PdfPageSize(600, 200), PdfPageResizeMode.ScaleContent, token); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-043"
                && error.Operation == "ResizePage" && error.LimitName is null
                && Equals(error.Data["PdfLibrary.UnsupportedBoundary"], "I45-link-nonuniform-border-scaling"))
            {
                nonuniformRefusal = new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                    Boundary = error.Data["PdfLibrary.UnsupportedBoundary"] };
            }
            if (nonuniformRefusal is null) throw new InvalidOperationException("The native scalar-border resize did not produce its selected refusal.");
            afterRefusal = View(builder.GetNavigation(token));
            builder.ResizePage(1, new PdfPageSize(600, 800), PdfPageResizeMode.ScaleContent, token);
        }
        using var first = Slab(); using var second = Slab();
        await Save(builder, first, asynchronous, token).ConfigureAwait(false);
        await Save(builder, second, asynchronous, token).ConfigureAwait(false);
        var reopened = await Open(first, asynchronous, token).ConfigureAwait(false);
        PdfNavigation copied;
        try { copied = await Read(reopened, asynchronous, token).ConfigureAwait(false); }
        finally { await Close(reopened, asynchronous).ConfigureAwait(false); }
        return new(first.ToArray(), new { status = Status, recipe, preset = "native-source", asynchronous,
            original = View(original), report, nonuniformRefusal, beforeRefusal, afterRefusal,
            copied = View(copied), repeatedSaveBytes = second.Length,
            expectedScaledFirstLinkRectangle = recipe == "links" ? new PdfPageBox(40, 80, 240, 160) : null,
            declaredSourceQuadPoints = recipe == "links" ? new double[] { 20, 40, 120, 40, 120, 80, 20, 80 } : null,
            expectedScaledNativeQuadPoints = recipe == "links" ? new double[] { 40, 80, 240, 80, 240, 160, 40, 160 } : null,
            limitation = "Original native fixtures cover legacy dictionary and Unicode name-tree destinations, or normal appearance Form/red border/H-P plus GoTo/URI links. Source closes before both saves. Semantic snapshots do not expose border/AP bytes and do not establish native appearance preservation; output inspection and visual comparisons remain deferred." });
    }
}
