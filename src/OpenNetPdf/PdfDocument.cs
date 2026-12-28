namespace OpenNetPdf;

public sealed partial class PdfDocument : IDisposable
{
    public static PdfStreamFeatureInspection InspectStreamFeatures(Stream source,
        PdfStreamFeatureInspectionOptions? inspectionOptions = null, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
        => StreamFeatureInspector.Inspect(source, inspectionOptions, options, cancellationToken);

    public static Task<PdfStreamFeatureInspection> InspectStreamFeaturesAsync(Stream source,
        PdfStreamFeatureInspectionOptions? inspectionOptions = null, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
        => StreamFeatureInspector.InspectAsync(source, inspectionOptions, options, cancellationToken);

    private readonly Stream source;
    private readonly bool leaveOpen;
    private readonly ReaderBudget budget;
    private ScratchOwnership? scratchOwnership;
    private PdfPageGeometry[] pages;
    private PdfDocumentInfo? documentInfo;
    private bool disposed;
    private RecoveryInterpretation? recovery;
    public PdfRecoveryReport? RecoveryReport => recovery?.Report;
    private int active;

    private PdfDocument(Stream source, bool leaveOpen, ReaderBudget budget, PdfPageGeometry[] pages, PdfDocumentInfo? info)
        => (this.source, this.leaveOpen, this.budget, this.pages, documentInfo) = (source, leaveOpen, budget, pages, info);

    public static PdfDocument Open(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input);
        using var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "Open", source);
        return OpenCore(source, limits, cancellationToken, securityOpening: securityOpening);
    }

    internal static PdfDocument OpenSanitizationSource(Stream source, PdfOpenOptions? options,
        CancellationToken cancellationToken, bool attachmentsAndPortfolio, bool actionsAndScripts,
        bool documentMetadata = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input, sanitizationSource: attachmentsAndPortfolio,
            sanitizationActions: actionsAndScripts, sanitizationMetadata: documentMetadata);
        using var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "Open", source);
        return OpenCore(source, limits, cancellationToken, securityOpening: securityOpening);
    }

    private static PdfDocument OpenCore(Stream source, PdfOpenOptions limits, CancellationToken cancellationToken,
        PdfRecoveryOptions? recoveryOptions = null, PdfSecurityOpening? securityOpening = null, bool preview = false, PdfLazyDocument? lazy = null)
    {
        var operation = recoveryOptions is null ? "Open" : "OpenRecovered";
        var started = securityOpening?.Started ?? System.Diagnostics.Stopwatch.GetTimestamp();
        ReaderBudget? budget = null;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= limits.Deadline)
                throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
            if (!source.CanRead) throw new ArgumentException("Source must be readable.", nameof(source));
            if (!source.CanSeek)
            {
                if (preview) throw new ArgumentException("Preview requires a seekable stream.", nameof(source));
                if (limits.ScratchFactory is null) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-001");
                return OpenWithScratch(source, limits, cancellationToken, started, recoveryOptions, securityOpening);
            }
            if (source.Position != 0) throw new ArgumentException("Source must start at position zero.", nameof(source));
            var length = source.Length;
            if (length < 0) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            if (length > limits.MaxInputBytes)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxInputBytes", "PDF-080");
            if (limits.MaxAccountedStorageBytes < 20_480)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            budget = new ReaderBudget(limits, source, length, cancellationToken, started, operationName: operation) { FilePreview = lazy is null && preview && source.GetType() == typeof(FileStream) };
            if (securityOpening is not null) budget.AttachSecurityOpening(securityOpening);
            RecoveryInterpretation? interpretation = null;
            (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed;
            if (recoveryOptions is null)
            {
                var parser = new BlankPageParser(budget, structuralSourceAdmission: true) { LazyPages = lazy is not null, GeometryOnly = preview };
                parsed = parser.Parse();
                if (lazy is not null)
                {
                    budget.Check();
                    var owner = new PdfDocument(source, true, budget, [], null) { lazyIndex = parser };
                    lazy.Attach(owner, parser);
                    return owner;
                }
                if (limits.SanitizationSource || limits.SanitizationActions || limits.SanitizationMetadata) parser.ClearSanitizationState();
            }
            else
            {
                var recovered = RecoveryReader.Read(budget, recoveryOptions);
                parsed = (recovered.Pages, recovered.Info, recovered.InfoStorage);
                interpretation = recovered.Interpretation;
            }
            // The parsing graph/workspace does not escape; keep only detached structural metadata.
            if (source.GetType() == typeof(FileStream)) budget.Check();
            budget.ReleaseParsingStorage(768L * parsed.Pages.Length + parsed.InfoStorage + (interpretation?.Storage ?? 0));
            return new PdfDocument(source, limits.LeaveOpen, budget, parsed.Pages, parsed.Info) { recovery = interpretation };
        }
        catch (Exception primary)
        {
            budget?.ClearSecurity();
            if (!limits.LeaveOpen)
                try { source.Dispose(); }
                catch (Exception)
                {
                    try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
                    catch (Exception) { /* Optional diagnostics cannot replace the primary error. */ }
                }
            throw;
        }
    }

    public int PageCount
    {
        get
        {
            Enter();
            try { ObjectDisposedException.ThrowIf(disposed, this); return pages.Length; }
            finally { Exit(); }
        }
    }

    public PdfDocumentInfo? GetDocumentInfo(CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(cancellationToken, "GetDocumentInfo");
            budget.Work(1);
            return documentInfo;
        }
        finally { Exit(); }
    }

    public PdfPageInfo GetPageInfo(int pageIndex, CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            budget.Begin(cancellationToken, "GetPageInfo");
            budget.Work(1); // Visit the already-validated leaf metadata.
            return pages[pageIndex].ToPageInfo(pageIndex);
        }
        finally { Exit(); }
    }

    public PdfPageText GetPageText(int pageIndex, PdfTextExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= (lazyIndex?.LazyPageCount ?? pages.Length)) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            var limits = CopyTextOptions(options ?? new());
            budget.Begin(cancellationToken, "GetPageText", limits.Deadline);
            var retained = budget.StorageCheckpoint;
            BlankPageParser? parser = null;
            Exception? primary = null;
            try
            {
                budget.Storage(16_384);
                parser = new BlankPageParser(budget, asyncOperation: "GetPageText") { Recovery = recovery is { Records.Length: > 0 } ? recovery : null, ReuseUnicodeFontMetadata = true };
                parser.LazySource = lazyIndex;
                parser.SelectTextPage(pageIndex, limits, optionalContentIdentity);
                var parsed = parser.Parse();
                CheckExecutedPage(parsed.Pages, pageIndex);
                if (RecoveryReport is not null) budget.Storage(128);
                return parser.FinishText().WithRecovery(RecoveryReport);
            }
            catch (PdfException error) when (recovery is not null && error.Operation != "GetPageText")
            { primary = error.InRecoveryOperation("GetPageText"); throw primary; }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                try
                {
                    try { parser?.ClearAsyncParsing(); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                }
                finally { parser = null; primary = null; budget.RestoreStorage(retained); }
            }
        }
        finally { Exit(); }
    }

    private static PdfTextExtractionOptions CopyTextOptions(PdfTextExtractionOptions options)
    {
        if ((uint)options.OptionalContentMode > 1) throw new ArgumentOutOfRangeException(nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxTextCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxGlyphs);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCMapEntries);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCMapCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormInvocations);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxFormDepth);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        return new() { OptionalContentMode = options.OptionalContentMode, OptionalContentState = options.OptionalContentState,
            MaxTextCodeUnits = options.MaxTextCodeUnits, MaxGlyphs = options.MaxGlyphs,
            MaxCMapEntries = options.MaxCMapEntries, MaxCMapCodeUnits = options.MaxCMapCodeUnits,
            MaxFormInvocations = options.MaxFormInvocations, MaxFormDepth = options.MaxFormDepth, Deadline = options.Deadline };
    }

    public void Dispose()
    {
        Enter();
        try
        {
            if (disposed) return;
            disposed = true;
            pages = [];
            documentInfo = null;
            optionalContentIdentity = null;
            ClearAssetBindings();
            if (scratchOwnership is { } scratch)
            {
                scratchOwnership = null;
                budget.ClearForScratchDisposal();
                try { scratch.Dispose(); }
                finally { budget.ReleaseAllStorage(); }
                return;
            }
            budget.ReleaseAllStorage();
            if (!leaveOpen) source.Dispose();
        }
        finally { Exit(); }
    }

    private void Enter()
    {
        if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
            throw new InvalidOperationException("Reader operations must not overlap.");
    }

    private void Exit()
    {
        budget.RetireSecurityPlaintext();
        Volatile.Write(ref active, 0);
    }
}
