namespace PdfLibrary;

public sealed partial class PdfDocument
{
    public PdfNavigation GetNavigation(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfNavigation> pending;
        try { pending = ReadNavigationCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous navigation reading suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfNavigation> GetNavigationAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfNavigation> pending;
        try { pending = ReadNavigationCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfNavigation> ReadNavigationCore(bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? "GetNavigationAsync" : "GetNavigation";
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; PdfNavigation? candidate = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Begin(token, operation); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            parser.SelectNavigationInventory();
            if (asynchronous) await parser.ParseAsync().ConfigureAwait(false);
            else parser.Parse();
            candidate = await parser.InspectNavigation(asynchronous).ConfigureAwait(false);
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
                parser?.ClearOptionalContentInventory();
                parser = null; candidate = null; budget.RestoreStorage(retained);
                try { if (primary is null) budget.Check(); }
                finally { primary = null; Exit(); }
            }
        }
    }
}
