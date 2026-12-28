namespace OpenNetPdf.Samples.Web;

// Actual bounded API consumers, authored without construction or check execution.
internal static partial class LinearizationSample
{
    internal const string Status = "Implemented — verification deferred";
    internal const string CatalogStatus = "Implemented — verification deferred";
    internal const string CompositionStatus = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["blank", "paths", "text", "image", "mixed-info", "shared-resources",
        "native-content-array", "native-shared-only", "reordered-pages", "repeated-pages", "external-scratch", "seekable-output",
        "catalog-authored-resources", "catalog-authored-form", "catalog-navigation", "catalog-optional", "catalog-structure",
        "catalog-attachments", "catalog-portfolio", "catalog-icc-metadata", "catalog-native-ap", "catalog-native-hidden-ap",
        "catalog-native-form", "catalog-native-attributes", "catalog-native-objr", "catalog-form-domains", "catalog-ap-domains",
        "catalog-ap-states", "catalog-reordered", "catalog-repeated", "catalog-native-pattern", "catalog-native-color", "catalog-native-metadata",
        .. CreateProtectedRecipes()];
    internal static readonly string[] Controls = ["pages-cap", "objects-cap", "references-cap", "depth-cap", "shared-cap",
        "hints-cap", "scratch-cap", "storage-cap", "work-cap", "output-cap", "pre-cancel", "invalid-limit", "null-limits",
        "async-factory-required", "factory-failure", "nonempty-scratch", "nonseekable-scratch", "unreadable-scratch",
        "unwritable-scratch", "zero-grant", "scratch-read-failure", "scratch-write-failure", "scratch-seek-failure",
        "scratch-flush-failure", "scratch-dispose-failure", "scratch-primary-cleanup", "scratch-cancel", "destination-open", "destination-close",
        "destination-dispose", "destination-prefix", "annotations-profile", "optional-profile", "optimization-profile",
        "lossy-profile", "encryption-profile", "catalog-hints-cap", "catalog-scratch-cap", "catalog-pre-cancel", "catalog-external-scratch", .. CreateCompositionControls()];
    private const int OutputLimit = 1048576, SourceLimit = 65536, CatalogSourceLimit = OutputLimit;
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
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new() {
        MaxPages = 6, MaxImages = 8, MaxFonts = 4, MaxIndirectObjects = 4096,
        MaxContentCommandsPerPage = 8192, MaxContentBytesPerStream = OutputLimit, MaxLifetimeContentBytes = 33554432,
        MaxImageDimension = 128, MaxImagePixels = 16384, MaxImageRowBytes = 1024, MaxImageDecodedBytes = 65536,
        MaxImageEncodedBytes = SourceLimit, MaxAccountedStorageBytes = 134217728,
        MaxStructureElements = 256, MaxStructureNodes = 65536, MaxStructureDepth = 32,
        MaxStructureContentItems = 1024, MaxStructureTextBytes = 262144, MaxStructureParentTreeEntries = 2048,
        MaxAnnotationsPerPage = 128, MaxAnnotationNodes = 65536, MaxAnnotationAppearanceBytes = OutputLimit,
        MaxFormFields = 64, MaxFormWidgets = 128, MaxFormNodes = 32768, MaxFormAppearanceBytes = OutputLimit,
        MaxAttachments = 8, MaxAttachmentEncodedBytes = 65536, MaxAttachmentDecodedBytes = 65536,
        MaxAttachmentAggregateEncodedBytes = 262144, MaxAttachmentAggregateBytes = 262144, MaxLifetimeAttachmentDecodedBytes = 1048576,
        MaxXmpBytes = 16384, MaxXmpCharacters = 16384, MaxXmpNodes = 2048, MaxXmpAttributes = 256,
        MaxPatterns = 32, MaxShadings = 32, MaxFunctions = 64, MaxFunctionSamples = 4096,
        MaxPatternDataBytes = 262144, MaxMeshRecords = 128, MaxIccProfiles = 8, MaxIccProfileBytes = 8192,
        MaxIccTags = 64, MaxIccCurveSamples = 4096, MaxIccTableEntries = 16384,
        MaxWorkPerOperation = 300000000, MaxLifetimeWork = 2000000000, Deadline = TimeSpan.FromSeconds(60)
    });
    private static PdfOpenOptions OpenOptions(ReadOnlyMemory<char>? password = null) => new() {
        Password = password, MaxDecryptedBytesPerOperation = 67108864, MaxLifetimeDecryptedBytes = 268435456,
        LeaveOpen = false, MaxPages = 6, MaxInputBytes = OutputLimit, MaxIndirectObjects = 4096,
        MaxContentOperatorsPerPage = 8192, MaxContentBytesPerStream = OutputLimit,
        MaxImageDimension = 128, MaxImagePixels = 16384, MaxImageRowBytes = 1024,
        MaxImageDecodedBytes = 65536, MaxImageEncodedBytes = SourceLimit,
        MaxStructureElements = 256, MaxStructureNodes = 65536, MaxStructureDepth = 32,
        MaxStructureContentItems = 1024, MaxStructureTextBytes = 262144, MaxStructureParentTreeEntries = 2048,
        MaxAnnotationsPerPage = 128, MaxAnnotationNodes = 65536, MaxAnnotationAppearanceBytes = OutputLimit,
        MaxFormFields = 64, MaxFormWidgets = 128, MaxFormNodes = 32768, MaxFormAppearanceBytes = OutputLimit,
        MaxAttachments = 8, MaxAttachmentEncodedBytes = 65536, MaxAttachmentDecodedBytes = 65536,
        MaxAttachmentAggregateEncodedBytes = 262144, MaxAttachmentAggregateBytes = 262144, MaxLifetimeAttachmentDecodedBytes = 1048576,
        MaxXmpBytes = 16384, MaxXmpCharacters = 16384, MaxXmpNodes = 2048, MaxXmpAttributes = 256,
        MaxPatterns = 32, MaxShadings = 32, MaxFunctions = 64, MaxFunctionSamples = 4096,
        MaxPatternDataBytes = 262144, MaxMeshRecords = 128, MaxIccProfiles = 8, MaxIccProfileBytes = 8192,
        MaxIccTags = 64, MaxIccCurveSamples = 4096, MaxIccTableEntries = 16384,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 300000000,
        MaxLifetimeWork = 1000000000, Deadline = TimeSpan.FromSeconds(60)
    };
    private static PdfSaveOptions Options(bool linearized, bool asynchronous, ScratchFactory? scratch = null, string? control = null,
        ReadOnlyMemory<char>? password = null, int transforms = 0, bool knownOwner = false, PdfSecurityPermissions? permissions = null) => new() {
        LeaveOpen = control == "destination-open",
        CleartextOutput = PdfCleartextOutputPolicy.RefuseEncryptedOrigin, MaxOutputBytes = control == "output-cap" ? 16 : OutputLimit,
        Deadline = TimeSpan.FromSeconds(60),
        Linearization = !linearized ? null : new() {
            ScratchFactory = control == "async-factory-required" ? new SyncOnlyFactory(scratch!) : asynchronous ? null : scratch,
            AsyncScratchFactory = asynchronous && control != "async-factory-required" ? scratch : null,
            Limits = control == "null-limits" ? null! : new() {
                MaxLinearizationPages = control == "pages-cap" ? 1 : 6,
                MaxLinearizationObjects = control == "objects-cap" ? 1 : 4096,
                MaxLinearizationReferences = control == "references-cap" ? 1 : 32768,
                MaxLinearizationDepth = control == "depth-cap" ? 1 : 64,
                MaxLinearizationSharedReferences = control == "shared-cap" ? 1 : 32768,
                MaxLinearizationHintBytes = control == "hints-cap" ? 1 : 65536,
                MaxLinearizationScratchBytes = control == "scratch-cap" ? 1 : OutputLimit,
                MaxLinearizationAccountedStorageBytes = control == "storage-cap" ? 1 : 33554432,
                MaxLinearizationWork = control == "invalid-limit" ? 0 : control == "work-cap" ? 1 : 100000000
            }
        },
        Optimization = control == "optimization-profile" || linearized && (transforms & 7) != 0 ? new() {
            DeduplicateResources = control == "optimization-profile" || (transforms & 1) != 0,
            RemoveUnusedResources = (transforms & 2) != 0, RecompressStreams = (transforms & 4) != 0,
            Limits = CompositionLimits(control) } : null,
        LossyImages = control == "lossy-profile" || linearized && (transforms & 8) != 0
            ? new() { MaxPixelWidth = 8, MaxPixelHeight = 8, Limits = CompositionLimits(control) } : null,
        Encryption = password is null ? control == "encryption-profile" ? new() { UserPassword = "linearization-teaching-user".AsMemory() } : null
            : new() { UserPassword = password, OwnerPassword = knownOwner ? "linearization-teaching-owner".AsMemory() : null,
                Permissions = permissions, Limits = new() { MaxEncryptedValues = 16384, MaxEncryptedStringBytes = 262144,
                    MaxEncryptedStreamBytes = OutputLimit, MaxEncryptedBytes = control == "encrypted-bytes-cap" ? 1 : 4194304,
                    MaxRandomBytes = 262144, MaxEncryptionAccountedStorageBytes = 16777216, MaxEncryptionWork = 200000000 } }
    };
    private static Task<PdfSaveReport> Save(PdfDocumentBuilder builder, Destination output, PdfSaveOptions options,
        bool asynchronous, CancellationToken token) => asynchronous ? builder.SaveAsync(output, options, token)
            : Task.FromResult(builder.Save(output, options, token));
    private static object Snapshot(PdfDocumentBuilder builder, int pages, CancellationToken token) =>
        Enumerable.Range(0, pages).Select(page => new { page, content = builder.GetPageContent(page, token).Elements
            .Select(item => new { item.Index, kind = item.Kind.ToString(), item.Text, item.PixelWidth, item.PixelHeight }).ToArray() }).ToArray();
    private static async Task<object> Reopen(byte[] bytes, int length, bool asynchronous, CancellationToken token, ReadOnlyMemory<char>? password = null)
    {
        var input = new Input(bytes.AsMemory(0, length), asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(password), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(password), token);
            int pages = document.PageCount;
            var security = asynchronous ? await document.GetSecurityInfoAsync(token).ConfigureAwait(false) : document.GetSecurityInfo(token);
            var catalog = await ReadCatalog(document, asynchronous, token).ConfigureAwait(false);
            using var inspection = Builder();
            var options = new PdfImportOptions { MaxPagesPerImport = 6, MaxClosureObjects = 4096,
                MaxCopiedBytes = OutputLimit, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            var selected = Enumerable.Range(0, pages).ToArray();
            var navigation = new PdfNavigationImportOptions { DestinationNamePrefix = "reopened/" };
            if (asynchronous) await inspection.ImportPagesWithNavigationAsync(document, selected, navigation, options, token).ConfigureAwait(false);
            else inspection.ImportPagesWithNavigation(document, selected, navigation, options, token);
            var catalogTransfer = await TransferDocumentCatalog(inspection, document, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { pages, security, authorization = inspection.GetAuthorizationInfo(token), content = Snapshot(inspection, pages, token), catalog,
                importedCatalog = BuilderCatalog(inspection, pages, token), catalogTransfer, input.Closed, input.AsyncReads, input.AsyncDisposed,
                interpretation = "Ordinary public Open/import/content facts after source closure; no hint validation, progressive fetch, HTTP range or rendering claim." };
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
        if (recipe.StartsWith("protected-", StringComparison.Ordinal)) return await RunComposition(recipe, asynchronous, token).ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        var outputs = Enumerable.Range(0, 4).Select(_ => new Destination(asynchronous, seekable: recipe == "seekable-output")).ToArray();
        var scratch = recipe == "external-scratch" ? new ScratchFactory() : null;
        try {
            var reports = new PdfSaveReport[4]; object before, after, sources, catalogBefore, catalogAfter;
            using (var builder = Builder()) {
                var setup = await Populate(builder, recipe, asynchronous, token).ConfigureAwait(false); sources = setup.Sources;
                before = Snapshot(builder, setup.Pages, token);
                catalogBefore = BuilderCatalog(builder, setup.Pages, token);
                reports[0] = await Save(builder, outputs[0], Options(false, asynchronous), asynchronous, token).ConfigureAwait(false);
                reports[1] = await Save(builder, outputs[1], Options(true, asynchronous, scratch), asynchronous, token).ConfigureAwait(false);
                reports[2] = await Save(builder, outputs[2], Options(true, asynchronous, scratch), asynchronous, token).ConfigureAwait(false);
                reports[3] = await Save(builder, outputs[3], Options(false, asynchronous), asynchronous, token).ConfigureAwait(false);
                setup.Reuse?.Invoke(); after = Snapshot(builder, setup.Pages, token);
                catalogAfter = BuilderCatalog(builder, setup.Pages, token);
            }
            var reopened = new object[4];
            for (int i = 0; i < 4; i++) reopened[i] = await Reopen(outputs[i].Buffer, outputs[i].Count, asynchronous, token).ConfigureAwait(false);
            return new(outputs.Select(output => output.Take()).ToArray(), outputs.Select(output => output.Count).ToArray(),
                new { status = recipe.StartsWith("catalog-", StringComparison.Ordinal) ? CatalogStatus : Status, recipe, asynchronous, sources, before, after,
                    catalogBefore, catalogAfter, originalHandleReused = recipe is "text" or "image" or "mixed-info" or "shared-resources" or "catalog-authored-resources" or "catalog-authored-form" or "catalog-structure",
                    reports, reopened, outputOrder = new[] { "baseline", "first-linearized", "second-linearized", "restored-ordinary" },
                    fileBytes = outputs.Select(output => output.Count).ToArray(), scratch = scratch?.Facts(),
                    destinations = outputs.Select(output => new { output.Closed, output.AsyncWrites, output.AsyncDisposed, output.SeekCalls }).ToArray(),
                    qualification = "Detached actual layout/spool counters and ordinary reader observations. No independent hint/ordering/offset validation, range-read acceleration, progressive-viewer behavior, fidelity, CPU or memory result is claimed." });
        }
        finally {
            try { foreach (var output in outputs) { try { await output.Close().ConfigureAwait(false); } finally { output.Clear(); } } }
            finally { if (scratch is not null) await scratch.Close(asynchronous).ConfigureAwait(false); }
        }
    }
}
