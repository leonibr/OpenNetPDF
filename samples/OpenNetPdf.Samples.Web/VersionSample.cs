namespace OpenNetPdf.Samples.Web;

// Integrated public consumer recipes for I26; verification remains deferred.
internal static partial class VersionSample
{
    private const int SourceLimit = 65_536, OutputLimit = 1_048_576;
    private const string Status = "Implemented; verification deferred";
    internal static readonly string[] VersionPresets = ["v14", "v15", "v16", "v17", "v15-xref", "v15-object",
        "v14-mask", "v15-predictor16", "catalog-upgrade", "catalog-lower", "v13", "future", "v14-xref", "v14-predictor16", "v13-mask", "malformed-version"];
    internal static readonly string[] CompatibilityPresets = ["compat-known", "compat-nested", "compat-split", "compat-form",
        "compat-unknown", "compat-truncated", "compat-depth", "compat-operands", "compat-outside", "compat-unclosed",
        "compat-unmatched", "compat-form-cross", "compat-bad-known", "compat-unsupported", "compat-inline"];
    internal static readonly string[] InfoPresets = ["info-utf8", "info-utf8-literal", "info-utf16", "info-metadata", "info-language", "info-language16",
        "info-overlong", "info-surrogate", "info-truncated", "info-too-high", "info-utf16le", "info-bare", "info-utf8-in-17", "info-field", "info-extension"];
    internal static bool IsWorkflow(string workflow) => workflow is "sync" or "async" or "scratch";
    internal static bool IsVersion(string preset) => Array.IndexOf(VersionPresets, preset) >= 0;
    internal static bool IsCompatibility(string preset) => Array.IndexOf(CompatibilityPresets, preset) >= 0;
    internal static bool IsInfo(string preset) => Array.IndexOf(InfoPresets, preset) >= 0;
    internal static bool CanPreserve(string preset) => preset is "v14" or "v15" or "v16" or "v17" or "v15-xref"
        or "v15-object" or "v14-mask" or "v15-predictor16" or "catalog-upgrade" or "catalog-lower"
        or "compat-known" or "compat-nested" or "compat-split" or "compat-form";
    internal static bool IsPartial(string preset) => preset is "compat-unknown" or "compat-truncated";
    internal sealed record Result(byte[]? Pdf, object Description, bool Refused = false);

    private static PdfOpenOptions Options(string preset, bool scratch = false) => new()
    {
        LeaveOpen = true, MaxInputBytes = OutputLimit, MaxPages = 8, MaxIndirectObjects = 128,
        MaxScratchBytes = SourceLimit, AsyncScratchFactory = scratch ? AsyncScratchSample.CreateImportFactory() : null,
        MaxDirectNesting = 16, MaxReferenceTraversalDepth = 32, MaxTokenBytes = 8192, MaxCollectionEntries = 2048,
        MaxDocumentInfoBytes = 4096, MaxContentBytesPerStream = SourceLimit, MaxLifetimeContentBytes = OutputLimit,
        MaxContentOperatorsPerPage = 2048, MaxGraphicsStateDepth = 16, MaxFilterChainLength = 4, MaxPredictorRowBytes = 4096,
        MaxImageResources = 2, MaxImageMaskResources = 1, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageEncodedBytes = SourceLimit, MaxImageDecodedBytes = 16_384,
        MaxCompatibilityDepth = preset == "compat-depth" ? 1 : 8,
        MaxCompatibilityOperands = preset == "compat-operands" ? 2 : 32,
        MaxCompatibilityDiagnostics = preset == "compat-truncated" ? 1 : 8,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 40_000_000,
        Deadline = TimeSpan.FromSeconds(20)
    };
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 8, MaxFonts = 2, MaxImages = 2, MaxIndirectObjects = 128, MaxDocumentInfoBytes = 4096,
        MaxContentCommandsPerPage = 2048, MaxGraphicsStateDepth = 16, MaxContentBytesPerStream = SourceLimit,
        MaxLifetimeContentBytes = OutputLimit, MaxAccountedStorageBytes = 33_554_432,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 40_000_000, Deadline = TimeSpan.FromSeconds(20)
    });
    private static PdfImportOptions ImportOptions() => new()
    { MaxPagesPerImport = 1, MaxCopiedBytes = OutputLimit, MaxClosureObjects = 128, MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(20) };
    private static PdfRevisionSaveOptions RevisionOptions() => new()
    { LeaveOpen = true, MaxOutputBytes = OutputLimit, MaxChangedObjects = 32, MaxRevisions = 4,
        MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 10_000_000, Deadline = TimeSpan.FromSeconds(20) };
    private static PdfTextExtractionOptions ExtractionOptions() => new() { MaxGlyphs = 4096, MaxTextCodeUnits = 4096 };
    private static MemoryStream Slab(int capacity)
    { var stream = new MemoryStream(new byte[capacity], 0, capacity, true, true); stream.SetLength(0); return stream; }
    private static Stream Input(Stream source, string workflow)
    {
        source.Position = 0;
        Stream input = new AsyncInput(source);
        return workflow == "scratch" ? AsyncScratchSample.CreateImportInput(input) : input;
    }
    private static CancellationTokenSource Recipe(CancellationToken token)
    { var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(120)); return deadline; }

    private static async Task<PdfVersionInfo> Inspect(Stream source, string workflow, string preset, CancellationToken token)
    {
        source.Position = 0;
        if (workflow == "sync") return PdfDocument.InspectVersion(source, Options(preset), token);
        await using var input = Input(source, workflow);
        return await PdfDocument.InspectVersionAsync(input, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
    }
    private static async Task<PdfDocumentInfoInspection> InspectInfo(Stream source, string workflow, string preset, CancellationToken token)
    {
        source.Position = 0;
        if (workflow == "sync") return PdfDocument.InspectDocumentInfo(source, Options(preset), token);
        await using var input = Input(source, workflow);
        return await PdfDocument.InspectDocumentInfoAsync(input, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
    }
    private static object Facts(PdfVersionInfo facts) => new
    {
        facts.HeaderVersion, facts.CatalogVersion, facts.EffectiveVersion, facts.CatalogInspected,
        facts.HasExtensions, facts.EditionProfileImplemented,
        scope = "Declarations and selected edition profile only; no complete content interpretation, conformance or operation certification. Null effective version means Catalog uncertainty."
    };
    private static object? Compatibility(PdfCompatibilityReport? report) => report is null ? null : new
    { report.IgnoredOperatorCount, report.MaximumDepth, report.SourceOffsets, report.LocationsTruncated };
    private static object Envelope() => new
    {
        sourceCapacityBytes = SourceLimit, outputCapacityBytes = OutputLimit, maximumPages = 8,
        libraryAccountedStorageBytesPerOwner = 33_554_432, explicitScratchCapacityBytes = SourceLimit,
        logicalSampleBufferAllowanceBytes = 8_388_608,
        note = "Logical caps, not measured allocation or peak memory. Scratch is a caller-supplied bounded memory lease, never a hidden filesystem default. Fixed asset preparation precedes public async IO."
    };
    private static object Error(PdfException error, string preset, string workflow, long? destinationBytes = null) => new
    {
        status = Status, preset, workflow, error.Code, error.FeatureId, error.Operation, error.LimitName,
        destinationBytes, verification = "deferred", limits = Envelope(),
        note = "Expected refusal of this fixed recipe only; no input repair, stripping, unsupported semantic execution or output fallback."
    };

    internal static async Task<Result> Version(string preset, string workflow, bool semantic, CancellationToken token)
    {
        using var recipe = Recipe(token); token = recipe.Token;
        if (!IsVersion(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        await using var source = Fixture(preset);
        var operation = workflow == "sync" ? "InspectVersion" : "InspectVersionAsync";
        try
        {
            var inspected = await Inspect(source, workflow, preset, token).ConfigureAwait(false);
            if (!semantic) return new(null, new { status = Status, preset, workflow, inspected = Facts(inspected), limits = Envelope() });
            operation = workflow == "sync" ? "Open" : "OpenAsync";
            source.Position = 0;
            var adapter = workflow == "sync" ? null : Input(source, workflow);
            try
            {
                var reader = workflow == "sync" ? PdfDocument.Open(source, Options(preset), token)
                    : await PdfDocument.OpenAsync(adapter!, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
                try
                {
                    var opened = reader.GetVersionInfo(token);
                    operation = workflow == "sync" ? "GetPageText" : "GetPageTextAsync";
                    var text = workflow == "sync" ? reader.GetPageText(0, ExtractionOptions(), token)
                        : await reader.GetPageTextAsync(0, ExtractionOptions(), token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    return new(null, new { status = Status, preset, workflow, inspected = Facts(inspected), opened = Facts(opened),
                        page = reader.GetPageInfo(0, token), text = text.Text, glyphCount = text.Glyphs.Count,
                        literalIntendedText = preset.Contains("mask", StringComparison.Ordinal) ? "" : "H A!",
                        drawing = "Actual supported font/vector or RGB soft-mask resources are present; an empty extraction result is not proof of a blank page.", limits = Envelope() });
                }
                finally { if (workflow == "sync") reader.Dispose(); else await reader.DisposeAsync().ConfigureAwait(false); }
            }
            finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
        }
        catch (PdfException error) when (ExpectedVersionError(preset, operation, error))
        { token.ThrowIfCancellationRequested(); return new(null, Error(error, preset, workflow), true); }
    }
    private static bool ExpectedVersionError(string preset, string operation, PdfException error) => error.Operation == operation
        && error.FeatureId == "PDF-006" && (preset == "malformed-version" ? error.Code == "MalformedInput"
            : preset is "v13" or "future" or "v14-xref" or "v14-predictor16" or "v13-mask" && error.Code == "UnsupportedFeature");

    internal static async Task<Result> Preserve(string preset, string workflow, CancellationToken token)
    {
        if (!CanPreserve(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipe = Recipe(token); token = recipe.Token;
        PdfVersionInfo original; PdfVersionInfo rewritten; PdfVersionInfo latest; PdfRevisionSaveReport revision;
        PdfPageText importedText; PdfPageText revisedText; object? sourceCompatibility;
        await using var target = Builder();
        // All source/reader/spool owners close before final target serialization.
        await using (var source = Fixture(preset))
        {
            source.Position = 0; var adapter = workflow == "sync" ? null : Input(source, workflow);
            try
            {
                var reader = workflow == "sync" ? PdfDocument.Open(source, Options(preset), token)
                    : await PdfDocument.OpenAsync(adapter!, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
                try
                {
                    original = reader.GetVersionInfo(token);
                    var extracted = workflow == "sync" ? reader.GetPageText(0, ExtractionOptions(), token)
                        : await reader.GetPageTextAsync(0, ExtractionOptions(), token).ConfigureAwait(false);
                    sourceCompatibility = Compatibility(extracted.CompatibilityReport);
                    if (workflow == "sync") target.ImportPages(reader, [0], ImportOptions(), token);
                    else await target.ImportPagesAsync(reader, [0], ImportOptions(), token).ConfigureAwait(false);
                }
                finally { if (workflow == "sync") reader.Dispose(); else await reader.DisposeAsync().ConfigureAwait(false); }
            }
            finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
        }
        byte[] response;
        await using (var output = Slab(OutputLimit))
        {
            var save = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit, Deadline = TimeSpan.FromSeconds(20) };
            if (workflow == "sync") target.Save(output, save, token);
            else { await using var adapter = new AsyncOutput(output); await target.SaveAsync(adapter, save, token).ConfigureAwait(false); }
            rewritten = await Inspect(output, workflow == "sync" ? "sync" : "async", preset, token).ConfigureAwait(false);
            importedText = await ReopenText(output, workflow, preset, token).ConfigureAwait(false);
            response = output.ToArray();
        }
        bool exactPrefix;
        // A fresh independent fixed source is used for the separate typed revision.
        await using (var source = Fixture(preset))
        await using (var appended = Slab(OutputLimit))
        {
            var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
            if (workflow == "sync") revision = PdfRevisionWriter.Save(source, appended, changes, Options(preset), RevisionOptions(), token);
            else
            {
                await using var input = Input(source, workflow); await using var output = new AsyncOutput(appended);
                revision = await PdfRevisionWriter.SaveAsync(input, output, changes, Options(preset, workflow == "scratch"), RevisionOptions(), token).ConfigureAwait(false);
            }
            // Bounded demonstration of the public prefix guarantee, no hash inventory.
            exactPrefix = appended.GetBuffer().AsSpan(0, checked((int)source.Length)).SequenceEqual(source.GetBuffer().AsSpan(0, checked((int)source.Length)));
            latest = await Inspect(appended, workflow == "sync" ? "sync" : "async", preset, token).ConfigureAwait(false);
            revisedText = await ReopenText(appended, workflow, preset, token).ConfigureAwait(false);
        }
        token.ThrowIfCancellationRequested();
        return new(response, new { status = Status, preset, workflow, source = Facts(original), fullRewrite = Facts(rewritten),
            latestRevision = Facts(latest), exactPrefix, revision, sourceCompatibility,
            importedText = importedText.Text, revisedText = revisedText.Text,
            importedCompatibility = Compatibility(importedText.CompatibilityReport), revisedCompatibility = Compatibility(revisedText.CompatibilityReport),
            scope = "Fresh builder output stays default PDF1.7; this may upgrade an older selected profile. Typed append retains the original prefix and latest effective declarations. No PDF2 writer.", limits = Envelope() });
    }
    private static async Task<PdfPageText> ReopenText(Stream source, string workflow, string preset, CancellationToken token)
    {
        source.Position = 0; var adapter = workflow == "sync" ? null : Input(source, "async");
        try
        {
            var reader = workflow == "sync" ? PdfDocument.Open(source, Options(preset), token)
                : await PdfDocument.OpenAsync(adapter!, Options(preset), token).ConfigureAwait(false);
            try { return workflow == "sync" ? reader.GetPageText(0, ExtractionOptions(), token)
                : await reader.GetPageTextAsync(0, ExtractionOptions(), token).ConfigureAwait(false); }
            finally { if (workflow == "sync") reader.Dispose(); else await reader.DisposeAsync().ConfigureAwait(false); }
        }
        finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
    }

    internal static async Task<Result> ReadCompatibility(string preset, string workflow, CancellationToken token)
    {
        if (!IsCompatibility(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipe = Recipe(token); token = recipe.Token;
        await using var source = Fixture(preset); var adapter = workflow == "sync" ? null : Input(source, workflow);
        var operation = workflow == "sync" ? "Open" : "OpenAsync";
        try
        {
            var reader = workflow == "sync" ? PdfDocument.Open(source, Options(preset), token)
                : await PdfDocument.OpenAsync(adapter!, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
            try
            {
                operation = workflow == "sync" ? "GetPageText" : "GetPageTextAsync";
                var text = workflow == "sync" ? reader.GetPageText(0, ExtractionOptions(), token)
                    : await reader.GetPageTextAsync(0, ExtractionOptions(), token).ConfigureAwait(false);
                var page = reader.GetPageInfo(0, token);
                token.ThrowIfCancellationRequested();
                return new(null, new { status = Status, preset, workflow, text = text.Text, glyphCount = text.Glyphs.Count,
                    literalIntendedText = preset == "compat-form" ? "H A!H A!" : "H A!",
                    partialInterpretation = IsPartial(preset), textReport = Compatibility(text.CompatibilityReport), pageReport = Compatibility(page.CompatibilityReport),
                    expectedIgnoredCount = preset == "compat-truncated" ? 3 : preset == "compat-unknown" ? 1 : 0,
                    expectedMaximumDepth = preset == "compat-nested" ? 2 : 1,
                    note = "Reports contain safe nullable physical anchors only; ignored operator text/arguments are not diagnostics. BX/EX are independent from graphics and text state. Partial interpretation is not editable content.", limits = Envelope() });
            }
            finally { if (workflow == "sync") reader.Dispose(); else await reader.DisposeAsync().ConfigureAwait(false); }
        }
        catch (PdfException error) when (CompatibilityError(preset, operation, error))
        { token.ThrowIfCancellationRequested(); return new(null, Error(error, preset, workflow), true); }
        finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
    }
    private static bool CompatibilityError(string preset, string operation, PdfException error)
    {
        if (error.Operation != operation) return false;
        if (preset is "compat-depth" or "compat-operands") return error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.LimitName == (preset == "compat-depth" ? "MaxCompatibilityDepth" : "MaxCompatibilityOperands");
        if (preset is "compat-unclosed" or "compat-unmatched" or "compat-form-cross") return error.Code == "MalformedInput" && error.FeatureId == "PDF-006";
        // Known operators retain their existing feature's actual validation.
        if (preset == "compat-bad-known") return error.Code == "MalformedInput" && error.FeatureId == "PDF-001";
        return preset is "compat-outside" or "compat-unsupported" or "compat-inline" && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-030";
    }

    internal static async Task<Result> RefuseMutation(string preset, string workflow, bool revision, CancellationToken token)
    {
        if ((!IsPartial(preset) && preset is not "signed" and not "recovered") || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        if (preset == "signed" && !revision || preset == "recovered" && revision) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipe = Recipe(token); token = recipe.Token;
        await using var source = Fixture(preset); await using var output = Slab(OutputLimit);
        var operation = workflow == "sync" ? revision ? "SaveRevision" : "ImportPages" : revision ? "SaveRevisionAsync" : "ImportPagesAsync";
        try
        {
            if (revision)
            {
                var changes = new PdfRevisionChanges { PageRotations = [new(0, 90)] };
                if (workflow == "sync") PdfRevisionWriter.Save(source, output, changes, Options(preset), RevisionOptions(), token);
                else
                {
                    await using var input = Input(source, workflow); await using var destination = new AsyncOutput(output);
                    await PdfRevisionWriter.SaveAsync(input, destination, changes, Options(preset, workflow == "scratch"), RevisionOptions(), token).ConfigureAwait(false);
                }
            }
            else
            {
                var adapter = workflow == "sync" ? null : Input(source, workflow);
                try
                {
                    var recovery = new PdfRecoveryOptions(PdfRecoveryCase.StartXrefWithin64Bytes)
                    { MaxScanBytes = SourceLimit, MaxCandidates = 8, MaxRepairs = 4, Deadline = TimeSpan.FromSeconds(20) };
                    var reader = preset == "recovered"
                        ? workflow == "sync" ? PdfDocument.OpenRecovered(source, recovery, Options(preset), token)
                            : await PdfDocument.OpenRecoveredAsync(adapter!, recovery, Options(preset, workflow == "scratch"), token).ConfigureAwait(false)
                        : workflow == "sync" ? PdfDocument.Open(source, Options(preset), token)
                            : await PdfDocument.OpenAsync(adapter!, Options(preset, workflow == "scratch"), token).ConfigureAwait(false);
                    try
                    {
                        if (workflow == "sync") reader.GetPageText(0, ExtractionOptions(), token);
                        else await reader.GetPageTextAsync(0, ExtractionOptions(), token).ConfigureAwait(false);
                        await using var target = Builder();
                        if (workflow == "sync") target.ImportPages(reader, [0], ImportOptions(), token);
                        else await target.ImportPagesAsync(reader, [0], ImportOptions(), token).ConfigureAwait(false);
                    }
                    finally { if (workflow == "sync") reader.Dispose(); else await reader.DisposeAsync().ConfigureAwait(false); }
                }
                finally { if (adapter is not null) await adapter.DisposeAsync().ConfigureAwait(false); }
            }
        }
        catch (PdfException error) when (error.Operation == operation && error.FeatureId == (preset == "signed" ? "PDF-004" : preset == "recovered" ? "PDF-005" : "PDF-006")
            && error.Code == (preset == "signed" ? "SignatureImpactRequiresPolicy" : "UnsupportedFeature"))
        {
            token.ThrowIfCancellationRequested();
            if (output.Length != 0) throw new InvalidOperationException("The fixed refusal followed an output write.");
            return new(null, Error(error, preset, workflow, output.Length), true);
        }
        throw new InvalidOperationException("The fixed mutation refusal unexpectedly completed.");
    }

    internal static async Task<Result> DocumentInfo(string preset, string workflow, CancellationToken token)
    {
        if (!IsInfo(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        using var recipe = Recipe(token); token = recipe.Token;
        PdfDocumentInfoInspection result;
        try
        {
            await using (var source = Fixture(preset)) result = await InspectInfo(source, workflow, preset, token).ConfigureAwait(false);
        }
        catch (PdfException error) when (error.Operation == (workflow == "sync" ? "InspectDocumentInfo" : "InspectDocumentInfoAsync")
            && error.FeatureId == "PDF-006" && error.Code == (preset is "info-overlong" or "info-surrogate" or "info-truncated" or "info-too-high" ? "MalformedInput" : "UnsupportedFeature")
            && preset is not "info-utf8" and not "info-utf8-literal" and not "info-utf16" and not "info-metadata" and not "info-bare")
        { token.ThrowIfCancellationRequested(); return new(null, Error(error, preset, workflow), true); }
        // Access facts only after static inspection/source/spool ownership has ended.
        token.ThrowIfCancellationRequested();
        return new(null, new { status = Status, preset, workflow, version = Facts(result.Version), result.DocumentInfo, result.HasMetadataStream,
            literalExpected = new PdfDocumentInfo
            {
                Title = preset == "info-bare" ? "Plain PDFDocEncoding" : "Hello 😀",
                Author = preset == "info-bare" ? null : "AM",
                Subject = preset is "info-utf16" or "info-bare" ? null : "",
                Keywords = preset is "info-utf16" or "info-bare" ? null : "漢",
                Creator = preset is "info-utf16" or "info-bare" ? null : "Sample",
                Producer = preset is "info-utf16" or "info-bare" ? null : "Library"
            },
            titleUtf16CodeUnits = result.DocumentInfo?.Title?.Length,
            scope = "Document Info inspection. supplementary scalars use two UTF-16 units. Metadata stream presence is reported without XML/XMP decoding or precedence. General PDF2 Open/import/rewrite/append remains unsupported; no PDF2 writer.", limits = Envelope() });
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
        public override int ReadByte() => throw new NotSupportedException("Use async source bytes.");
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException(); public override void SetLength(long value) => throw new NotSupportedException();
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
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
