namespace OpenNetPdf.Samples.Web;

internal static class AssetPathSample
{
    internal static readonly string[] Recipes = ["mixed", "singular", "forms", "state", "empty", "mixed-assets"];
    internal static readonly string[] Controls = ["segments-cap", "occurrences-cap", "metadata-cap", "work-cap", "nonstream-copy"];
    private static async Task<Stream> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (recipe != "mixed-assets") return typeof(AssetPathSample).Assembly
            .GetManifestResourceStream($"sample-assets/paths-{recipe}.pdf")
            ?? throw new InvalidOperationException("The fixed original geometry input is missing.");
        using var builder = ContentInventorySample.Builder();
        await ContentInventorySample.Author(builder, asynchronous, token).ConfigureAwait(false);
        using var output = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        return new MemoryStream(output.ToArray(), writable: false);
    }
    private static PdfAssetExtractionOptions Options(string? control = null, bool allKinds = false) => new()
    {
        Kinds = allKinds ? PdfAssetKinds.All : PdfAssetKinds.Path,
        MaxAssets = 128, MaxOccurrences = control == "occurrences-cap" ? 1 : 1024,
        MaxFormDepth = 16, MaxFormInvocations = 256,
        MaxPathSegments = control == "segments-cap" ? 1 : 4096,
        MaxMetadataNodes = control == "metadata-cap" ? 1 : 16_384, MaxMetadataDepth = 32,
        MaxEncodedBytes = 4_194_304, MaxDecodedBytes = 4_194_304,
        MaxWork = control == "work-cap" ? 1 : 20_000_000,
        MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(input, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, ContentInventorySample.OpenOptions(), token);
    private static async Task<PdfPageAssets> Read(PdfDocument document, bool asynchronous, CancellationToken token,
        string? control = null, bool allKinds = false)
        => asynchronous ? await document.GetPageAssetsAsync(0, Options(control, allKinds), token).ConfigureAwait(false)
            : document.GetPageAssets(0, Options(control, allKinds), token);

    internal static async Task<object> Run(string recipe, bool asynchronous, bool allKinds, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfPageAssets inventory;
        try { inventory = await Read(document, asynchronous, token, allKinds: allKinds).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose(); token.ThrowIfCancellationRequested();
        return new
        {
            status = "Implemented — verification deferred", recipe, asynchronous, allKinds, inventory,
            note = "Detached native construction operands and each segment matrix, with original paint closure/fill rule and paint/clip/color/transparency metadata. Mixed and singular matrices remain provenance, without inverse flattening. Page metadata includes nonzero CropBox and Rotate90. Form invocations remain distinct; clip/n-only paths are not paint occurrences. No ink bounds, tessellation, SVG, mask compositing or rendered appearance is manufactured."
        };
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        var limit = control switch
        {
            "segments-cap" => "MaxPathSegments", "occurrences-cap" => "MaxOccurrences",
            "metadata-cap" => "MaxMetadataNodes", "work-cap" => "MaxWork", _ => null
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = await Source(control == "occurrences-cap" ? "forms" : "mixed", asynchronous, token).ConfigureAwait(false);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        using var output = ContentInventorySample.Slab();
        try
        {
            PdfAsset? selected = null;
            if (control == "nonstream-copy") selected = (await Read(document, asynchronous, token).ConfigureAwait(false))
                .Assets.First(asset => asset.Kind == PdfAssetKind.Path);
            var operation = asynchronous ? "GetPageAssetsAsync" : "GetPageAssets";
            try
            {
                if (selected is null) _ = await Read(document, asynchronous, token, control).ConfigureAwait(false);
                else if (asynchronous) _ = await document.CopyAssetToAsync(selected, output,
                    new PdfAssetCopyOptions { MaxOutputBytes = ContentInventorySample.OutputLimit }, token).ConfigureAwait(false);
                else _ = document.CopyAssetTo(selected, output,
                    new PdfAssetCopyOptions { MaxOutputBytes = ContentInventorySample.OutputLimit }, token);
            }
            catch (ArgumentException error) when (control == "nonstream-copy" && error.GetType() == typeof(ArgumentException) && error.ParamName == "asset")
            { return new { control, asynchronous, refused = true, exception = "ArgumentException", error.ParamName }; }
            catch (PdfException error) when (limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
                && error.Operation == operation && error.LimitName == limit)
            { return new { control, asynchronous, refused = true, error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            throw new InvalidOperationException("The path asset refusal unexpectedly succeeded.");
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
    }
}
