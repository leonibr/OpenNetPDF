namespace PdfLibrary;

public static class PdfSanitizer
{
    /// <summary>Opens a bounded source stream in sanitizer mode and writes a sanitized full rewrite.</summary>
    public static PdfSanitizationReport Sanitize(Stream source, Stream destination, PdfOpenOptions sourceOptions,
        PdfSanitizationOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(sourceOptions);
        ArgumentNullException.ThrowIfNull(options);
        Validate(options, asynchronous: false);
        bool attachmentMode = (options.Policies!.Value & PdfSanitizationPolicy.AttachmentsAndPortfolio) != 0;
        bool actionMode = (options.Policies.Value & PdfSanitizationPolicy.ActionsAndScripts) != 0;
        bool metadataMode = (options.Policies.Value & PdfSanitizationPolicy.DocumentMetadata) != 0;
        PdfDocument opened;
        try
        {
            opened = attachmentMode || actionMode || metadataMode
                ? PdfDocument.OpenSanitizationSource(source, sourceOptions, cancellationToken, attachmentMode, actionMode, metadataMode)
                : PdfDocument.Open(source, sourceOptions, cancellationToken);
        }
        catch (PdfException error) when ((attachmentMode || actionMode || metadataMode) && error.Code == "UnsupportedFeature"
            && ((error.FeatureId is "PDF-023" or "PDF-054")
                || (actionMode || metadataMode) && (error.FeatureId is "PDF-001" or "PDF-022" or "PDF-041")))
        { throw SourceAdmissionFailure(error, asynchronous: false); }
        using (opened)
        return Sanitize(opened, destination, options, cancellationToken);
    }

    /// <summary>Asynchronously opens a bounded source stream in sanitizer mode and writes a sanitized full rewrite.</summary>
    public static async Task<PdfSanitizationReport> SanitizeAsync(Stream source, Stream destination,
        PdfOpenOptions sourceOptions, PdfSanitizationOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(sourceOptions);
        ArgumentNullException.ThrowIfNull(options);
        Validate(options, asynchronous: true);
        var attachmentMode = (options.Policies!.Value & PdfSanitizationPolicy.AttachmentsAndPortfolio) != 0;
        var actionMode = (options.Policies.Value & PdfSanitizationPolicy.ActionsAndScripts) != 0;
        var metadataMode = (options.Policies.Value & PdfSanitizationPolicy.DocumentMetadata) != 0;
        PdfDocument opened;
        try
        {
            opened = attachmentMode || actionMode || metadataMode
                ? await PdfDocument.OpenSanitizationSourceAsync(source, sourceOptions, cancellationToken, attachmentMode, actionMode, metadataMode).ConfigureAwait(false)
                : await PdfDocument.OpenAsync(source, sourceOptions, cancellationToken).ConfigureAwait(false);
        }
        catch (PdfException error) when ((attachmentMode || actionMode || metadataMode) && error.Code == "UnsupportedFeature"
            && ((error.FeatureId is "PDF-023" or "PDF-054")
                || (actionMode || metadataMode) && (error.FeatureId is "PDF-001" or "PDF-022" or "PDF-041")))
        { throw SourceAdmissionFailure(error, asynchronous: true); }
        try { return await SanitizeAsync(opened, destination, options, cancellationToken).ConfigureAwait(false); }
        finally { await opened.DisposeAsync().ConfigureAwait(false); }
    }

    public static PdfSanitizationReport Sanitize(PdfDocument source, Stream destination,
        PdfSanitizationOptions options, CancellationToken cancellationToken = default)
    {
        var pending = Execute(source, destination, options, asynchronous: false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous sanitization suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public static async Task<PdfSanitizationReport> SanitizeAsync(PdfDocument source, Stream destination,
        PdfSanitizationOptions options, CancellationToken cancellationToken = default)
        => await Execute(source, destination, options, asynchronous: true, cancellationToken).ConfigureAwait(false);

    private static async ValueTask<PdfSanitizationReport> Execute(PdfDocument source, Stream destination,
        PdfSanitizationOptions options, bool asynchronous, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options);
        Validate(options, asynchronous);

        var budget = new SanitizationBudget(options.Limits, options.Deadline, asynchronous, token,
            options.Policies!.Value);
        PdfSanitizationReport? report = null;
        var destinationOwned = false;
        try
        {
            await source.ExecuteRedaction(budget, [], destination, static _ => { }, async candidate =>
            {
                budget.Check();
                var snapshot = budget.SourceSnapshot;
                await candidate.ApplySanitization(source, snapshot, budget, asynchronous).ConfigureAwait(false);
                var scratch = await SanitizationScratch.Create(options, budget, candidate, destination, asynchronous)
                    .ConfigureAwait(false);
                Exception? failure = null;
                try
                {
                    await candidate.WriteSanitizedCandidateAsync(scratch, asynchronous).ConfigureAwait(false);
                    budget.Check();
                    long outputBytes = scratch.Length;
                    report = new PdfSanitizationReport(options.Policies!.Value,
                        budget.RemoveDocumentMetadata && snapshot.HasInfo,
                        budget.RemoveDocumentMetadata && snapshot.HasXmp,
                        budget.RemoveDocumentMetadata ? snapshot.Identities.Length : 0,
                        budget.RemoveAttachmentsAndPortfolio ? snapshot.Attachments.AttachmentOwnerOccurrences : 0,
                        budget.RemoveAttachmentsAndPortfolio ? snapshot.Attachments.PortfolioOwnerOccurrences : 0,
                        budget.RemoveAttachmentsAndPortfolio ? snapshot.Attachments.Identities.Length : 0,
                        budget.RemoveDocumentMetadata ? snapshot.MetadataBytesAccounted : 0, outputBytes,
                        budget.RemoveActionsAndScripts ? snapshot.Actions.OwnerOccurrences : 0,
                        budget.RemoveDocumentMetadata ? snapshot.PageXmpMetadataOwnerOccurrences : 0,
                        candidate.RetainedSanitizationFileAttachmentAnnotationOccurrences,
                        candidate.RetainedSanitizationEmbeddedFilesEntryOccurrences,
                        budget.RemoveDocumentMetadata ? snapshot.AnnotationXmpMetadataOwnerOccurrences : 0,
                        budget.RemoveDocumentMetadata ? snapshot.FormFieldXmpMetadataOwnerOccurrences : 0,
                        candidate.RemovedSanitizationFormXmpMetadataOwnerOccurrences,
                        candidate.RemovedSanitizationImageXmpMetadataOwnerOccurrences,
                        candidate.RemovedSanitizationIccProfileXmpMetadataOwnerOccurrences,
                        candidate.RemovedSanitizationHiddenTextAnnotationOwnerOccurrences,
                        candidate.RemovedSanitizationHiddenAnnotationOwnerOccurrences,
                        budget.RemoveDocumentMetadata ? snapshot.PagePieceInfoOwnerOccurrences : 0,
                        budget.RemoveDocumentMetadata ? snapshot.CatalogPieceInfoOwnerOccurrences : 0,
                        candidate.RemovedSanitizationHiddenTextContentOccurrences,
                        candidate.RemovedSanitizationHiddenOptionalFormOccurrences,
                        candidate.RemovedSanitizationHiddenOptionalImageOccurrences,
                        candidate.RemovedSanitizationTransparentImageOccurrences,
                        candidate.RemovedSanitizationHiddenPageVectorContentOccurrences,
                        candidate.RemovedSanitizationOffPageVectorContentOccurrences,
                        candidate.RemovedSanitizationHiddenTextFieldOccurrences,
                        candidate.RemovedSanitizationHiddenChoiceFieldOccurrences,
                        candidate.RemovedSanitizationHiddenButtonFieldOccurrences);
                    await scratch.CopyCandidate(destination).ConfigureAwait(false);
                }
                catch (Exception error) { failure = error; throw; }
                finally
                {
                    try { await scratch.DisposeAsync().ConfigureAwait(false); }
                    catch when (failure is not null)
                    {
                        try { failure.Data["PdfLibrary.CleanupFailed"] = true; } catch { }
                    }
                }
            }, asynchronous, () => destinationOwned = true, Cleanup,
                metadata => budget.Capture(metadata), options.Limits.MaxReferences,
                options.Limits.MaxMetadataBytes).ConfigureAwait(false);
            return report ?? throw new InvalidOperationException("Sanitization completed without a report.");
        }
        finally { budget.Dispose(); }

        async ValueTask Cleanup(Exception? primary)
        {
            if (!destinationOwned || options.LeaveOpen) return;
            try
            {
                if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false);
                else destination.Dispose();
            }
            catch when (primary is not null)
            {
                try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { }
            }
            catch
            {
                if (report is null) throw;
                report.MarkCleanupFailed();
            }
        }
    }

    private static void Validate(PdfSanitizationOptions options, bool asynchronous)
    {
        var limits = options.Limits;
        const PdfSanitizationPolicy supported = PdfSanitizationPolicy.DocumentMetadata
            | PdfSanitizationPolicy.AttachmentsAndPortfolio | PdfSanitizationPolicy.ActionsAndScripts
            | PdfSanitizationPolicy.HiddenContent;
        if (limits is null || options.Policies is not { } policies || policies == 0 || (policies & ~supported) != 0)
            throw new ArgumentException("Select one or more functioning sanitization policies and limits.", nameof(options));
        if (limits.MaxPages <= 0 || limits.MaxObjects <= 0 || limits.MaxReferences <= 0 || limits.MaxDepth <= 0
            || limits.MaxAttachments <= 0
            || limits.MaxMetadataBytes <= 0 || limits.MaxDecodedBytes <= 0 || limits.MaxRewrittenBytes <= 0 || limits.MaxOutputBytes <= 0
            || limits.MaxScratchBytes <= 0 || limits.MaxAccountedStorageBytes <= 0 || limits.MaxWork <= 0
            || options.Deadline <= TimeSpan.Zero || options.Deadline == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(options), "Positive finite sanitization limits are required.");
        if (asynchronous ? options.AsyncScratchFactory is null : options.ScratchFactory is null)
            throw new ArgumentException("A matching scratch factory is required.", nameof(options));
    }

    private static PdfException SourceAdmissionFailure(PdfException source, bool asynchronous)
        => new("UnsupportedFeature", asynchronous ? "SanitizeAsync" : "Sanitize", featureId: "PDF-054", sourceOffset: source.SourceOffset);
}
