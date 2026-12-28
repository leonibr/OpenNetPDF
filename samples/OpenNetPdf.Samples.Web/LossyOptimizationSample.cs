namespace OpenNetPdf.Samples.Web;

// Fixed authored consumers. Construction, Save/Open and observations remain unexecuted.
internal static partial class LossyOptimizationSample
{
    internal const string Status = "Implemented — verification deferred";
    internal const string CopiedStatus = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["gray-grid", "rgb-grid", "nondivisible", "tall-bound", "single-axis",
        "jpeg-gray", "jpeg-rgb", "jpeg-no-gain", "png-rgb", "png-alpha", "decode-hold", "calgray-hold",
        "optional-hold", "tagged-hold", "shared-placement", "combined-dedup", "within-bounds",
        "copied-raw", "copied-asciihex", "copied-ascii85", "copied-runlength", "copied-lzw", "copied-flate",
        "copied-lzw-predictor", "copied-flate-predictor", "copied-jpeg", "copied-jpeg-hex", "copied-jpeg-flate",
        "copied-shared-scopes", "copied-mask-and-paint", "copied-optional-hold", "copied-unknown-null",
        "copied-jpx-hold", "copied-inline", "copied-all-options", "copied-protected", "copied-calgray-hold", "copied-decode-hold"];
    internal static readonly string[] Controls = ["objects-cap", "edges-cap", "decoded-cap", "encoded-cap", "stream-cap",
        "storage-cap", "work-cap", "diagnostics-cap", "output-cap", "row-cap", "deadline-cap", "pre-cancel",
        "destination-open", "destination-close", "destination-dispose", "invalid-bounds", "consent-required", "restricted-output",
        "copied-decoded-cap", "copied-encoded-cap", "copied-stream-cap", "copied-edges-cap", "copied-storage-cap",
        "copied-work-cap", "copied-diagnostics-cap", "copied-output-cap", "copied-pre-cancel",
        "copied-destination-open", "copied-destination-close", "copied-inline-unused"];
    private const int OutputLimit = 1048576, SourceLimit = 65536;
    internal sealed class Result(byte[][] buffers, int[] lengths, object description) : IDisposable
    {
        private byte[][]? owned = buffers;
        internal object Description { get; } = description;
        internal ReadOnlyMemory<byte> Bytes(string variant) {
            int index = variant switch { "baseline" => 0, "first" => 1, "second" => 2, "restored" => 3,
                _ => throw new ArgumentOutOfRangeException(nameof(variant)) };
            return (owned ?? throw new ObjectDisposedException(nameof(Result)))[index].AsMemory(0, lengths[index]);
        }
        public void Dispose() { if (owned is { } value) { owned = null; foreach (var bytes in value) Array.Clear(bytes); } }
    }
    private static PdfDocumentBuilder Builder(string? control = null) => PdfDocumentBuilder.Create(new() {
        MaxPages = 4, MaxImages = 8, MaxFonts = 2, MaxIndirectObjects = 2048,
        MaxContentCommandsPerPage = 8192, MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 33554432,
        MaxImageDimension = 128, MaxImagePixels = 16384, MaxImageRowBytes = control == "row-cap" ? 32 : 1024,
        MaxImageDecodedBytes = 65536, MaxImageEncodedBytes = SourceLimit, MaxImageCodecScratchBytes = 16777216,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000,
        Deadline = TimeSpan.FromSeconds(60)
    });
    private static PdfOpenOptions OpenOptions(bool encrypted = false, ReadOnlyMemory<char>? password = null) => new() {
        LeaveOpen = false, MaxPages = 4, MaxInputBytes = OutputLimit, MaxIndirectObjects = 2048,
        Password = password ?? (encrypted ? "sample-user".AsMemory() : (ReadOnlyMemory<char>?)null),
        MaxContentOperatorsPerPage = 8192, MaxContentBytesPerStream = OutputLimit,
        MaxImageDimension = 128, MaxImagePixels = 16384, MaxImageRowBytes = 1024,
        MaxImageDecodedBytes = 65536, MaxImageEncodedBytes = SourceLimit,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 300000000,
        MaxLifetimeWork = 1000000000, Deadline = TimeSpan.FromSeconds(60)
    };
    private static PdfSaveOptions Options(bool optimized, string recipe, string? control = null, ReadOnlyMemory<char>? password = null) => new() {
        LeaveOpen = control == "destination-open", MaxOutputBytes = control == "output-cap" ? 16 : OutputLimit,
        Deadline = control == "deadline-cap" ? TimeSpan.FromTicks(1) : TimeSpan.FromSeconds(60),
        CleartextOutput = control == "consent-required" || password is not null ? PdfCleartextOutputPolicy.RefuseEncryptedOrigin
            : PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin,
        Encryption = password is null ? null : new() { UserPassword = password, Limits = new() {
            MaxEncryptedValues = 4096, MaxEncryptedStringBytes = 65536, MaxEncryptedStreamBytes = OutputLimit,
            MaxEncryptedBytes = 4194304, MaxRandomBytes = 65536, MaxEncryptionAccountedStorageBytes = 16777216,
            MaxEncryptionWork = 200000000 } },
        LossyImages = !optimized ? null : new() {
            MaxPixelWidth = control == "invalid-bounds" ? 0 : recipe.StartsWith("png-", StringComparison.Ordinal) ? 1 : recipe == "within-bounds" ? 128 : recipe == "jpeg-no-gain" ? 63 : recipe == "single-axis" ? 128 : 8,
            MaxPixelHeight = recipe.StartsWith("png-", StringComparison.Ordinal) ? 1 : recipe == "within-bounds" ? 128 : recipe == "jpeg-no-gain" ? 63 : recipe == "tall-bound" ? 5 : 8,
            Limits = new() {
                MaxOptimizationObjects = control == "objects-cap" ? 1 : 4096,
                MaxOptimizationEdges = control == "edges-cap" ? 1 : 16384,
                MaxOptimizationDepth = 64, MaxOptimizationComparedBytes = 16777216,
                MaxOptimizationDecodedBytes = control == "decoded-cap" ? 1 : 16777216,
                MaxOptimizationEncodedBytes = control == "encoded-cap" ? 1 : 16777216,
                MaxOptimizationStreamBytes = control == "stream-cap" ? 1 : 4194304,
                MaxOptimizationAccountedStorageBytes = control == "storage-cap" ? 512 : 33554432,
                MaxOptimizationWork = control == "work-cap" ? 1 : 50000000,
                MaxOptimizationDiagnostics = control == "diagnostics-cap" ? 1 : 64
            }
        },
        Optimization = optimized && (recipe is "combined-dedup" or "copied-all-options" or "copied-protected" or "copied-inline-unused")
            ? new() { DeduplicateResources = true,
                RemoveUnusedResources = recipe is "copied-all-options" or "copied-protected" or "copied-inline-unused",
                RecompressStreams = recipe is "copied-all-options" or "copied-protected" } : null
    };
    private static Task<PdfSaveReport> Save(PdfDocumentBuilder builder, Destination destination, PdfSaveOptions options,
        bool asynchronous, CancellationToken token) => asynchronous ? builder.SaveAsync(destination, options, token)
            : Task.FromResult(builder.Save(destination, options, token));
    private static object Images(PdfDocumentBuilder builder, int pages, CancellationToken token) =>
        Enumerable.Range(0, pages).Select(page => new { page, images = builder.GetPageContent(page, token).Elements
            .Where(item => item.Kind == PdfContentElementKind.Image)
            .Select(item => new { item.Index, item.PixelWidth, item.PixelHeight }).ToArray() }).ToArray();
    private static object? LossyFacts(PdfLossyImageOptimizationReport? report) => report is null ? null : new {
        report.MaxPixelWidth, report.MaxPixelHeight, report.ImagesConsidered, report.ImagesChanged,
        report.BaselineEncodedStreamBytes, report.OutputEncodedStreamBytes,
        entries = report.Entries.Select(entry => new { entry.ImageIndex, reason = entry.Reason.ToString(),
            entry.OriginalPixelWidth, entry.OriginalPixelHeight, entry.OutputPixelWidth, entry.OutputPixelHeight,
            entry.OriginalEncodedBytes, entry.OutputEncodedBytes }).ToArray()
    };
    private static async Task<object> Reopen(byte[] bytes, int length, bool asynchronous, CancellationToken token,
        ReadOnlyMemory<char>? password = null, bool skipImageInventory = false)
    {
        var input = new Input(bytes.AsMemory(0, length), asynchronous); PdfDocument? document = null;
        Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(password: password), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(password: password), token);
            int pages = document.PageCount;
            using var inspection = Builder();
            var selected = Enumerable.Range(0, pages).ToArray();
            var options = new PdfImportOptions { MaxPagesPerImport = 4, MaxClosureObjects = 2048,
                MaxCopiedBytes = OutputLimit, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await inspection.ImportPagesAsync(document, selected, options, token).ConfigureAwait(false);
            else inspection.ImportPages(document, selected, options, token);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { pages, images = skipImageInventory ? null : Images(inspection, pages, token),
                semanticFacts = SemanticFacts(inspection, pages, token), input.Closed, input.AsyncReads, input.AsyncDisposed,
                inventoryProfile = skipImageInventory ? "This journey preserves inline or extra image dictionary data beyond the content inventory profile. Actual Open/import and detached annotation/structure/optional-content facts remain consumers; no image inventory is invented." : null,
                interpretation = "Actual public content facts from a new import of this saved output after its source closes; no rendering or pixel fidelity score." };
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (document is not null) {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            } }
            finally { await input.Close().ConfigureAwait(false); }
        }
    }
    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        char[]? credential = recipe == "copied-protected" ? "lossy-teaching-user".ToCharArray() : null;
        ReadOnlyMemory<char>? password = credential is null ? null : credential.AsMemory();
        bool skipImageInventory = recipe is "copied-inline" or "copied-unknown-null";
        var outputs = Enumerable.Range(0, 4).Select(_ => new Destination(asynchronous)).ToArray();
        try {
            var reports = new PdfSaveReport[4]; object before, after, sources, liveDimensionsBefore, liveDimensionsAfter;
            using (var builder = Builder()) {
                var setup = await Populate(builder, recipe, asynchronous, token).ConfigureAwait(false); sources = setup.Sources;
                before = skipImageInventory ? SemanticFacts(builder, setup.Pages, token) : Images(builder, setup.Pages, token);
                liveDimensionsBefore = builder.GetImageInfo(setup.Image, token);
                reports[0] = await Save(builder, outputs[0], Options(false, recipe, password: password), asynchronous, token).ConfigureAwait(false);
                reports[1] = await Save(builder, outputs[1], Options(true, recipe, password: password), asynchronous, token).ConfigureAwait(false);
                // Same graph for both optimized saves: their actual sizes can be compared directly.
                reports[2] = await Save(builder, outputs[2], Options(true, recipe, password: password), asynchronous, token).ConfigureAwait(false);
                reports[3] = await Save(builder, outputs[3], Options(false, recipe, password: password), asynchronous, token).ConfigureAwait(false);
                liveDimensionsAfter = builder.GetImageInfo(setup.Image, token);
                setup.Reuse?.Invoke(); // Old handle remains usable after all four saves.
                after = skipImageInventory ? SemanticFacts(builder, setup.Pages, token) : Images(builder, setup.Pages, token);
            }
            var reopened = new object[4];
            for (int i = 0; i < 4; i++) reopened[i] = await Reopen(outputs[i].Buffer, outputs[i].Count, asynchronous, token, password, skipImageInventory).ConfigureAwait(false);
            var description = new { status = recipe.StartsWith("copied-", StringComparison.Ordinal) ? CopiedStatus : Status,
                recipe, asynchronous, protectedOutput = password is not null, sources, before, after, liveDimensionsBefore, liveDimensionsAfter,
                originalHandleReused = recipe != "tagged-hold", reports, lossyFacts = reports.Select(report => LossyFacts(report.LossyImages)).ToArray(), reopened,
                outputOrder = new[] { "baseline", "first-optimized", "second-optimized", "restored-unoptimized" },
                fileBytes = outputs.Select(output => output.Count).ToArray(),
                destinations = outputs.Select(output => new { output.Closed, output.AsyncDisposed, output.AsyncWrites }).ToArray(),
                quality = "Explicit lossy integer-partition box averaging in native samples, nearest integer with halves upward. Pixel bounds are per shared image, not DPI. Reduced samples use Flate; JPEG input is not JPEG re-encoded. No fidelity, visual equivalence, CPU or memory measurement is asserted.",
                size = "Only strictly smaller complete image stream bodies replace originals. Report stream totals exclude dictionaries/xref/other syntax; fileBytes are actual whole-output lengths. NotSmaller and held profiles preserve originals. Default/restored saves have no lossy request." };
            return new(outputs.Select(output => output.Take()).ToArray(), outputs.Select(output => output.Count).ToArray(), description);
        }
        finally {
            try { foreach (var output in outputs) { try { await output.Close().ConfigureAwait(false); } finally { output.Clear(); } } }
            finally { if (credential is not null) Array.Clear(credential); }
        }
    }
}
