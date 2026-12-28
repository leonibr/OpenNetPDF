namespace OpenNetPdf.Samples.Web;

internal static partial class CodecSample
{
    internal static readonly string[] Recipes = ["jpeg-baseline", "jpeg-progressive", "fax-1d", "fax-2d",
        "tiff-basic", "tiff-lzw", "tiff-fax", "jbig2-mmr", "jbig2-arithmetic", "jbig2-text", "jbig2-halftone",
        "jp2-lossless", "jp2-lossy", "jp2-alpha"];
    internal static bool IsRecipe(string recipe) => Array.IndexOf(Recipes, recipe) >= 0;
    internal static string[] Presets(string recipe) => recipe switch
    {
        "jpeg-baseline" or "jpeg-progressive" => ["gray", "rgb"],
        "fax-1d" => ["runs", "runs-inverted-flag"],
        "fax-2d" => ["mixed", "group4", "group4-inverted-flag"],
        "tiff-basic" => ["gray2-strips", "rgb16-planar-rotated", "rgba8-tile", "palette4-packbits"],
        "tiff-lzw" => ["gray8-lzw-predictor", "gray16-lzw-predictor"],
        "tiff-fax" => ["fax-mh", "fax-t4", "fax-t6", "fax-pages-0", "fax-pages-1", "fax-pages-2"],
        "jbig2-mmr" => ["mmr"],
        "jbig2-arithmetic" or "jbig2-text" or "jbig2-halftone" => Jbig2Presets(recipe),
        "jp2-lossless" => ["gray", "rgb", "gray16"],
        "jp2-lossy" => ["rgb"],
        "jp2-alpha" => ["rgba"],
        _ => []
    };
    internal static bool IsPreset(string recipe, string preset) => Array.IndexOf(Presets(recipe), preset) >= 0;
    private static Stream Resource(string name) => typeof(CodecSample).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException("A fixed codec fixture is missing.");

    internal static async Task<PdfImage> Register(PdfDocumentBuilder builder, string recipe, string preset,
        bool asynchronous, CancellationToken token)
    {
        if (!IsPreset(recipe, preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (recipe is "jbig2-arithmetic" or "jbig2-text" or "jbig2-halftone")
            return await RegisterJbig2Recipe(builder, recipe, preset, asynchronous, token).ConfigureAwait(false);
        string name;
        if (recipe == "jpeg-baseline") name = $"sample-jpeg-{preset}.jpg";
        else if (recipe == "jpeg-progressive") name = $"sample-codec/progressive-{preset}.jpg";
        else if (recipe == "fax-1d") name = "sample-codec/fax-1d.bin";
        else if (recipe == "fax-2d") name = preset == "mixed" ? "sample-codec/fax-mixed.bin" : "sample-codec/fax-2d.bin";
        else if (recipe == "jbig2-mmr") name = "sample-codec/jbig2-mmr.bin";
        else if (recipe == "jp2-lossless") name = $"sample-codec/jp2-{preset}-lossless.jp2";
        else if (recipe == "jp2-lossy") name = "sample-codec/jp2-rgb-lossy.jp2";
        else if (recipe == "jp2-alpha") name = "sample-codec/jp2-rgba-lossless.jp2";
        else if (recipe == "tiff-fax" && preset.StartsWith("fax-pages-", StringComparison.Ordinal)) name = "sample-codec/fax-pages.tif";
        else name = $"sample-codec/{preset}.tif";
        using var input = Resource(name);
        if (recipe is "jpeg-baseline" or "jpeg-progressive")
        {
            var options = new PdfJpegOptions { LeaveOpen = true, MaxInputBytes = 65_536,
                MaxDimension = 64, MaxPixels = 4096, MaxMarkers = 1024 };
            return asynchronous ? await builder.AddJpegAsync(input, options, token).ConfigureAwait(false)
                : builder.AddJpeg(input, options, token);
        }
        if (recipe is "fax-1d" or "fax-2d")
        {
            var options = new PdfCcittOptions
            {
                LeaveOpen = true, Columns = 8, Rows = 2, EndOfBlock = false,
                Encoding = recipe == "fax-1d" ? PdfFaxEncoding.Group3OneDimensional
                    : preset == "mixed" ? PdfFaxEncoding.Group3Mixed : PdfFaxEncoding.Group4,
                EndOfLine = preset == "mixed", BlackIs1 = preset.EndsWith("-inverted-flag", StringComparison.Ordinal)
            };
            return asynchronous ? await builder.AddCcittAsync(input, options, token).ConfigureAwait(false)
                : builder.AddCcitt(input, options, token);
        }
        var advanced = new PdfAdvancedImageOptions { LeaveOpen = true };
        if (recipe == "jbig2-mmr")
            return asynchronous ? await builder.AddJbig2Async(input, options: advanced, cancellationToken: token).ConfigureAwait(false)
                : builder.AddJbig2(input, options: advanced, cancellationToken: token);
        if (recipe is "jp2-lossless" or "jp2-lossy" or "jp2-alpha")
            return asynchronous ? await builder.AddJpeg2000Async(input, advanced, token).ConfigureAwait(false)
                : builder.AddJpeg2000(input, advanced, token);
        var pageIndex = recipe == "tiff-fax" && preset.StartsWith("fax-pages-", StringComparison.Ordinal) ? preset[^1] - '0' : 0;
        return asynchronous ? await builder.AddTiffAsync(input, pageIndex, advanced, token).ConfigureAwait(false)
            : builder.AddTiff(input, pageIndex, advanced, token);
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (control is not ("malformed-tiff" or "associated-alpha" or "decode-output-limit" or "jbig2-truncated"))
            throw new ArgumentOutOfRangeException(nameof(control));
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxImages = 2, MaxAccountedStorageBytes = 16_777_216,
            MaxWorkPerOperation = 20_000_000, MaxLifetimeWork = 100_000_000,
            Deadline = TimeSpan.FromSeconds(30)
        });
        try
        {
            if (control == "decode-output-limit")
            {
                var image = await Register(builder, "jpeg-baseline", "gray", asynchronous, token).ConfigureAwait(false);
                using var output = Slab(64);
                var options = new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = 1 };
                if (asynchronous) await builder.DecodeImageAsync(image, output, options, token).ConfigureAwait(false);
                else builder.DecodeImage(image, output, options, token);
            }
            else if (control == "jbig2-truncated")
            {
                using var input = Resource("sample-codec/jbig2-truncated.bin");
                var options = new PdfAdvancedImageOptions { LeaveOpen = true };
                if (asynchronous) await builder.AddJbig2Async(input, options: options, cancellationToken: token).ConfigureAwait(false);
                else builder.AddJbig2(input, options: options, cancellationToken: token);
            }
            else
            {
                using var input = Resource(control == "malformed-tiff" ? "sample-codec/malformed-offset.tif"
                    : "sample-codec/associated-alpha.tif");
                var options = new PdfAdvancedImageOptions { LeaveOpen = true };
                if (asynchronous) await builder.AddTiffAsync(input, 0, options, token).ConfigureAwait(false);
                else builder.AddTiff(input, 0, options, token);
            }
        }
        catch (PdfException error) when (
            control == "decode-output-limit" && error.Code == "ResourceLimitExceeded" && error.LimitName == "MaxOutputBytes" && error.FeatureId == "PDF-080"
            || control == "malformed-tiff" && error.Code == "MalformedInput" && error.FeatureId == "PDF-015" && error.Operation is "AddTiff" or "AddTiffAsync"
            || control == "associated-alpha" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-015" && error.Operation is "AddTiff" or "AddTiffAsync"
            || control == "jbig2-truncated" && error.Code == "MalformedInput" && error.FeatureId == "PDF-015" && error.Operation is "AddJbig2" or "AddJbig2Async")
        {
            return new { status = Status, control, asynchronous, refused = true, error.Code,
                error.Operation, error.FeatureId, error.LimitName, error.SourceOffset };
        }
        throw new InvalidOperationException("A fixed negative codec control unexpectedly succeeded.");
    }
}
