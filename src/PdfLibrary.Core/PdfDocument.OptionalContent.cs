namespace PdfLibrary;

public sealed partial class PdfDocument
{
    private object? optionalContentIdentity;

    /// <summary>Reads detached layer metadata after validating ordinary page resources and markers.</summary>
    public PdfOptionalContent GetOptionalContent(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfOptionalContent> pending;
        try { pending = ReadOptionalContentCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous optional-content inspection suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits source reads and returns independently owned layer metadata.</summary>
    public Task<PdfOptionalContent> GetOptionalContentAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfOptionalContent> pending;
        try { pending = ReadOptionalContentCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfOptionalContent> ReadOptionalContentCore(bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? "GetOptionalContentAsync" : "GetOptionalContent";
        var retained = budget.StorageCheckpoint;
        long newTokenBytes = 0;
        object? identity = optionalContentIdentity;
        BlankPageParser? parser = null;
        PdfOptionalContent? candidate = null;
        Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Begin(token, operation); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            parser.SelectOptionalContentInventory();
            if (asynchronous) await parser.ParseAsync().ConfigureAwait(false);
            else parser.Parse();
            candidate = parser.FinishOptionalContentInventory();
            if (identity is null)
            {
                budget.Storage(24); budget.Work(1);
                identity = new object(); newTokenBytes = 24;
            }
            candidate.BindIdentity(identity);
            var limits = budget.Limits;
            candidate.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups,
                limits.MaxOptionalContentMemberships, limits.MaxOptionalContentConfigurations,
                limits.MaxOptionalContentNodes, limits.MaxOptionalContentDepth,
                limits.MaxOptionalContentTextBytes);
            budget.Check(); return candidate;
        }
        catch (Exception error) { primary = error; candidate = null; identity = null; throw; }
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
                parser = null; candidate = null;
                if (primary is not null) identity = null;
                budget.RestoreStorage(checked(retained + (primary is null ? newTokenBytes : 0)));
                try
                {
                    if (primary is null)
                    {
                        try { budget.Check(); }
                        catch
                        {
                            identity = null; budget.RestoreStorage(retained); throw;
                        }
                        // Nothing that can fail follows token publication under the document guard.
                        optionalContentIdentity ??= identity;
                        budget.KeepOptionalContentIdentity();
                    }
                }
                finally { primary = null; identity = null; Exit(); }
            }
        }
    }
}
