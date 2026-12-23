namespace PdfLibrary;

public sealed partial class PdfDocument
{
    /// <summary>Extracts page text and returns detached, heuristic layout candidates.</summary>
    /// <remarks>Display coordinates use the selected page's actual geometry. Reading order is a candidate, not recovered document semantics.</remarks>
    public PdfTextLayout GetPageTextLayout(int pageIndex,
        PdfTextExtractionOptions? extractionOptions = null, PdfTextLayoutOptions? layoutOptions = null,
        CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfTextLayout> pending;
        try { pending = ReadTextLayoutCore(pageIndex, extractionOptions, layoutOptions, false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous text layout suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits source extraction and returns independently owned layout candidates.</summary>
    /// <remarks>Analysis uses both layout limits and the reader's operation and lifetime limits. The returned result survives reader disposal.</remarks>
    public Task<PdfTextLayout> GetPageTextLayoutAsync(int pageIndex,
        PdfTextExtractionOptions? extractionOptions = null, PdfTextLayoutOptions? layoutOptions = null,
        CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfTextLayout> pending;
        try { pending = ReadTextLayoutCore(pageIndex, extractionOptions, layoutOptions, true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfTextLayout> ReadTextLayoutCore(int pageIndex,
        PdfTextExtractionOptions? extractionOptions, PdfTextLayoutOptions? layoutOptions,
        bool asynchronous, CancellationToken token)
    {
        string operation = asynchronous ? nameof(GetPageTextLayoutAsync) : nameof(GetPageTextLayout);
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null;
        PdfTextExtractionOptions? extraction = null;
        TextLayoutAnalysis.Settings settings = default;
        PdfPageInfo? pageInfo = null;
        PdfPageText? text = null;
        PdfTextLayout? candidate = null;
        Exception? primary = null;
        (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            // One reader operation spans option admission, extraction and analysis.
            // Tightening the deadline below does not reset work or lifetime counters.
            budget.Begin(token, operation);
            budget.Storage(2048); budget.Work(1); // Snapshots, page-info shell, callbacks and coordinator.
            extraction = CopyLayoutExtractionOptions(extractionOptions);
            var geometry = pages[pageIndex];
            pageInfo = new(pageIndex, geometry.MediaBox)
            {
                CropBox = geometry.ExplicitCropBox, Rotation = geometry.Rotation,
                BleedBox = geometry.ExplicitBleedBox, TrimBox = geometry.ExplicitTrimBox,
                ArtBox = geometry.ExplicitArtBox, CompatibilityReport = geometry.CompatibilityReport
            };
            settings = TextLayoutAnalysis.SnapshotForDocument(layoutOptions, pageInfo);
            budget.SetRecoveryDeadline(extraction.Deadline < settings.Deadline ? extraction.Deadline : settings.Deadline);
            extractionOptions = null; layoutOptions = null;
            budget.Storage(asynchronous ? 18_432 : 16_384);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            parser.SelectTextPage(pageIndex, extraction, optionalContentIdentity);
            if (asynchronous) parsed = await parser.ParseAsync().ConfigureAwait(false);
            else parsed = parser.Parse();
            if (parsed.Pages.Length != pages.Length || !SamePageGeometry(parsed.Pages[pageIndex], pages[pageIndex]))
                throw budget.Malformed();
            parsed = default;
            if (RecoveryReport is not null) budget.Storage(128);
            text = parser.FinishText().WithRecovery(RecoveryReport);
            // Source and parser allocations stay funded during analysis. Do not
            // refund the detached text or reset owner limits between these phases.
            candidate = TextLayoutAnalysis.AnalyzeForOwner(text, settings, token,
                TextLayoutWork, TextLayoutStorage, TextLayoutCheck);
            budget.Check(); return candidate;
        }
        catch (PdfException error) when (error.Operation != operation)
        {
            primary = error.InRecoveryOperation(operation);
            candidate = null; text = null; throw primary;
        }
        catch (Exception error) { primary = error; candidate = null; text = null; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                {
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; candidate = null; text = null; throw; }
                }
            }
            finally
            {
                parsed = default; parser = null; text = null; candidate = null;
                extraction = null; extractionOptions = null; layoutOptions = null; pageInfo = null; settings = default;
                try
                {
                    budget.RestoreStorage(retained);
                    if (primary is null) budget.Check();
                }
                catch when (primary is not null) { MarkCleanupFailed(primary); }
                finally { primary = null; Exit(); }
            }
        }
    }

    private static PdfTextExtractionOptions CopyLayoutExtractionOptions(PdfTextExtractionOptions? extractionOptions)
    {
        try { return CopyTextOptions(extractionOptions ?? new()); }
        catch (ArgumentOutOfRangeException error)
        { throw new ArgumentOutOfRangeException(nameof(extractionOptions), error.Message); }
    }

    private void TextLayoutWork(long amount) => budget.Work(amount);
    private void TextLayoutStorage(long delta)
    { if (delta >= 0) budget.Storage(delta); else budget.ReleaseStorage(-delta); }
    private void TextLayoutCheck() => budget.Check();
}
