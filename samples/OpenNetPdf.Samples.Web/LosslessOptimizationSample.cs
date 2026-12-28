namespace OpenNetPdf.Samples.Web;

// Fixed consumers only. Source construction and all library execution remain unrun.
internal static partial class LosslessOptimizationSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["jpeg-equal", "png-alpha-equal", "font-full-equal", "font-subset-equal",
        "copied-rgb-equal", "decode-unequal", "mask-decode-unequal", "palette-equal", "icc-equal", "copied-font-equal",
        "encoding-unequal", "tagged-image", "optional-image", "annotation-artwork", "pattern-artwork", "encrypted-consent",
        "unused-layer", "unused-combined", "unused-hidden-image", "unused-hidden-form", "unused-hidden-pattern", "unused-mask",
        "unused-ap-states", "unused-ap-hidden", "unused-ap-nested", "unused-default-colors", "unused-form-dr",
        "unused-nested-pattern", "unused-pattern-mask", "unused-old-handle",
        "recompress-raw", "recompress-asciihex", "recompress-ascii85", "recompress-runlength", "recompress-lzw",
        "recompress-lzw-predictor", "recompress-flate-predictor", "recompress-no-gain", "recompress-jpeg-wrapper",
        "recompress-jpx-wrapper", "recompress-fax-wrapper", "recompress-jbig2-wrapper", "recompress-terminal-unchanged",
        "recompress-all-options", "recompress-census"];
    internal static readonly string[] Controls = ["objects-cap", "compared-cap", "work-cap", "storage-cap", "output-cap", "pre-cancel",
        "unused-inline", "recompress-decoded-cap", "destination-open", "destination-close", "consent-required", "restricted-output",
        "unused-opaque", "unused-decoded-cap", "unused-stream-cap", "unused-edges-cap", "recompress-encoded-cap", "recompress-stream-cap"];
    private const int OutputLimit = 1048576, SourceLimit = 1048576;
    internal sealed class Result(byte[][] bytes, int[] lengths, object description) : IDisposable
    {
        private byte[][]? owned = bytes;
        internal object Description { get; } = description;
        internal ReadOnlyMemory<byte> Bytes(string variant) => (owned ?? throw new ObjectDisposedException(nameof(Result)))[variant == "baseline" ? 0 : variant == "first" ? 1 : 2]
            .AsMemory(0, lengths[variant == "baseline" ? 0 : variant == "first" ? 1 : 2]);
        public void Dispose() { if (owned is { } value) { owned = null; foreach (var item in value) Array.Clear(item); } }
    }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new() {
        MaxPages = 6, MaxFonts = 8, MaxImages = 8, MaxIndirectObjects = 1024,
        MaxContentCommandsPerPage = 8192, MaxContentBytesPerStream = SourceLimit, MaxLifetimeContentBytes = 16777216,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000,
        Deadline = TimeSpan.FromSeconds(60)
    });
    private static PdfOpenOptions OpenOptions(bool encrypted = false) => new() {
        LeaveOpen = false, MaxPages = 6, MaxInputBytes = OutputLimit, MaxIndirectObjects = 2048,
        Password = encrypted ? "sample-user".AsMemory() : (ReadOnlyMemory<char>?)null,
        MaxContentOperatorsPerPage = 8192, MaxContentBytesPerStream = SourceLimit,
        MaxTokenBytes = 65536, MaxCollectionEntries = 65536, MaxReferenceTraversalDepth = 64,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 300000000, MaxLifetimeWork = 1000000000,
        Deadline = TimeSpan.FromSeconds(60)
    };
    private static PdfSaveOptions Options(bool optimized, string? control = null,bool removeUnused=false,bool deduplicate=true,bool recompress=false) => new() {
        LeaveOpen = control == "destination-open", MaxOutputBytes = control == "output-cap" ? 16 : OutputLimit,
        Deadline = TimeSpan.FromSeconds(60), CleartextOutput = PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin,
        Optimization = !optimized ? null : new() {
            DeduplicateResources = deduplicate, RemoveUnusedResources = removeUnused||control?.StartsWith("unused-",StringComparison.Ordinal)==true,
            RecompressStreams = recompress||control?.StartsWith("recompress-",StringComparison.Ordinal)==true,
            Limits = new() {
                MaxOptimizationObjects = control == "objects-cap" ? 1 : 4096, MaxOptimizationEdges = control=="unused-edges-cap"?1:16384,
                MaxOptimizationDepth = 64, MaxOptimizationComparedBytes = control == "compared-cap" ? 1 : 16777216,
                MaxOptimizationDecodedBytes = control is "unused-decoded-cap" or "recompress-decoded-cap"?1:16777216,
                MaxOptimizationEncodedBytes = control=="recompress-encoded-cap"?1:16777216,
                MaxOptimizationStreamBytes = control is "unused-stream-cap" or "recompress-stream-cap"?1:4194304,
                MaxOptimizationAccountedStorageBytes = control == "storage-cap" ? 512 : 33554432,
                MaxOptimizationWork = control == "work-cap" ? 1 : 50000000, MaxOptimizationDiagnostics = 64
            }
        }
    };
    private static Task<PdfSaveReport> Save(PdfDocumentBuilder builder, Destination destination, PdfSaveOptions options, bool asynchronous, CancellationToken token)
        => asynchronous ? builder.SaveAsync(destination, options, token) : Task.FromResult(builder.Save(destination, options, token));
    private static object[] Snapshot(PdfDocumentBuilder builder, int pages, CancellationToken token) => Enumerable.Range(0, pages).Select(page => (object)new {
        page, content = builder.GetPageContent(page, token).Elements.Select(item => new { item.Index, kind = item.Kind.ToString(), item.Operator,
            item.PixelWidth, item.PixelHeight }).ToArray(),
        annotations = builder.GetAnnotations(page, token).Items.Select(item => new { item.Index, kind = item.GetType().Name, item.Name, item.Appearance }).ToArray()
    }).ToArray();
    private static async Task Close(PdfDocument document, bool asynchronous, Exception? primary)
    {
        try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
        catch (Exception cleanup) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = cleanup.GetType().Name; }
    }
    private static async Task<object> Reopen(byte[] bytes, int length, bool asynchronous, CancellationToken token)
    {
        var input = new Input(bytes.AsMemory(0, length), asynchronous);
        PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);
            int pages = document.PageCount; var counts = new int[pages];
            for (int page = 0; page < pages; page++) counts[page] = (asynchronous ? await document.GetAnnotationsAsync(page, token).ConfigureAwait(false) : document.GetAnnotations(page, token)).Items.Count;
            var structure = StructureFoundationSample.Project(asynchronous ? await document.GetStructureAsync(token).ConfigureAwait(false) : document.GetStructure(token));
            var optionalContent = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false) : document.GetOptionalContent(token);
            var form=FormInventorySample.Project(asynchronous?await document.GetFormAsync(token).ConfigureAwait(false):document.GetForm(token));
            await Close(document, asynchronous, null).ConfigureAwait(false); document = null;
            return new { pages, annotationCounts = counts, structure, optionalContent,form, sourceClosed = input.Closed, input.AsyncReads, input.AsyncDisposed };
        }
        catch (Exception error) { primary = error; throw; }
        finally { if (document is not null) await Close(document, asynchronous, primary).ConfigureAwait(false); await input.Close(asynchronous).ConfigureAwait(false); }
    }
    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        bool recompress=recipe.StartsWith("recompress-",StringComparison.Ordinal);
        bool removeUnused=recipe.StartsWith("unused-",StringComparison.Ordinal)||recipe=="recompress-all-options";
        bool deduplicate=(!removeUnused&&!recompress)||recipe is "unused-combined" or "unused-old-handle" or "recompress-all-options";
        bool restored=removeUnused||recompress;
        var outputs = Enumerable.Range(0,restored?4:3).Select(_=>new Destination(asynchronous)).ToArray();
        try {
            object before, after, semanticBefore, semanticAfter; Setup setup; var reports = new PdfSaveReport[outputs.Length];
            using (var builder = Builder()) {
                setup = await Populate(builder, recipe, asynchronous, token).ConfigureAwait(false);
                before = Snapshot(builder, setup.Pages, token);
                semanticBefore = new { structure = StructureFoundationSample.Project(builder.GetStructure(token)), optionalContent = builder.GetOptionalContent(token),
                    form=FormInventorySample.Project(builder.GetForm(token)) };
                reports[0] = await Save(builder, outputs[0], Options(false), asynchronous, token).ConfigureAwait(false);
                reports[1] = await Save(builder, outputs[1], Options(true,removeUnused:removeUnused,deduplicate:deduplicate,recompress:recompress), asynchronous, token).ConfigureAwait(false);
                setup.Reuse?.Invoke(); // Original registered handle, after an aliased save. No new registration.
                after = Snapshot(builder, setup.Pages, token);
                semanticAfter = new { structure = StructureFoundationSample.Project(builder.GetStructure(token)), optionalContent = builder.GetOptionalContent(token),
                    form=FormInventorySample.Project(builder.GetForm(token)) };
                reports[2] = await Save(builder, outputs[2], Options(true,removeUnused:removeUnused,deduplicate:deduplicate,recompress:recompress), asynchronous, token).ConfigureAwait(false);
                if(restored)reports[3]=await Save(builder,outputs[3],Options(false),asynchronous,token).ConfigureAwait(false);
            }
            var reopened = new object[outputs.Length];
            for (int i = 0; i < outputs.Length; i++) reopened[i] = await Reopen(outputs[i].Buffer, outputs[i].Count, asynchronous, token).ConfigureAwait(false);
            var description = new { status = recompress?RecompressionStatus:Status, recipe, asynchronous, setup.Sources, originalHandleReused = setup.Reuse is not null,
                before, after, semanticBefore, semanticAfter, reports, reopened,removeUnused,deduplicate,recompress,
                outputOrder=restored?new[]{"baseline","first-optimized","second-optimized","restored-unoptimized"}:new[]{"baseline","first-optimized","second-optimized"},
                outputBytes = outputs.Select(item => item.Count).ToArray(),
                destinations = outputs.Select(item => new { item.Closed, item.AsyncWrites, item.AsyncDisposed }).ToArray(),
                interpretation = "Object totals are actual in-use objects, not trailer Size. Optimized saves report a complete census of physical encoded stream payloads under the selected output profile; dictionaries, xrefs and other PDF syntax are excluded. No whole-file shrinkage, fidelity or speed result is asserted.",
                lifetime = "Save-local aliases/projections do not invalidate registered handles or mutate snapshots. Removal journeys also make an actual final unoptimized save after both optimized saves; its report and reopen facts expose restoration without asserting unrun equivalence. Buffer clearing and reachability pruning are not secure erasure." };
            // Transfer only detached bytes and reports; never retain a builder, source, or resource handle.
            return new(outputs.Select(item => item.Take()).ToArray(), outputs.Select(item => item.Count).ToArray(), description);
        }
        finally { foreach (var output in outputs) { await output.Close(asynchronous).ConfigureAwait(false); output.Clear(); } }
    }
}
