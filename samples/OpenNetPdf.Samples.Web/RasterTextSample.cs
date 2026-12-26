namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTextSample
{
    internal static async Task<RasterPathsSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source(recipe, asynchronous, token).ConfigureAwait(false), false);
        var open = new PdfOpenOptions {
            LeaveOpen = true, MaxInputBytes = SourceLimit, MaxPages = 1, MaxIndirectObjects = 128,
            MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 65536,
            MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
            MaxLifetimeWork = 200000000, Deadline = TimeSpan.FromSeconds(30)
        };
        var document = asynchronous ? await PdfDocument.OpenAsync(input, open, token).ConfigureAwait(false)
            : PdfDocument.Open(input, open, token);
        PdfRenderedPage? pixels = null; byte[]? boundProgram = null;
        try {
            try {
                PdfRenderFontBinding[] bindings = [];
                if (recipe == "explicit-binding") {
                    var assetOptions = new PdfAssetExtractionOptions {
                        Kinds = PdfAssetKinds.Font, MaxAssets = 4, MaxOccurrences = 16,
                        MaxMetadataNodes = 4096, MaxMetadataDepth = 16, MaxFormDepth = 4,
                        MaxFormInvocations = 16, MaxPathSegments = 4096, MaxEncodedBytes = 262144,
                        MaxDecodedBytes = 262144, MaxWork = 10000000,
                        MaxAccountedStorageBytes = 16777216, Deadline = TimeSpan.FromSeconds(30)
                    };
                    var inventory = asynchronous ? await document.GetPageAssetsAsync(0, assetOptions, token).ConfigureAwait(false)
                        : document.GetPageAssets(0, assetOptions, token);
                    var font = inventory.Assets.Single(asset => asset.Kind == PdfAssetKind.Font &&
                        asset.SourceObjectNumber == 5 && asset.SourceGeneration == 0);
                    boundProgram = await FontProgram(asynchronous, token).ConfigureAwait(false);
                    bindings = [new(font, boundProgram)];
                }
                var options = new PdfRenderOptions {
                    Dpi = 96, FontBindings = bindings,
                    Limits = new() {
                        MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144, MaxOutputBytes = 1048576,
                        MaxAccountedStorageBytes = 67108864, MaxDecodedBytes = 16777216,
                        MaxWork = 100000000, MaxCommands = 4096, MaxPathSegments = 32768,
                        MaxGlyphs = 128, MaxGlyphPoints = 65536, MaxResourceDepth = 16,
                        MaxGroupDepth = 8, MaxResourceInvocations = 512, MaxFunctionEvaluations = 4096,
                        MaxDiagnostics = 32, MaxFontProgramBytes = 65536, Deadline = TimeSpan.FromSeconds(30)
                    }
                };
                pixels = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, options, token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, 0, options, token);
            }
            finally {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                finally { if (boundProgram is not null) Array.Clear(boundProgram); }
            }
            token.ThrowIfCancellationRequested();
            return new(pixels, new {
                status = "Implemented — verification deferred", recipe, asynchronous,
                pixels.Width, pixels.Height, pixels.Stride, pixels.Dpi, pixels.SourcePageIndex,
                pixels.EffectiveRegion, pixels.EffectiveRotation, format = pixels.Format.ToString(), pixels.Report,
                sourceClosed = true, declaredPdfWidth = 600,
                metricConstruction = Array.IndexOf(MetricRecipes, recipe) >= 0 ? MetricConstruction(recipe) : null,
                qualification = "Fixed native sources with licensed ABeeZee or original AM metric outlines. PDF advances deliberately use declared widths, not font advances. No independent pixel comparison or executed rendering claim. Explicit binding uses a same-document font identity; no host font lookup."
            });
        }
        catch { pixels?.Dispose(); throw; }
    }
}
