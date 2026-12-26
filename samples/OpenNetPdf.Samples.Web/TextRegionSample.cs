namespace OpenNetPdf.Samples.Web;

internal static class TextRegionSample
{
    internal static readonly string[] Recipes = ["geometry-0", "geometry-90", "geometry-180", "geometry-270", "actual-text", "zero-length", "unlocated"];
    internal static readonly string[] Regions = ["page", "partial", "edge", "empty"];

    private static PdfTextRegionOptions Options(PdfTextRegionSelection selection, bool lowWork = false) => new()
    {
        Selection = selection, MaxFragments = 8192, MaxGlyphs = 4096, MaxTextCodeUnits = 8192,
        MaxWork = lowWork ? 1 : 5_000_000, MaxAccountedStorageBytes = 8_388_608,
        Deadline = TimeSpan.FromSeconds(20)
    };

    internal static async Task<object> Run(string recipe, string region, bool asynchronous, bool display, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0 || Array.IndexOf(Regions, region) < 0)
            throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract(recipe, asynchronous, token).ConfigureAwait(false);
        var layout = source.Text.AnalyzeLayout(TextLayoutProvenanceSample.Options(display, source.Page), token);
        var first = layout.Fragments.FirstOrDefault(fragment => fragment.Bounds is { } box && box.Right > box.Left && box.Top > box.Bottom)?.Bounds
            ?? new PdfPageBox(0, 0, 280, 280);
        var box = region switch
        {
            "partial" => new PdfPageBox(first.Left, first.Bottom, first.Left + (first.Right - first.Left) / 2, first.Top),
            "edge" => new PdfPageBox(first.Right, first.Bottom, first.Right + 1, first.Top),
            "empty" => new PdfPageBox(-10_000, -10_000, -9990, -9990),
            _ => new PdfPageBox(-1000, -1000, 2000, 2000)
        };
        var intersects = layout.SelectRegion(box, Options(PdfTextRegionSelection.Intersects), token);
        var contained = layout.SelectRegion(box, Options(PdfTextRegionSelection.Contained), token);
        token.ThrowIfCancellationRequested();
        return new { status = "Implemented — verification deferred",
            recipe, region, asynchronous, coordinateSpace = layout.CoordinateSpace.ToString(), layout.PageInfo,
            firstMetricBounds = first, requestedBox = box, intersects, contained,
            note = "Bounds are metric AABBs in the existing layout coordinates. Partial and edge boxes are relative to the first located fragment, not expected-result assertions. Other occurrences may overlap. Source closes before analysis/selection; no second Crop/Rotate transform or invented geometry." };
    }

    internal static async Task<object> WorkControl(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var source = await TextLayoutProvenanceSample.Extract("geometry-0", asynchronous, token).ConfigureAwait(false);
        var layout = source.Text.AnalyzeLayout(TextLayoutProvenanceSample.Options(false, source.Page), token);
        bool refused = false; object? diagnostic = null;
        try { _ = layout.SelectRegion(new PdfPageBox(0, 0, 300, 320), Options(PdfTextRegionSelection.Intersects, true), token); }
        catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" &&
            error.Operation == "SelectRegion" && error.LimitName == "MaxWork")
        { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (!refused) throw new InvalidOperationException("The region work-cap refusal unexpectedly succeeded.");
        return new { asynchronous, refused, diagnostic, note = "Unexecuted consumer; setup outside narrow catch. Unrelated failures/cancellation propagate." };
    }
}
