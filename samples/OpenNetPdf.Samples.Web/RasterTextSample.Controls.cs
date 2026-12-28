namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTextSample
{
    internal static readonly string[] Controls = ["unbound-font", "foreign-font", "disposed-font", "duplicate-binding", "embedded-replacement"];

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var input = new MemoryStream(await Source(control == "embedded-replacement" ? "fill" : "explicit-binding", asynchronous, token).ConfigureAwait(false), false);
        var document = await Open(input).ConfigureAwait(false);
        PdfDocument? foreign = null; byte[]? program = null; object? diagnostic = null;
        try {
            PdfRenderFontBinding[] bindings = [];
            if (control != "unbound-font") {
                var owner = document;
                if (control is "foreign-font" or "disposed-font") {
                    // A separate reader must never share a binding merely because
                    // its source has identical object numbers and font metadata.
                    using var foreignInput = new MemoryStream(await Source("explicit-binding", asynchronous, token).ConfigureAwait(false), false);
                    foreign = await Open(foreignInput).ConfigureAwait(false); owner = foreign;
                    var asset = await FontAsset(owner).ConfigureAwait(false);
                    program = await FontProgram(asynchronous, token).ConfigureAwait(false);
                    bindings = [new(asset, program)];
                    if (control == "disposed-font") {
                        await ContentInventorySample.Close(foreign, asynchronous).ConfigureAwait(false); foreign = null;
                    }
                    // Keep the live foreign reader's underlying stream alive
                    // through the actual rejected Render call below.
                    return await Attempt(bindings).ConfigureAwait(false);
                }
                var selected = await FontAsset(owner).ConfigureAwait(false);
                program = await FontProgram(asynchronous, token).ConfigureAwait(false);
                bindings = control == "duplicate-binding" ? [new(selected, program), new(selected, program)] : [new(selected, program)];
            }
            return await Attempt(bindings).ConfigureAwait(false);
        }
        finally {
            try { if (foreign is not null) await ContentInventorySample.Close(foreign, asynchronous).ConfigureAwait(false); }
            finally {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                finally { if (program is not null) Array.Clear(program); }
            }
        }

        async Task<object> Attempt(PdfRenderFontBinding[] bindings) {
            var options = new PdfRenderOptions {
                FontBindings = bindings,
                Limits = new() { MaxWidth = 512, MaxHeight = 512, MaxPixels = 262144,
                    MaxOutputBytes = 1048576, MaxFontProgramBytes = control == "duplicate-binding" ? 131072 : 65536,
                    MaxAccountedStorageBytes = 67108864, MaxWork = 100000000, Deadline = TimeSpan.FromSeconds(30) }
            };
            string operation = asynchronous ? "RenderAsync" : "Render";
            try {
                using var unexpected = asynchronous ? await PdfRasterizer.RenderAsync(document, 0, options, token).ConfigureAwait(false)
                    : PdfRasterizer.Render(document, 0, options, token);
            }
            catch (PdfException error) when (control == "unbound-font" && error.Code == "UnsupportedFeature"
                && error.FeatureId == "PDF-040" && error.Operation == operation
                && error.Data["PdfLibrary.RenderReason"] is string reason && reason == "I47-unembedded-font") {
                diagnostic = new { error.Code, error.FeatureId, error.Operation, reason };
            }
            catch (ArgumentException error) when (control != "unbound-font" && error.ParamName == "options") {
                diagnostic = new { kind = "ArgumentException", error.ParamName };
            }
            if (diagnostic is null) throw new InvalidOperationException("The font binding control unexpectedly succeeded.");
            return new {
                status = "Implemented — verification deferred", control, asynchronous, diagnostic,
                qualification = "Source acquisition and exact font inventory precede the narrow Render catch. No control has run; unrelated failures propagate."
            };
        }
        async Task<PdfDocument> Open(Stream source) {
            var options = new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = SourceLimit, MaxPages = 1,
                MaxIndirectObjects = 128, MaxContentOperatorsPerPage = 1024, MaxContentBytesPerStream = 65536,
                MaxAccountedStorageBytes = 33554432, MaxWorkPerOperation = 50000000,
                MaxLifetimeWork = 200000000, Deadline = TimeSpan.FromSeconds(30) };
            return asynchronous ? await PdfDocument.OpenAsync(source, options, token).ConfigureAwait(false)
                : PdfDocument.Open(source, options, token);
        }
        async Task<PdfAsset> FontAsset(PdfDocument owner) {
            var options = new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.Font, MaxAssets = 4,
                MaxOccurrences = 16, MaxMetadataNodes = 4096, MaxMetadataDepth = 16,
                MaxEncodedBytes = 262144, MaxDecodedBytes = 262144, MaxWork = 10000000,
                MaxAccountedStorageBytes = 16777216, Deadline = TimeSpan.FromSeconds(30) };
            var inventory = asynchronous ? await owner.GetPageAssetsAsync(0, options, token).ConfigureAwait(false)
                : owner.GetPageAssets(0, options, token);
            return inventory.Assets.Single(asset => asset.Kind == PdfAssetKind.Font &&
                asset.SourceObjectNumber == 5 && asset.SourceGeneration == 0);
        }
    }
}
