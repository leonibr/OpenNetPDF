using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class AttachmentAssemblySample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["files", "portfolio"];
    internal static readonly string[] Controls = ["collision", "duplicate-names", "portfolio-existing", "portfolio-partial", "portfolio-absent", "prefix-control", "portfolio-unresolved-initial", "portfolio-activated-initial"];
    private const int PdfLimit = 1_048_576;
    internal sealed record Result(byte[] Pdf, object Description);
    private static MemoryStream Slab(int limit = PdfLimit)
    { var stream = new MemoryStream(new byte[limit], writable: true); stream.SetLength(0); return stream; }
    private static Stream Fixture(string name) => typeof(AttachmentAssemblySample).Assembly
        .GetManifestResourceStream($"sample-attachment/{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original assembly fixture is missing.");
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxIndirectObjects = 256, MaxAttachments = 32,
        MaxAttachmentEncodedBytes = 65_536, MaxAttachmentAggregateEncodedBytes = 262_144,
        MaxAttachmentDecodedBytes = 131_072, MaxAttachmentAggregateBytes = 262_144,
        MaxLifetimeAttachmentDecodedBytes = 1_048_576, MaxAttachmentCompressionRatio = 32,
        MaxAttachmentTextBytes = 32_768, MaxAttachmentTreeDepth = 8,
        MaxPortfolioFields = 16, MaxPortfolioValues = 128,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 30_000_000,
        MaxLifetimeWork = 150_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions Options() => new()
    {
        LeaveOpen = true, MaxInputBytes = PdfLimit, MaxPages = 8, MaxIndirectObjects = 256,
        MaxAttachments = 32, MaxAttachmentEncodedBytes = 65_536,
        MaxAttachmentAggregateEncodedBytes = 262_144, MaxAttachmentDecodedBytes = 131_072,
        MaxAttachmentAggregateBytes = 262_144, MaxLifetimeAttachmentDecodedBytes = 1_048_576,
        MaxAttachmentCompressionRatio = 32, MaxAttachmentTextBytes = 32_768,
        MaxAttachmentTreeDepth = 8, MaxPortfolioFields = 16, MaxPortfolioValues = 128,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 30_000_000,
        MaxLifetimeWork = 150_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token)
        => asynchronous ? await PdfDocument.OpenAsync(input, Options(), token).ConfigureAwait(false) : PdfDocument.Open(input, Options(), token);
    private static async Task Close(PdfDocument source, bool asynchronous)
    { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
    private static async Task<PdfAttachmentImportReport> Import(PdfDocumentBuilder target, PdfDocument source,
        IReadOnlyList<string> names, string prefix, bool collection, bool asynchronous, CancellationToken token)
    {
        var options = new PdfAttachmentImportOptions { NamePrefix = prefix, IncludePortfolio = collection };
        return asynchronous ? await target.ImportAttachmentsAsync(source, names, options, token).ConfigureAwait(false)
            : target.ImportAttachments(source, names, options, token);
    }
    private static async Task Add(PdfDocumentBuilder builder, string name, bool asynchronous, CancellationToken token)
    {
        using var data = new MemoryStream(Encoding.UTF8.GetBytes("Original local assembly member.\n"), writable: false);
        var options = new PdfAttachmentOptions { FileName = "local.txt", MediaType = "text/plain" };
        if (asynchronous) await builder.AddAttachmentAsync(name, data, options, token).ConfigureAwait(false);
        else builder.AddAttachment(name, data, options, token);
    }
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = PdfLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }
    private static async Task<object> Snapshot(byte[] pdf, string copyKey, bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(pdf, writable: false); using var bytes = Slab(8192);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        IReadOnlyList<PdfAttachmentInfo> inventory; PdfPortfolio? portfolio; PdfAttachmentCopyResult copied;
        try
        {
            inventory = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
            portfolio = asynchronous ? await document.GetPortfolioAsync(token).ConfigureAwait(false) : document.GetPortfolio(token);
            copied = asynchronous ? await document.CopyAttachmentToAsync(copyKey, bytes, token).ConfigureAwait(false)
                : document.CopyAttachmentTo(copyKey, bytes, token);
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose();
        return new { inventory, portfolio = PortfolioSample.View(portfolio), copied.BytesWritten,
            copiedFileBase64 = Convert.ToBase64String(bytes.ToArray()) };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var target = Builder(); target.AddPage(new PdfPageSize(200, 100));
        await Add(target, "local", asynchronous, token).ConfigureAwait(false);
        using var original = Fixture(recipe == "portfolio" ? "portfolio-scalar-sort" : "inventory-native");
        var source = await Open(original, asynchronous, token).ConfigureAwait(false);
        var prefix = recipe == "portfolio" ? "portfolio/" : "first/";
        string[] names = recipe == "portfolio" ? ["file"] : ["alias-a", "alias-b", "reserved", "unicode-資料"];
        PdfAttachmentImportReport imported; PdfAttachmentImportReport? repeated = null;
        IReadOnlyList<PdfAttachmentInfo> afterPageImport;
        try
        {
            var pageOptions = new PdfImportOptions { MaxPagesPerImport = 2, MaxCopiedBytes = 262_144,
                MaxClosureObjects = 128, MaxReferenceDepth = 16, Deadline = TimeSpan.FromSeconds(30) };
            if (asynchronous) await target.ImportPagesAsync(source, [0], pageOptions, token).ConfigureAwait(false);
            else target.ImportPages(source, [0], pageOptions, token);
            afterPageImport = target.GetAttachments(token);
            imported = await Import(target, source, names, prefix, recipe == "portfolio", asynchronous, token).ConfigureAwait(false);
            if (recipe == "files") repeated = await Import(target, source, names, "repeat/", false, asynchronous, token).ConfigureAwait(false);
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        original.Dispose();
        if (recipe == "files")
        {
            using var compressedInput = Fixture("extraction-flate");
            var compressed = await Open(compressedInput, asynchronous, token).ConfigureAwait(false);
            try { await Import(target, compressed, ["file"], "compressed/", false, asynchronous, token).ConfigureAwait(false); }
            finally { await Close(compressed, asynchronous).ConfigureAwait(false); }
        }
        var beforeEdits = target.GetAttachments(token);
        var collectionBeforeEdits = PortfolioSample.View(target.GetPortfolio(token));
        target.ReorderPages([1, 0], token); target.SetPageRotation(0, 90, token); target.RemovePage(1, token);
        if (recipe == "files") target.RemoveAttachment("first/alias-b", token);
        var afterEdits = target.GetAttachments(token);
        var copyKey = recipe == "portfolio" ? "portfolio/file" : "first/alias-a";
        using var ownedCopy = Slab(8192);
        var builderCopy = asynchronous ? await target.CopyAttachmentToAsync(copyKey, ownedCopy, token).ConfigureAwait(false)
            : target.CopyAttachmentTo(copyKey, ownedCopy, token);
        using var saved = Slab(); using var savedAgain = Slab();
        await Save(target, saved, asynchronous, token).ConfigureAwait(false);
        await Save(target, savedAgain, asynchronous, token).ConfigureAwait(false);
        var pdf = saved.ToArray(); var reopened = await Snapshot(pdf, copyKey, asynchronous, token).ConfigureAwait(false);
        using var revisionInput = new MemoryStream(pdf, writable: false); using var revision = Slab();
        var changes = new PdfRevisionChanges { ReplaceDocumentInfo = true,
            DocumentInfo = new PdfDocumentInfo { Title = "Info-only revision; attachments and Collection untouched" } };
        var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = PdfLimit,
            MaxChangedObjects = 64, MaxRevisions = 4, MaxAccountedStorageBytes = 16_777_216,
            MaxWorkPerOperation = 30_000_000, Deadline = TimeSpan.FromSeconds(30) };
        var revisionReport = asynchronous ? await PdfRevisionWriter.SaveAsync(revisionInput, revision, changes, Options(), revisionOptions, token).ConfigureAwait(false)
            : PdfRevisionWriter.Save(revisionInput, revision, changes, Options(), revisionOptions, token);
        var revised = await Snapshot(revision.ToArray(), copyKey, asynchronous, token).ConfigureAwait(false);
        target.Dispose();
        return new(pdf, new { status = Status, recipe, asynchronous, afterPageImport, imported, repeated,
            beforeEdits, collectionBeforeEdits, afterEdits, builderCopy.BytesWritten,
            builderFileBase64 = Convert.ToBase64String(ownedCopy.ToArray()), reopened,
            repeatedSaveBytes = savedAgain.Length, revisionReport, revised,
            declaredPolicy = new { literalPrefix = prefix, defaultCollectionImport = false,
                extraLocalMemberHasNoFabricatedValues = recipe == "portfolio", encodedPreservationRequiresDeferredByteOracles = true },
            limitation = "Reports are observations when invoked; no comparisons or checks ran. Page import and attachment import are separate. Original owners close before edits/save/copy. Native encoding, metadata and sharing have not been independently verified. Prefixes are literal identities, never paths. Removal is not secure erasure; original sources and older revisions may retain bytes." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var target = Builder(); target.AddPage(new PdfPageSize(200, 100));
        await Add(target, control == "collision" ? "copy/file" : "local", asynchronous, token).ConfigureAwait(false);
        if (control == "portfolio-existing") target.SetPortfolio(new(PdfPortfolioView.Details, null, [], [], []), token);
        using var partial = Slab();
        if (control == "portfolio-partial")
        {
            using var authored = Builder(); authored.AddPage(new PdfPageSize(200, 100));
            await Add(authored, "file", asynchronous, token).ConfigureAwait(false);
            await Add(authored, "other", asynchronous, token).ConfigureAwait(false);
            authored.SetPortfolio(new(PdfPortfolioView.Details, null, [], [], []), token);
            await Save(authored, partial, asynchronous, token).ConfigureAwait(false); partial.Position = 0;
        }
        using var fixedInput = Fixture(control switch
        {
            "portfolio-existing" => "portfolio-scalar-sort",
            "portfolio-unresolved-initial" => "assembly-initial-unresolved",
            "portfolio-activated-initial" => "assembly-initial-activation",
            _ => "extraction-flate"
        });
        var source = await Open(control == "portfolio-partial" ? partial : fixedInput, asynchronous, token).ConfigureAwait(false);
        var before = target.GetAttachments(token); var beforeCollection = PortfolioSample.View(target.GetPortfolio(token));
        try
        {
            try
            {
                string[] names = control == "duplicate-names" ? ["file", "file"] : ["file"];
                await Import(target, source, names, control == "prefix-control" ? "blocked\u0000" : "copy/",
                    control.StartsWith("portfolio-", StringComparison.Ordinal), asynchronous, token).ConfigureAwait(false);
            }
            catch (ArgumentException error) when (
                control is not ("portfolio-unresolved-initial" or "portfolio-activated-initial")
                && error.ParamName == (control is "duplicate-names" or "collision" ? "names" : "options"))
            {
                return new { status = Status, control, asynchronous, refused = true, error.ParamName,
                    before, after = target.GetAttachments(token), beforeCollection,
                    afterCollection = PortfolioSample.View(target.GetPortfolio(token)),
                    limitation = "Only the fixed intended argument diagnostic is accepted. Snapshots are reported without comparisons; unexpected success and unrelated errors propagate." };
            }
            catch (PdfException error) when (
                (control is "portfolio-unresolved-initial" or "portfolio-activated-initial")
                && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-023"
                && error.Operation == (asynchronous ? "ImportAttachmentsAsync" : "ImportAttachments")
                && error.LimitName is null)
            {
                return new { status = Status, control, asynchronous, refused = true,
                    error.Code, error.FeatureId, error.Operation, error.LimitName,
                    before, after = target.GetAttachments(token), beforeCollection,
                    afterCollection = PortfolioSample.View(target.GetPortfolio(token)),
                    limitation = "Only the fixed collection relocation diagnostic is accepted. Snapshots are observations without comparisons; broader relocation remains unsupported." };
            }
        }
        finally { await Close(source, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("A fixed negative attachment assembly control unexpectedly succeeded.");
    }
}
