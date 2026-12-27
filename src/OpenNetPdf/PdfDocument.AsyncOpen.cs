namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    public static Task<PdfDocument> OpenAsync(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input);
        var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "OpenAsync", source);
        return OpenPreparedAsync(source, limits, cancellationToken, securityOpening);
    }

    internal static Task<PdfDocument> OpenSanitizationSourceAsync(Stream source, PdfOpenOptions? options,
        CancellationToken cancellationToken, bool attachmentsAndPortfolio, bool actionsAndScripts,
        bool documentMetadata = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input, sanitizationSource: attachmentsAndPortfolio,
            sanitizationActions: actionsAndScripts, sanitizationMetadata: documentMetadata);
        var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "OpenAsync", source);
        return OpenPreparedAsync(source, limits, cancellationToken, securityOpening);
    }

    private static async Task<PdfDocument> OpenPreparedAsync(Stream source, PdfOpenOptions limits,
        CancellationToken token, PdfSecurityOpening securityOpening, PdfRecoveryOptions? recoveryOptions = null)
    {
        using (securityOpening)
            return await OpenClassicAsync(source, limits, token, recoveryOptions, securityOpening).ConfigureAwait(false);
    }

    private static async Task<PdfDocument> OpenClassicAsync(Stream source, PdfOpenOptions limits, CancellationToken token, PdfRecoveryOptions? recoveryOptions = null, PdfSecurityOpening? securityOpening = null, bool preview = false, PdfLazyDocument? lazy = null)
    {
        var operation = recoveryOptions is null ? "OpenAsync" : "OpenRecoveredAsync";
        RecoveryInterpretation? interpretation = null;
        var started = securityOpening?.Started ?? System.Diagnostics.Stopwatch.GetTimestamp();
        ReaderBudget? budget = null;
        BlankPageParser? parser = null;
        Exception? primary = null;
        (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
        var published = false;
        var rootReserved = false;
        var scratchTransferred = false;
        try
        {
            token.ThrowIfCancellationRequested();
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= limits.Deadline)
                throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
            if (!source.CanRead) throw new ArgumentException("Source must be readable.", nameof(source));
            if (!source.CanSeek)
            {
                if (preview) throw new ArgumentException("Preview requires a seekable stream.", nameof(source));
                if (limits.AsyncScratchFactory is null) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-001");
                var opening = OpenWithScratchAsync(source, limits, token, started, recoveryOptions, securityOpening);
                scratchTransferred = true; // Returned core owns failure cleanup as well as successful transfer.
                var scratchDocument = await opening.ConfigureAwait(false);
                published = true;
                return scratchDocument;
            }
            if (source.Position != 0) throw new ArgumentException("Source must start at position zero.", nameof(source));
            var length = source.Length;
            if (length < 0) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            if (length > limits.MaxInputBytes) throw new PdfException("ResourceLimitExceeded", operation, "MaxInputBytes", "PDF-080");
            if (limits.MaxAccountedStorageBytes < 20_480)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            budget = new ReaderBudget(limits, source, length, token, started, operationName: operation);
            if (securityOpening is not null) budget.AttachSecurityOpening(securityOpening);
            budget.Storage(4096); rootReserved = true;
            if (recoveryOptions is null)
            {
                parser = new BlankPageParser(budget, asynchronous: true,structuralSourceAdmission:true)
                {
                    LazyPages = lazy is not null, GeometryOnly = preview,
                    RecycleAsyncSyntax = lazy is null && securityOpening is null && !limits.SanitizationSource
                        && !limits.SanitizationActions && !limits.SanitizationMetadata
                };
                parsed = await parser.ParseAsync().ConfigureAwait(false);
                if (lazy is not null)
                {
                    budget.Check();
                    var owner = new PdfDocument(source, true, budget, [], null) { lazyIndex = parser };
                    lazy.Attach(owner, parser);
                    parser = null;
                    published = true;
                    return owner;
                }
                await parser.ClearAsyncParsingAsync().ConfigureAwait(false);
                if (limits.SanitizationSource || limits.SanitizationActions || limits.SanitizationMetadata) parser.ClearSanitizationState();
                parser = null;
            }
            else
            {
                var recovered = await RecoveryReader.ReadAsync(budget, recoveryOptions).ConfigureAwait(false);
                parsed = (recovered.Pages, recovered.Info, recovered.InfoStorage); interpretation = recovered.Interpretation;
            }
            budget.ReleaseStorage(4096); rootReserved = false;
            if (source.GetType() == typeof(FileStream)) budget.Check();
            budget.ReleaseParsingStorage(768L * parsed.Pages.Length + parsed.InfoStorage + (interpretation?.Storage ?? 0));
            var document = new PdfDocument(source, limits.LeaveOpen, budget, parsed.Pages, parsed.Info) { recovery = interpretation };
            parsed = default;
            published = true;
            return document;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanupFailure = null;
            try
            {
                if (parser is not null)
                {
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception error)
                    {
                        if (primary is not null) MarkCleanupFailed(primary);
                        else cleanupFailure = error;
                    }
                    finally { parsed = default; parser = null; }
                }
                parsed = default;
                if (!published) budget?.ClearSecurity();
                if (!published && !scratchTransferred && !limits.LeaveOpen)
                {
                    try { await source.DisposeAsync().ConfigureAwait(false); }
                    catch (Exception error)
                    {
                        if (primary is not null) MarkCleanupFailed(primary);
                        else if (cleanupFailure is not null) MarkCleanupFailed(cleanupFailure);
                        else cleanupFailure = error;
                    }
                }
            }
            finally
            {
                parsed = default; parser = null;
                if (!published)
                {
                    if (rootReserved) budget?.ReleaseStorage(4096);
                    budget?.ReleaseAllStorage();
                }
                budget = null; source = null!; limits = null!; primary = null;
            }
            if (cleanupFailure is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
        }
    }
}
