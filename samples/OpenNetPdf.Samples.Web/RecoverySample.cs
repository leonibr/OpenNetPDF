namespace OpenNetPdf.Samples.Web;

// I24 consumer integrated against the settled contract; verification deferred.
internal static partial class RecoverySample
{
    private const int SourceLimit = 65_536;
    private const string Status = "Implemented; verification deferred";
    internal static readonly string[] Presets = ["clean-r1", "clean-r2", "r1", "r1-text", "r1-plus64", "r1-minus64", "r2", "r2-multiple",
        "r1-too-far", "r2-eight-digits", "combined", "history", "signature", "indeterminate"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;
    internal static bool IsWorkflow(string workflow) => workflow is "sync" or "async" or "scratch";
    private static bool IsRefusal(string preset) => preset is "r1-too-far" or "r2-eight-digits" or "combined" or "history" or "signature" or "indeterminate";
    private static PdfRecoveryCase RequestedCase(string preset) => preset is "clean-r2" or "r2" or "r2-multiple" or "r2-eight-digits"
        ? PdfRecoveryCase.ClassicInUseOffsetMissingLeadingZero : PdfRecoveryCase.StartXrefWithin64Bytes;
    private static PdfRecoveryOptions RecoveryOptions(string preset) => new(RequestedCase(preset))
    {
        MaxScanBytes = 65_536, MaxCandidates = 16, MaxRepairs = 8, Deadline = TimeSpan.FromSeconds(15)
    };
    private static PdfOpenOptions OpenOptions(bool scratch) => new()
    {
        LeaveOpen = true, MaxInputBytes = SourceLimit, MaxScratchBytes = SourceLimit,
        AsyncScratchFactory = scratch ? AsyncScratchSample.CreateImportFactory() : null,
        MaxPages = 8, MaxIndirectObjects = 64, MaxDirectNesting = 16,
        MaxReferenceTraversalDepth = 32, MaxTokenBytes = 4096, MaxCollectionEntries = 128,
        MaxDocumentInfoBytes = 4096, MaxContentBytesPerStream = 65_536,
        MaxLifetimeContentBytes = 262_144, MaxContentOperatorsPerPage = 64,
        MaxGraphicsStateDepth = 8, MaxFilterChainLength = 2, MaxPredictorRowBytes = 1024,
        MaxImageEncodedBytes = 4096, MaxImageDimension = 64, MaxImagePixels = 4096,
        MaxImageResources = 1, MaxImageMaskResources = 1, MaxImageDecodedBytes = 16_384,
        MaxImageMarkers = 64, MaxAccountedStorageBytes = 16_777_216,
        MaxWorkPerOperation = 4_000_000, MaxLifetimeWork = 16_000_000,
        Deadline = TimeSpan.FromSeconds(15)
    };
    private static PdfBuildOptions BuildOptions() => new()
    {
        MaxPages = 8, MaxIndirectObjects = 64, MaxFonts = 1, MaxImages = 1,
        MaxContentCommandsPerPage = 64, MaxGraphicsStateDepth = 8,
        MaxContentBytesPerStream = 4096, MaxLifetimeContentBytes = 32_768,
        MaxLifetimeImageDecodedBytes = 16_384, MaxTextCodeUnitsPerRun = 64,
        MaxLifetimeTextCodeUnits = 256, MaxDocumentInfoBytes = 4096,
        MaxAccountedStorageBytes = 16_777_216, MaxWorkPerOperation = 4_000_000,
        MaxLifetimeWork = 16_000_000, Deadline = TimeSpan.FromSeconds(15)
    };
    private static PdfTextExtractionOptions TextOptions() => new()
    {
        MaxTextCodeUnits = 64, MaxGlyphs = 64, MaxCMapEntries = 64,
        MaxCMapCodeUnits = 128, MaxFormInvocations = 16, MaxFormDepth = 8,
        Deadline = TimeSpan.FromSeconds(15)
    };

    internal sealed record Failure(string Code, string FeatureId, string Operation, string? RecoveryFailureReason);
    internal sealed record StrictResult(bool OpenedUnchanged, Failure? Failure);
    internal sealed record ImportResult(bool Imported, int DestinationPageCount, Failure? Failure);
    internal sealed record TextSnapshot(int PageIndex, string Text, int GlyphCount, string SearchQuery, PdfRecoveryReport? RecoveryReport,
        int SearchMatchCount, PdfRecoveryReport?[] SearchMatchReports);
    private sealed record Snapshot(int PageCount, PdfPageInfo[] Pages, PdfDocumentInfo? Info, TextSnapshot[] Text, ImportResult Import);
    internal sealed record Description(string Status, string Preset, string Workflow, PdfRecoveryCase RequestedCase,
        StrictResult Strict, bool Refused, Failure? Failure, PdfRecoveryReport? RecoveryReport,
        int? PageCount, PdfPageInfo[]? Pages, PdfDocumentInfo? Info, TextSnapshot[]? Text, ImportResult? OrdinaryImport,
        bool OriginalBytesUnchanged, string Limitation);

    internal static async Task<Description> Run(string preset, string workflow, CancellationToken token)
    {
        if (!IsPreset(preset) || !IsWorkflow(workflow)) throw new ArgumentOutOfRangeException(nameof(preset));
        token.ThrowIfCancellationRequested();
        var bytes = Fixture(preset);
        var original = bytes.AsSpan().ToArray();
        // Public consumers cannot write this source; no original byte is patched or reserialized.
        await using var source = new MemoryStream(bytes, writable: false);
        var strict = await Strict(source, workflow, token).ConfigureAwait(false);
        source.Position = 0;
        Snapshot? snapshot = null;
        PdfRecoveryReport? report = null;
        Failure? failure = null;
        try
        {
            if (workflow == "sync")
            {
                using var document = PdfDocument.OpenRecovered(source, RecoveryOptions(preset), OpenOptions(false), token);
                snapshot = Capture(document, token);
                report = document.RecoveryReport;
            }
            else
            {
                await using var input = Input(source, workflow);
                await using var document = await PdfDocument.OpenRecoveredAsync(input, RecoveryOptions(preset), OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
                snapshot = await CaptureAsync(document, token).ConfigureAwait(false);
                report = document.RecoveryReport;
            }
        }
        catch (PdfException error) when (ExpectedRefusal(error, preset, workflow))
        {
            failure = Describe(error);
        }
        token.ThrowIfCancellationRequested();
        if (IsRefusal(preset) != (failure is not null))
            throw new InvalidOperationException("The fixed recovery recipe returned an unexpected admission outcome.");
        if (failure is null && report is null)
            throw new InvalidOperationException("Explicit recovery did not retain a detached report.");
        // Reports and extraction values are used after the reader and its scratch lease have closed.
        return new(Status, preset, workflow, RequestedCase(preset), strict, failure is not null, failure, report,
            snapshot?.PageCount, snapshot?.Pages, snapshot?.Info, snapshot?.Text, snapshot?.Import,
            bytes.AsSpan().SequenceEqual(original),
            "A heuristic interpretation is not original conformance, intended meaning, authenticity or signature validation. Empty extraction from vector presets does not establish blankness. The text preset uses the fixed licensed H A! source and A query. Source comparison is demo behavior, not executed verification.");
    }

    private static bool ExpectedRefusal(PdfException error, string preset, string workflow)
    {
        if (!IsRefusal(preset) || error.Operation != (workflow == "sync" ? "OpenRecovered" : "OpenRecoveredAsync")) return false;
        if (preset == "indeterminate")
            return error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-006" && error.RecoveryFailureReason is null;
        if (error.FeatureId != "PDF-005") return false;
        if (preset == "signature")
            return error.Code == "SignatureImpactRequiresPolicy" && error.RecoveryFailureReason == PdfRecoveryFailureReason.SignaturePolicy;
        if (preset == "history")
            return error.Code == "UnsupportedFeature" && error.RecoveryFailureReason == PdfRecoveryFailureReason.UnsupportedSourceVariant;
        return error.Code == "MalformedInput" && error.RecoveryFailureReason is PdfRecoveryFailureReason.NoCandidate or PdfRecoveryFailureReason.UnapprovedDamage;
    }
    private static Failure Describe(PdfException error) => new(error.Code, error.FeatureId, error.Operation, error.RecoveryFailureReason?.ToString());
    private static async Task<StrictResult> Strict(MemoryStream source, string workflow, CancellationToken token)
    {
        try
        {
            if (workflow == "sync") { using var document = PdfDocument.Open(source, OpenOptions(false), token); }
            else
            {
                await using var input = Input(source, workflow);
                await using var document = await PdfDocument.OpenAsync(input, OpenOptions(workflow == "scratch"), token).ConfigureAwait(false);
            }
            return new(true, null);
        }
        catch (PdfException error) when (error.Code == "MalformedInput" && error.FeatureId == "PDF-001"
            && error.Operation == (workflow == "sync" ? "Open" : "OpenAsync") && error.RecoveryFailureReason is null)
        { token.ThrowIfCancellationRequested(); return new(false, Describe(error)); }
    }
    private static TextSnapshot TextOf(PdfPageText text, int index, CancellationToken token)
    {
        const string query = "A";
        var matches = text.FindText(query, new PdfTextSearchOptions {
            MaxQueryCodeUnits = 16, MaxMatches = 8, MaxWork = 4096,
            MaxAccountedStorageBytes = 65_536, Deadline = TimeSpan.FromSeconds(15) }, token);
        var reports = new PdfRecoveryReport?[matches.Count];
        for (var i = 0; i < matches.Count; i++) reports[i] = matches[i].RecoveryReport;
        return new(index, text.Text, text.Glyphs.Count, query, text.RecoveryReport, matches.Count, reports);
    }
    private static Snapshot Capture(PdfDocument document, CancellationToken token)
    {
        var pages = new PdfPageInfo[document.PageCount];
        var texts = new TextSnapshot[document.PageCount];
        for (var i = 0; i < pages.Length; i++)
        {
            pages[i] = document.GetPageInfo(i, token);
            texts[i] = TextOf(document.GetPageText(i, TextOptions(), token), i, token);
        }
        // Repeat a lazy extraction while retaining the exact admitted interpretation.
        _ = document.GetPageText(0, TextOptions(), token);
        return new(pages.Length, pages, document.GetDocumentInfo(token), texts, Import(document, token));
    }
    private static async Task<Snapshot> CaptureAsync(PdfDocument document, CancellationToken token)
    {
        var pages = new PdfPageInfo[document.PageCount];
        var texts = new TextSnapshot[document.PageCount];
        for (var i = 0; i < pages.Length; i++)
        {
            pages[i] = document.GetPageInfo(i, token);
            texts[i] = TextOf(await document.GetPageTextAsync(i, TextOptions(), token).ConfigureAwait(false), i, token);
        }
        _ = await document.GetPageTextAsync(0, TextOptions(), token).ConfigureAwait(false);
        return new(pages.Length, pages, document.GetDocumentInfo(token), texts, await ImportAsync(document, token).ConfigureAwait(false));
    }
    private static PdfImportOptions ImportOptions() => new()
    {
        MaxPagesPerImport = 1, MaxCopiedBytes = SourceLimit, MaxClosureObjects = 32,
        MaxReferenceDepth = 16, Deadline = TimeSpan.FromSeconds(15)
    };
    private static ImportResult Import(PdfDocument document, CancellationToken token)
    {
        using var target = PdfDocumentBuilder.Create(BuildOptions());
        target.AddPage(new PdfPageSize(300, 300));
        var destinationPageCount = 1;
        try { target.ImportPages(document, new[] { 0 }, ImportOptions(), token); }
        catch (PdfException error) when (ImportRefusal(error, document, "ImportPages"))
        { return new(false, destinationPageCount, Describe(error)); }
        destinationPageCount++;
        if (document.RecoveryReport!.AppliedRepairs.Count != 0) throw new InvalidOperationException("A repaired reader unexpectedly allowed ordinary import.");
        return new(true, destinationPageCount, null);
    }
    private static async Task<ImportResult> ImportAsync(PdfDocument document, CancellationToken token)
    {
        await using var target = PdfDocumentBuilder.Create(BuildOptions());
        target.AddPage(new PdfPageSize(300, 300));
        var destinationPageCount = 1;
        try { await target.ImportPagesAsync(document, new[] { 0 }, ImportOptions(), token).ConfigureAwait(false); }
        catch (PdfException error) when (ImportRefusal(error, document, "ImportPagesAsync"))
        { token.ThrowIfCancellationRequested(); return new(false, destinationPageCount, Describe(error)); }
        destinationPageCount++;
        if (document.RecoveryReport!.AppliedRepairs.Count != 0) throw new InvalidOperationException("A repaired reader unexpectedly allowed ordinary import.");
        return new(true, destinationPageCount, null);
    }
    private static bool ImportRefusal(PdfException error, PdfDocument document, string operation)
        => document.RecoveryReport!.AppliedRepairs.Count > 0 && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-005" && error.Operation == operation;

    private static Stream Input(Stream source, string workflow)
    {
        var input = new AsyncInput(source);
        return workflow == "scratch" ? AsyncScratchSample.CreateImportInput(input) : input;
    }
    // Only metadata can seek synchronously. Neither this wrapper nor scratch owns
    // the caller's original read-only stream; reader-owned scratch is awaited above.
    private sealed class AsyncInput(Stream source) : Stream
    {
        public override bool CanRead => source.CanRead;
        public override bool CanSeek => source.CanSeek;
        public override bool CanWrite => false;
        public override long Length => source.Length;
        public override long Position { get => source.Position; set => source.Position = value; }
        public override long Seek(long offset, SeekOrigin origin) => source.Seek(offset, origin);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
            => source.ReadAsync(buffer[..Math.Min(1024, buffer.Length)], token);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
            => source.ReadAsync(buffer, offset, Math.Min(1024, count), token);
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Use async source bytes.");
        public override int Read(Span<byte> buffer) => throw new NotSupportedException("Use async source bytes.");
        public override int ReadByte() => throw new NotSupportedException("Use async source bytes.");
        public override void Flush() => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
