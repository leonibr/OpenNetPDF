namespace PdfLibrary;

public sealed partial class PdfDocument
{
    internal async ValueTask<CopiedPdfBatch> ProjectPageImportAsync(int[] selection, PdfImportOptions limits,
        TimeSpan deadline, CancellationToken token,
        Action<int, PdfPageGeometry, CopiedPdfValue, CopiedPdfValue> stage,
        Action<long, int, int> identity, Action checkpoint, Action<long> observe,
        Action<long> retain, Action<long> releaseRetention, Action<long> workspace,
        Action<long> releaseWorkspace, Action<long> payload, Action<long> decoded,
        Action imageAdded, Action<int, int, int, int, PdfCompatibilityReport?> pageDepth, Action<int, int> transparencyBounds)
    {
        foreach (var index in selection)
        {
            checkpoint(); budget.Work(1);
            if (index < 0 || index >= pages.Length) throw new ArgumentOutOfRangeException("pageIndexes");
        }
        if (selection.Length == 0) throw new InvalidOperationException("Empty import must not reparse.");
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null;
        CopiedPdfBatch? candidate = null;
        (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
        Exception? primary = null;
        try
        {
            budget.Storage(16_384 + 2048);
            parser = new BlankPageParser(budget, asynchronous: true, asyncOperation: "ImportPagesAsync", fixedHeadersReserved: true) { ReuseUnicodeFontMetadata = true };
            parser.SelectBlankImport(selection, limits, stage, identity, checkpoint, pageDepth, transparencyBounds);
            parser.StartImportCopy(limits, retain, releaseRetention, workspace, releaseWorkspace, payload,
                observe, identity, decoded, imageAdded);
            parsed = await parser.ParseAsync().ConfigureAwait(false);
            if (parsed.Pages.Length != pages.Length) throw budget.Malformed();
            for (var i = 0; i < pages.Length; i++)
            {
                checkpoint(); budget.Work(1);
                if (!SamePageGeometry(parsed.Pages[i], pages[i])) throw budget.Malformed();
            }
            parsed = default;
            candidate = await parser.FinishImportCopyAsync().ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; candidate = null; throw; }
        finally
        {
            try
            {
                if (parser is not null)
                {
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch { candidate = null; throw; }
                }
            }
            finally
            {
                parsed = default; parser = null; primary = null;
                budget.RestoreStorage(retained);
            }
        }
        // Cleanup is part of the transaction: no destination publication precedes it.
        try
        {
            checkpoint(); budget.Check();
            var result = candidate!; candidate = null;
            return result;
        }
        catch { candidate = null; throw; }
    }
}
