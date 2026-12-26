namespace OpenNetPdf.Samples.Web;

internal static class AssetFontSample
{
    internal static readonly string[] Recipes = ["glyf-full", "glyf-subset", "cff", "glyf-collection", "cff-collection", "nonembedded"];
    internal static readonly string[] Controls = ["nonembedded", "foreign", "disposed", "asset-cap", "occurrence-cap", "metadata-cap", "output-cap"];
    internal sealed record Result(byte[] Payload, object Description);
    private static PdfAssetExtractionOptions Options(string? control = null) => new()
    {
        Kinds = PdfAssetKinds.Font, MaxAssets = control == "asset-cap" ? 1 : 128,
        MaxOccurrences = control == "occurrence-cap" ? 1 : 1024,
        MaxMetadataNodes = control == "metadata-cap" ? 1 : 32_768,
        MaxMetadataDepth = 32, MaxFormDepth = 16, MaxFormInvocations = 256, MaxPathSegments = 4096,
        MaxEncodedBytes = 4_194_304, MaxDecodedBytes = 4_194_304,
        MaxWork = 50_000_000, MaxAccountedStorageBytes = 33_554_432, Deadline = TimeSpan.FromSeconds(30)
    };
    private static PdfOpenOptions OpenOptions() => new()
    {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 2,
        MaxIndirectObjects = 256, MaxTokenBytes = 65_536, MaxCollectionEntries = 32_768,
        MaxContentBytesPerStream = 1_048_576, MaxLifetimeContentBytes = 8_388_608,
        MaxContentOperatorsPerPage = 4096, MaxGraphicsStateDepth = 32,
        MaxAccountedStorageBytes = 67_108_864, MaxWorkPerOperation = 100_000_000,
        MaxLifetimeWork = 500_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<Stream> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (recipe == "nonembedded") return typeof(AssetFontSample).Assembly
            .GetManifestResourceStream("sample-assets/nonembedded.pdf")
            ?? throw new InvalidOperationException("The original nonembedded font input is missing.");
        var bytes = recipe is "glyf-full" or "glyf-subset"
            ? await FontSubsetSample.Download(recipe == "glyf-full" ? PdfFontEmbeddingMode.Full : PdfFontEmbeddingMode.Subset,
                asynchronous, false, token).ConfigureAwait(false)
            : await OpenTypeFontSample.AssetSource(recipe switch
            {
                "cff" => "cff-regular", "glyf-collection" => "glyf-regular",
                "cff-collection" => "cff-collection-regular", _ => throw new ArgumentOutOfRangeException(nameof(recipe))
            }, asynchronous, token).ConfigureAwait(false);
        return new MemoryStream(bytes, writable: false);
    }
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(input, OpenOptions(), token);
    private static async Task<PdfPageAssets> Inventory(PdfDocument document, bool asynchronous, CancellationToken token, string? control = null)
        => asynchronous ? await document.GetPageAssetsAsync(0, Options(control), token).ConfigureAwait(false)
            : document.GetPageAssets(0, Options(control), token);
    private static async Task<long> Copy(PdfDocument document, PdfAsset asset, Stream output, bool decoded,
        bool asynchronous, CancellationToken token, long cap = ContentInventorySample.OutputLimit)
    {
        var options = new PdfAssetCopyOptions { LeaveOpen = true, MaxOutputBytes = cap, MaxDecodedBytes = 4_194_304,
            Deadline = TimeSpan.FromSeconds(30), Representation = decoded ? PdfAssetRepresentation.DecodedStream : PdfAssetRepresentation.EncodedStream };
        return asynchronous ? await document.CopyAssetToAsync(asset, output, options, token).ConfigureAwait(false)
            : document.CopyAssetTo(asset, output, options, token);
    }
    internal static async Task<Result> Run(string recipe, bool decoded, bool asynchronous, CancellationToken token, int? assetIndex = null)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        using var output = ContentInventorySample.Slab();
        PdfPageAssets inventory; long? copied = null;
        try
        {
            inventory = await Inventory(document, asynchronous, token).ConfigureAwait(false);
            if (assetIndex is { } index && (index < 0 || index >= inventory.Assets.Count))
                throw new ArgumentOutOfRangeException(nameof(assetIndex));
            var selected = assetIndex is { } chosen ? inventory.Assets[chosen] : inventory.Assets.First(asset => asset.Kind == PdfAssetKind.Font);
            if (selected.EncodedByteLength is not null)
                copied = await Copy(document, selected, output, decoded, asynchronous, token).ConfigureAwait(false);
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose(); token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new
        {
            status = "Implemented — verification deferred", recipe, asynchronous,
            representation = decoded ? "DecodedStream" : "EncodedStream", copied, inventory,
            note = "Font kinds only. One occurrence per text show, including a multi-fragment TJ; transforms describe graphics CTM, not glyph bounds. Metadata contains native root/descendant/descriptor/encoding/width/map facts. Main font payload is the embedded program; dependency streams have separate indices. Nonembedded fonts have no output. No host font lookup, original collection reconstruction, glyph restoration, subset renaming, rendering or redistribution-rights inference. Source reader closes before metadata projection."
        });
    }
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        var limit = control switch
        {
            "asset-cap" => "MaxAssets", "occurrence-cap" => "MaxOccurrences",
            "metadata-cap" => "MaxMetadataNodes", "output-cap" => "MaxOutputBytes", _ => null
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var input = await Source(control is "nonembedded" or "occurrence-cap" ? "nonembedded" : "cff", asynchronous, token).ConfigureAwait(false);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        Stream? otherInput = null; PdfDocument? other = null;
        using var output = ContentInventorySample.Slab();
        try
        {
            if (control == "foreign")
            {
                otherInput = await Source("cff", asynchronous, token).ConfigureAwait(false);
                other = await Open(otherInput, asynchronous, token).ConfigureAwait(false);
            }
            var inventoryControl = control is "asset-cap" or "occurrence-cap" or "metadata-cap";
            PdfAsset? selected = null;
            if (!inventoryControl) selected = (await Inventory(document, asynchronous, token).ConfigureAwait(false))
                .Assets.First(asset => asset.Kind == PdfAssetKind.Font);
            if (control == "disposed") await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false);
            var operation = inventoryControl ? asynchronous ? "GetPageAssetsAsync" : "GetPageAssets"
                : asynchronous ? "CopyAssetToAsync" : "CopyAssetTo";
            try
            {
                if (inventoryControl) _ = await Inventory(document, asynchronous, token, control).ConfigureAwait(false);
                else _ = await Copy(control == "foreign" ? other! : document, selected!, output, false, asynchronous, token,
                    control == "output-cap" ? 1 : ContentInventorySample.OutputLimit).ConfigureAwait(false);
            }
            catch (ArgumentException error) when ((control is "foreign" or "nonembedded") && error.GetType() == typeof(ArgumentException) && error.ParamName == "asset")
            { return new { control, asynchronous, refused = true, exception = "ArgumentException", error.ParamName }; }
            catch (ObjectDisposedException) when (control == "disposed")
            { return new { control, asynchronous, refused = true, exception = "ObjectDisposedException" }; }
            catch (PdfException error) when (limit is not null && error.Operation == operation && error.Code == "ResourceLimitExceeded"
                && error.FeatureId == "PDF-080" && error.LimitName == limit)
            { return new { control, asynchronous, refused = true, error.Code, error.FeatureId, error.Operation, error.LimitName, partialBytes = output.Length }; }
            throw new InvalidOperationException("The font asset refusal unexpectedly succeeded.");
        }
        finally
        {
            try { if (other is not null) await ContentInventorySample.Close(other, asynchronous).ConfigureAwait(false); }
            finally
            {
                try { otherInput?.Dispose(); }
                finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
            }
        }
    }
}
