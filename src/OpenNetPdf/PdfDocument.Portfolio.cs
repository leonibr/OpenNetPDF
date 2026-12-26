namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    /// <summary>Reads detached collection metadata without decoding embedded files.</summary>
    public PdfPortfolio? GetPortfolio(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfPortfolio?> pending;
        try { pending = ReadPortfolioCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous portfolio inspection suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits collection metadata reads without decoding embedded files.</summary>
    public Task<PdfPortfolio?> GetPortfolioAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfPortfolio?> pending;
        try { pending = ReadPortfolioCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfPortfolio?> ReadPortfolioCore(bool asynchronous, CancellationToken token)
    {
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(token, asynchronous ? "GetPortfolioAsync" : "GetPortfolio"); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, budget.OperationName, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            return await parser.InspectPortfolio(asynchronous).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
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
                parser = null; budget.RestoreStorage(retained);
                try { if (primary is null) budget.Check(); }
                finally { primary = null; Exit(); }
            }
        }
    }
}
