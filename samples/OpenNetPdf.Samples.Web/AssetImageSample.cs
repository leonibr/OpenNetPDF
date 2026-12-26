namespace OpenNetPdf.Samples.Web;

internal static class AssetImageSample
{
    internal sealed record Recipe(string Id, string? Codec = null, string? Preset = null);
    internal static readonly Recipe[] Recipes = [new("ordinary"), new("alpha"),
        new("baseline", "jpeg-baseline", "rgb"), new("progressive", "jpeg-progressive", "rgb"),
        new("fax", "fax-2d", "group4"), new("jbig2", "jbig2-mmr", "mmr"),
        new("jbig2-globals", "jbig2-text", "arithmetic"), new("indexed", "tiff-basic", "palette4-packbits"),
        new("jp2", "jp2-lossless", "rgb"), new("jp2-alpha", "jp2-alpha", "rgba") ];
    internal static readonly string[] Controls = ["work-cap", "foreign", "disposed", "output-cap",
        "samples-mask", "samples-indexed", "samples-output-cap"];
    internal sealed record Result(byte[] Payload, object Description);

    private static PdfAssetExtractionOptions Options(string? control = null) => new()
    {
        Kinds = PdfAssetKinds.Image,
        MaxAssets = 128, MaxOccurrences = 1024, MaxFormDepth = 16, MaxFormInvocations = 256,
        MaxPathSegments = 4096, MaxMetadataNodes = 8192, MaxMetadataDepth = 32,
        MaxEncodedBytes = 4_194_304, MaxDecodedBytes = 4_194_304,
        MaxWork = control == "work-cap" ? 1 : 20_000_000,
        MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
    };

    private static async Task<Stream> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        var selected = Recipes.Single(item => item.Id == recipe);
        if (selected.Id == "ordinary")
            return typeof(AssetImageSample).Assembly.GetManifestResourceStream("sample-content/inventory-images.pdf")
                ?? throw new InvalidOperationException("The original image asset input is missing.");
        using var builder = ContentInventorySample.Builder();
        PdfImage image;
        if (selected.Id == "alpha")
        {
            using var input = typeof(AssetImageSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
                ?? throw new InvalidOperationException("The original alpha PNG is missing.");
            var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65_536,
                MaxDimension = 64, MaxPixels = 4096, MaxChunks = 64,
                MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768 };
            image = asynchronous ? await builder.AddPngAsync(input, options, token).ConfigureAwait(false)
                : builder.AddPng(input, options, token);
        }
        else image = await CodecSample.Register(builder, selected.Codec!, selected.Preset!, asynchronous, token).ConfigureAwait(false);
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawImage(image, 30, 600, 64, 64, token); page.DrawImage(image, 130, 600, 32, 64, token);
        using var output = ContentInventorySample.Slab();
        await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
        return new MemoryStream(output.ToArray(), writable: false);
    }

    private static async Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(source, ContentInventorySample.OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, ContentInventorySample.OpenOptions(), token);

    private static async Task<PdfPageAssets> Inventory(PdfDocument document, bool asynchronous, CancellationToken token, string? control = null)
        => asynchronous ? await document.GetPageAssetsAsync(0, Options(control), token).ConfigureAwait(false)
            : document.GetPageAssets(0, Options(control), token);

    private static async Task<long> Copy(PdfDocument document, PdfAsset asset, Stream output,
        bool decoded, bool asynchronous, CancellationToken token, long cap = ContentInventorySample.OutputLimit)
    {
        var options = new PdfAssetCopyOptions { LeaveOpen = true, MaxOutputBytes = cap,
            MaxDecodedBytes = 4_194_304, Deadline = TimeSpan.FromSeconds(30),
            Representation = decoded ? PdfAssetRepresentation.DecodedStream : PdfAssetRepresentation.EncodedStream };
        return asynchronous ? await document.CopyAssetToAsync(asset, output, options, token).ConfigureAwait(false)
            : document.CopyAssetTo(asset, output, options, token);
    }

    private static async Task<PdfDecodedImageInfo> Samples(PdfDocument document, PdfAsset asset, Stream output,
        bool asynchronous, CancellationToken token, long cap = ContentInventorySample.OutputLimit)
    {
        var options = new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = cap };
        return asynchronous ? await document.DecodeAssetImageToAsync(asset, output, options, token).ConfigureAwait(false)
            : document.DecodeAssetImageTo(asset, output, options, token);
    }

    internal static async Task<Result> Run(string recipe, bool decoded, bool asynchronous, CancellationToken token,
        int? assetIndex = null, bool samples = false)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var source = await Source(recipe, asynchronous, token).ConfigureAwait(false);
        var document = await Open(source, asynchronous, token).ConfigureAwait(false);
        using var output = ContentInventorySample.Slab();
        PdfPageAssets inventory; long copied; PdfDecodedImageInfo? sampleInfo = null;
        try
        {
            inventory = await Inventory(document, asynchronous, token).ConfigureAwait(false);
            if (assetIndex is { } index && (index < 0 || index >= inventory.Assets.Count))
                throw new ArgumentOutOfRangeException(nameof(assetIndex));
            var selected = assetIndex is { } chosen ? inventory.Assets[chosen]
                : inventory.Assets.First(asset => asset.Kind == PdfAssetKind.Image);
            if (samples)
            {
                sampleInfo = await Samples(document, selected, output, asynchronous, token).ConfigureAwait(false);
                copied = output.Length;
            }
            else copied = await Copy(document, selected, output, decoded, asynchronous, token).ConfigureAwait(false);
        }
        finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new { status = "Implemented — verification deferred",
            recipe, asynchronous, representation = samples ? "ImageSamples" : decoded ? "DecodedStream" : "EncodedStream",
            copied, sampleInfo, inventory,
            note = "Explicit Image kinds, opaque source-bound handles and repeated occurrence provenance. Output completes before reader closure; metadata projected afterwards. DecodedStream removes transport only. ImageSamples are intrinsic unsigned interleaved Gray/RGB rows, alpha last when present; <=8-bit precision uses one byte, higher precision uses two big-endian right-justified bytes. No header, padding, range stretching, occurrence-state evaluation or rendering. External masks and Indexed color need separate processing and refuse sample decoding. Download uses generic binary naming." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        using var source = await Source(control == "samples-mask" ? "alpha" : control == "samples-indexed" ? "indexed" : "ordinary",
            asynchronous, token).ConfigureAwait(false);
        var document = await Open(source, asynchronous, token).ConfigureAwait(false);
        Stream? otherSource = null;
        PdfDocument? other = null;
        using var output = ContentInventorySample.Slab();
        try
        {
            otherSource = await Source("ordinary", asynchronous, token).ConfigureAwait(false);
            other = await Open(otherSource, asynchronous, token).ConfigureAwait(false);
            PdfAsset? selected = null;
            if (control != "work-cap")
                selected = (await Inventory(document, asynchronous, token).ConfigureAwait(false)).Assets.First(asset => asset.Kind == PdfAssetKind.Image);
            if (control == "disposed") await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false);
            var sampleControl = control.StartsWith("samples-", StringComparison.Ordinal);
            var operation = sampleControl ? asynchronous ? "DecodeAssetImageToAsync" : "DecodeAssetImageTo"
                : control == "work-cap"
                ? asynchronous ? "GetPageAssetsAsync" : "GetPageAssets"
                : asynchronous ? "CopyAssetToAsync" : "CopyAssetTo";
            bool refused = false; object? diagnostic = null;
            try
            {
                if (control == "work-cap") _ = await Inventory(document, asynchronous, token, control).ConfigureAwait(false);
                else if (sampleControl) _ = await Samples(document, selected!, output, asynchronous, token,
                    control == "samples-output-cap" ? 1 : ContentInventorySample.OutputLimit).ConfigureAwait(false);
                else _ = await Copy(control == "foreign" ? other : document, selected!, output, false, asynchronous, token,
                    control == "output-cap" ? 1 : ContentInventorySample.OutputLimit).ConfigureAwait(false);
            }
            catch (ArgumentException error) when (control == "foreign" && error.GetType() == typeof(ArgumentException) && error.ParamName == "asset")
            { refused = true; diagnostic = new { exception = "ArgumentException", error.ParamName }; }
            catch (ObjectDisposedException) when (control == "disposed")
            { refused = true; diagnostic = new { exception = "ObjectDisposedException" }; }
            catch (PdfException error) when (error.Operation == operation &&
                (((control is "samples-mask" or "samples-indexed") && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-032" && error.LimitName is null) ||
                 (control == "work-cap" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxWork") ||
                 ((control is "output-cap" or "samples-output-cap") && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxOutputBytes")))
            { refused = true; diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            if (!refused) throw new InvalidOperationException("The asset refusal unexpectedly succeeded.");
            return new { control, asynchronous, refused, diagnostic, partialOutputBytes = output.Length,
                note = "Unexecuted consumer; setup outside catch. Caller output can retain a failed prefix, and this sample discards it. Unrelated failures/cancellation propagate." };
        }
        finally
        {
            try { if (other is not null) await ContentInventorySample.Close(other, asynchronous).ConfigureAwait(false); }
            finally
            {
                try { otherSource?.Dispose(); }
                finally { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
            }
        }
    }
}
