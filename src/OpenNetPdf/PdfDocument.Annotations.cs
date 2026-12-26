namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    /// <summary>Returns detached facts in page Annots order, including independently owned links and widgets.</summary>
    public PdfPageAnnotations GetAnnotations(int pageIndex, CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfPageAnnotations> pending;
        try { pending = ReadAnnotationsCore(pageIndex, false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous annotation reading suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits actual source reads and returns a detached ordered annotation snapshot.</summary>
    public Task<PdfPageAnnotations> GetAnnotationsAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfPageAnnotations> pending;
        try { pending = ReadAnnotationsCore(pageIndex, true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfPageAnnotations> ReadAnnotationsCore(int pageIndex, bool asynchronous, CancellationToken token)
    {
        string operation = asynchronous ? nameof(GetAnnotationsAsync) : nameof(GetAnnotations);
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; PdfPageAnnotations? candidate = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if ((uint)pageIndex >= (uint)pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            budget.Begin(token, operation); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            parser.SelectStructureInventory();
            if (asynchronous) await parser.ParseAsync().ConfigureAwait(false);
            else parser.Parse();
            candidate = await parser.InspectAnnotations(pageIndex, asynchronous).ConfigureAwait(false);
            budget.Check(); return candidate;
        }
        catch (Exception error) { primary = error; candidate = null; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                {
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; throw; }
                }
            }
            finally
            {
                try { parser?.ClearOptionalContentInventory(); }
                catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                catch (Exception error) { primary = error; throw; }
                finally
                {
                    parser = null; candidate = null;
                    try { budget.RestoreStorage(retained); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; throw; }
                    finally
                    {
                        try { if (primary is null) budget.Check(); }
                        finally { primary = null; Exit(); }
                    }
                }
            }
        }
    }
}
