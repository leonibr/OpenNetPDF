namespace OpenNetPdf.Samples.Web;

// I25 consumer integrated against the settled contract; verification deferred.
// These recipes are not a codec conformance suite.
internal static partial class AdditionalFilterSample
{
    private const int SourceLimit = 65_536, OutputLimit = 1_048_576;
    private const string Status = "Implemented; verification deferred";
    internal static readonly string[] Presets = ["run", "lzw0", "lzw1", "lzw-special", "lzw0-widths", "lzw1-widths", "mixed",
        "tiff1", "tiff2", "tiff4", "tiff8", "tiff16", "png10", "png11", "png12", "png13", "png14", "png15",
        "unknown", "extension", "incomplete", "run-trailing", "run-truncated", "lzw-no-clear", "lzw-padding", "lzw-trailing"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal static bool IsWorkflow(string workflow) => workflow is "sync" or "async" or "scratch";
    internal static bool IsRefusal(string preset) => preset is "unknown" or "extension" or "incomplete" or "run-trailing" or "run-truncated" or "lzw-no-clear" or "lzw-padding" or "lzw-trailing";
    private static PdfOpenOptions OpenOptions(bool scratch = false) => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 128,
        MaxScratchBytes = SourceLimit, AsyncScratchFactory = scratch ? AsyncScratchSample.CreateImportFactory() : null,
        MaxDirectNesting = 16, MaxReferenceTraversalDepth = 32, MaxTokenBytes = 4096,
        MaxCollectionEntries = 1024, MaxDocumentInfoBytes = 4096,
        MaxContentBytesPerStream = SourceLimit, MaxLifetimeContentBytes = 1_048_576,
        MaxContentOperatorsPerPage = 2048, MaxGraphicsStateDepth = 16,
        MaxFilterChainLength = 4, MaxPredictorRowBytes = 4096,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDimension = 64,
        MaxImagePixels = 4096, MaxImageEncodedBytes = 65_536, MaxImageDecodedBytes = 16_384,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 40_000_000, Deadline = TimeSpan.FromSeconds(20)
    };
    private static PdfStreamFeatureInspectionOptions InspectionOptions(bool complete) => new()
    { MaxStreams = 32, MaxExtensions = 8, MaxResultBytes = 32_768, RequireComplete = complete, Deadline = TimeSpan.FromSeconds(20) };
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 1, MaxImages = 1, MaxIndirectObjects = 128,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 16,
        MaxContentBytesPerStream = SourceLimit, MaxLifetimeContentBytes = 1_048_576,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000,
        MaxLifetimeWork = 40_000_000, Deadline = TimeSpan.FromSeconds(20)
    });
    private static MemoryStream Slab(int capacity)
    { var stream = new MemoryStream(new byte[capacity], 0, capacity, true, false); stream.SetLength(0); return stream; }
    private static Stream Input(Stream source, string workflow)
    {
        source.Position = 0;
        Stream input = new AsyncInput(source);
        return workflow == "scratch" ? AsyncScratchSample.CreateImportInput(input) : input;
    }
    private static async Task<PdfStreamFeatureInspection> Inspect(Stream source, string workflow, bool complete, CancellationToken token)
    {
        source.Position = 0;
        if (workflow == "sync") return PdfDocument.InspectStreamFeatures(source, InspectionOptions(complete), OpenOptions(), token);
        await using var input = Input(source, workflow);
        return await PdfDocument.InspectStreamFeaturesAsync(input, InspectionOptions(complete), OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
    }
    private static async Task<PdfPageInfo> ReopenedGeometry(Stream source, bool asynchronous, CancellationToken token)
    {
        source.Position = 0;
        await using var input = asynchronous ? new AsyncInput(source) : null;
        var document = asynchronous
            ? await PdfDocument.OpenAsync(input!, OpenOptions(), token).ConfigureAwait(false)
            : PdfDocument.Open(source, OpenOptions(), token);
        try { return document.GetPageInfo(0, token); }
        finally
        {
            if (asynchronous) await document.DisposeAsync().ConfigureAwait(false);
            else document.Dispose();
        }
    }
    private static object Inventory(PdfStreamFeatureInspection result) => new
    {
        result.FilterInventoryComplete, result.ExtensionInspectionComplete, result.UninspectedObjectCount,
        streams = result.Streams.Select(stream => new
        {
            stream.ObjectNumber, stream.Generation, stream.SourceOffset,
            stages = stream.FilterStages.Select(stage => new { nameBytes = stage.NameBytes, stage.ParameterPresent, capability = stage.Capability.ToString() }).ToArray()
        }).ToArray(),
        extensions = result.Extensions.Select(extension => new { prefixBytes = extension.PrefixBytes, extension.BaseVersionMajor,
            extension.BaseVersionMinor, extension.ExtensionLevel, extension.SourceOffset, extension.SemanticsSupported }).ToArray(),
        scope = "Effective indexed ordinary stream headers and effective Catalog extensions only; no historical/content/signature coverage. ParameterPresent does not validate parameters."
    };
    internal sealed record Result(byte[] Pdf, object Description);
    internal static async Task<Result> Run(string preset, string workflow, CancellationToken token)
    {
        if (!IsPreset(preset) || IsRefusal(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipeDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        recipeDeadline.CancelAfter(TimeSpan.FromSeconds(90)); token = recipeDeadline.Token;
        PdfStreamFeatureInspection inventory; PdfStreamFeatureInspection importedInventory; PdfStreamFeatureInspection revisionInventory;
        PdfPageInfo geometry, importedGeometry, revisionGeometry; PdfPageText extracted; PdfRevisionSaveReport revision;
        byte[] response;
        await using var destination = Builder();
        // Source owner/lease is closed before the retained imported graph is saved.
        await using (var source = Fixture(preset))
        {
            inventory = await Inspect(source, workflow, true, token).ConfigureAwait(false);
            Stream? adapter = workflow == "sync" ? null : Input(source, workflow);
            source.Position = 0;
            try
            {
                var document = workflow == "sync" ? PdfDocument.Open(source, OpenOptions(), token)
                    : await PdfDocument.OpenAsync(adapter!, OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
                try
                {
                    geometry = document.GetPageInfo(0, token);
                    var extraction = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 };
                    extracted = workflow == "sync" ? document.GetPageText(0, extraction, token)
                        : await document.GetPageTextAsync(0, extraction, token).ConfigureAwait(false);
                    var import = new PdfImportOptions { MaxPagesPerImport = 1, MaxCopiedBytes = OutputLimit,
                        MaxClosureObjects = 128, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(20) };
                    if (workflow == "sync") destination.ImportPages(document, [0], import, token);
                    else await destination.ImportPagesAsync(document, [0], import, token).ConfigureAwait(false);
                }
                finally { if (workflow == "sync") document.Dispose(); else await document.DisposeAsync().ConfigureAwait(false); }
            }
            finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
            await using var appended = Slab(OutputLimit);
            var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
            var revisionOptions = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
                MaxChangedObjects = 32, MaxRevisions = 4, MaxAccountedStorageBytes = 33_554_432,
                MaxWorkPerOperation = 10_000_000, Deadline = TimeSpan.FromSeconds(20) };
            source.Position = 0;
            if (workflow == "sync") revision = PdfRevisionWriter.Save(source, appended, changes, OpenOptions(), revisionOptions, token);
            else
            {
                await using var input = Input(source, workflow); await using var output = new AsyncOutput(appended);
                revision = await PdfRevisionWriter.SaveAsync(input, output, changes, OpenOptions(workflow == "scratch"), revisionOptions, token).ConfigureAwait(false);
            }
            // Appended output may exceed the 64KiB spool; inspect it through the seekable async path.
            revisionInventory = await Inspect(appended, workflow == "sync" ? "sync" : "async", true, token).ConfigureAwait(false);
            revisionGeometry = await ReopenedGeometry(appended, workflow != "sync", token).ConfigureAwait(false);
        }
        await using (var output = Slab(OutputLimit))
        {
            var save = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, ContentCompression = PdfContentCompression.None,
                ImageCompression = PdfContentCompression.None, Deadline = TimeSpan.FromSeconds(20) };
            if (workflow == "sync") destination.Save(output, save, token);
            else { await using var adapter = new AsyncOutput(output); await destination.SaveAsync(adapter, save, token).ConfigureAwait(false); }
            importedInventory = await Inspect(output, workflow == "sync" ? "sync" : "async", true, token).ConfigureAwait(false);
            importedGeometry = await ReopenedGeometry(output, workflow != "sync", token).ConfigureAwait(false);
            response = output.ToArray();
        }
        token.ThrowIfCancellationRequested();
        return new(response, new { status = Status, preset, workflow, geometry, importedGeometry, revisionGeometry,
            text = extracted.Text, glyphCount = extracted.Glyphs.Count, sourceInventory = Inventory(inventory),
            importedInventory = Inventory(importedInventory), revisionInventory = Inventory(revisionInventory), revision,
            drawing = "Each reconstructed row executes q 0 0 m 32 0 l 32 48 l 0 48 l h f Q, a filled polygon using supported operators. Empty extracted text does not prove visible or blank output.",
            independentControl = new { table7Codes = new[] { 256, 45, 258, 258, 65, 259, 66, 257 },
                packedHex = "800B6050220C0C8501", decodedAscii = "-----A---B", executedByThisRecipe = false },
            widthControls = "64 polygons supply 2304 ordinary literals, crossing 9/10/11/12-bit timelines with explicit EarlyChange0 or1 before table saturation. No independent parity is asserted.",
            logicalSampleBufferEnvelopeBytes = 8_388_608, verification = "deferred",
            limits = "1-page fixed source <=64KiB; two 1MiB output slabs plus detached response/reports; 32MiB per library owner; 64KiB explicit memory scratch. Logical allowances are not measured memory peaks." });
    }
    internal static async Task<object> InspectPreset(string preset, string workflow, bool complete, CancellationToken token)
    {
        if (!IsPreset(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        await using var source = Fixture(preset);
        var result = await Inspect(source, workflow, complete, token).ConfigureAwait(false);
        return new { status = Status, preset, workflow, requireComplete = complete, inventory = Inventory(result) };
    }
    internal static async Task<object> Refuse(string preset, string workflow, CancellationToken token)
    {
        if (!IsRefusal(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        await using var source = Fixture(preset);
        var operation = workflow == "sync" ? "Open" : "OpenAsync";
        try
        {
            var input = workflow == "sync" ? null : Input(source, workflow);
            try
            {
                var document = workflow == "sync" ? PdfDocument.Open(source, OpenOptions(), token)
                    : await PdfDocument.OpenAsync(input!, OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
                try
                {
                    // Some content codec failures are lazy: force the actual public consumer.
                    operation = workflow == "sync" ? "GetPageText" : "GetPageTextAsync";
                    var options = new PdfTextExtractionOptions { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 };
                    if (workflow == "sync") document.GetPageText(0, options, token);
                    else await document.GetPageTextAsync(0, options, token).ConfigureAwait(false);
                }
                finally { if (workflow == "sync") document.Dispose(); else await document.DisposeAsync().ConfigureAwait(false); }
            }
            finally { if (input is not null) await input.DisposeAsync().ConfigureAwait(false); }
        }
        catch (PdfException error) when (error.Operation == operation && error.FeatureId == (preset == "extension" ? "PDF-006" : "PDF-002")
            && error.Code == (preset is "run-truncated" or "lzw-no-clear" or "lzw-padding" ? "MalformedInput" : "UnsupportedFeature"))
        {
            token.ThrowIfCancellationRequested();
            return new { status = Status, preset, workflow,
                error.Code, error.FeatureId, error.Operation, note = "Expected fixed-profile refusal; input declarations are not executed or stripped." };
        }
        throw new InvalidOperationException("The selected fixed refusal recipe unexpectedly completed.");
    }
    internal static async Task<object> RefuseExtensionRevision(string workflow, CancellationToken token)
    {
        if (!IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(workflow));
        await using var source = Fixture("extension"); await using var destination = Slab(OutputLimit);
        var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
        var options = new PdfRevisionSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
            MaxChangedObjects = 32, MaxRevisions = 4, MaxAccountedStorageBytes = 33_554_432,
            MaxWorkPerOperation = 10_000_000, Deadline = TimeSpan.FromSeconds(20) };
        try
        {
            if (workflow == "sync") PdfRevisionWriter.Save(source, destination, changes, OpenOptions(), options, token);
            else
            {
                await using var input = Input(source, workflow); await using var output = new AsyncOutput(destination);
                await PdfRevisionWriter.SaveAsync(input, output, changes, OpenOptions(workflow == "scratch"), options, token).ConfigureAwait(false);
            }
        }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-006"
            && error.Operation == (workflow == "sync" ? "SaveRevision" : "SaveRevisionAsync"))
        {
            token.ThrowIfCancellationRequested();
            if (destination.Length != 0) throw new InvalidOperationException("Unknown extension refusal followed an output write.");
            return new { status = Status, workflow,
                error.Code, error.FeatureId, error.Operation, destinationBytes = destination.Length,
                note = "Prefix preservation does not authorize appending through unknown vendor semantics. No override or stripping." };
        }
        throw new InvalidOperationException("An unknown extension source unexpectedly admitted a revision.");
    }
    private sealed class AsyncInput(Stream source) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => true; public override bool CanWrite => false;
        public override long Length => source.Length; public override long Position { get => source.Position; set => source.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default) => source.ReadAsync(buffer[..Math.Min(1024, buffer.Length)], token);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) => source.ReadAsync(buffer, offset, Math.Min(1024, count), token);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async source bytes.");
        public override int Read(Span<byte> buffer) => throw new NotSupportedException("Use async source bytes.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException();
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask; // Caller owns the fixed source.
    }
    private sealed class AsyncOutput(Stream destination) : Stream
    {
        public override bool CanRead => false; public override bool CanSeek => true; public override bool CanWrite => true;
        public override long Length => destination.Length; public override long Position { get => destination.Position; set => destination.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => destination.Seek(offset, origin);
        public override Task FlushAsync(CancellationToken token) => destination.FlushAsync(token);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) => destination.WriteAsync(buffer, token);
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token) => destination.WriteAsync(buffer, offset, count, token);
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async destination bytes.");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new NotSupportedException("Use async destination bytes.");
        public override void Flush() => throw new NotSupportedException("Use async flush.");
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void SetLength(long value) => destination.SetLength(value);
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
