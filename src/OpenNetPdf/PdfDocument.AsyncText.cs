namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    public Task<PdfPageText> GetPageTextAsync(int pageIndex, PdfTextExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            var limits = CopyTextOptions(options ?? new());
            return GetPageTextCoreAsync(pageIndex, limits, cancellationToken);
        }
        catch { Exit(); throw; }
    }

    private async Task<PdfPageText> GetPageTextCoreAsync(int pageIndex, PdfTextExtractionOptions limits,
        CancellationToken token)
    {
        PdfPageText? candidate = null;
        try
        {
            budget.Begin(token, "GetPageTextAsync", limits.Deadline);
            var retained = budget.StorageCheckpoint;
            BlankPageParser? parser = null;
            Exception? primary = null;
            (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
            try
            {
                budget.Storage(16_384);
                budget.Storage(2048);
                parser = new BlankPageParser(budget, asynchronous: true, asyncOperation: "GetPageTextAsync", fixedHeadersReserved: true)
                {
                    Recovery = recovery is { Records.Length: > 0 } ? recovery : null,
                    ReuseUnicodeFontMetadata = true,
                    RecycleAsyncSyntax = recovery is null && budget.Security is null && !budget.SanitizationSource
                        && !budget.SanitizationActions && !budget.SanitizationMetadata
                };
                parser.SelectTextPage(pageIndex, limits, optionalContentIdentity);
                parsed = await parser.ParseAsync().ConfigureAwait(false);
                if (parsed.Pages.Length != pages.Length || !SamePageGeometry(parsed.Pages[pageIndex], pages[pageIndex])) throw budget.Malformed();
                parsed = default;
                if (RecoveryReport is not null) budget.Storage(128);
                candidate = parser.FinishText().WithRecovery(RecoveryReport);
            }
            catch (PdfException error) when (recovery is not null && error.Operation != "GetPageTextAsync")
            { primary = error.InRecoveryOperation("GetPageTextAsync"); candidate = null; throw primary; }
            catch (Exception error) { primary = error; candidate = null; throw; }
            finally
            {
                try
                {
                    if (parser is not null)
                    {
                        try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                        catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    }
                }
                finally { parsed = default; parser = null; primary = null; budget.RestoreStorage(retained); }
            }
            // No parser or operation owner remains; final source/token/deadline
            // validation precedes transfer of the detached immutable result.
            budget.Check();
            return candidate!;
        }
        catch { candidate = null; throw; }
        finally { candidate = null; limits = null!; Exit(); }
    }
}
