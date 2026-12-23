namespace PdfLibrary;

public sealed partial class PdfDocument
{
    /// <summary>Returns detached logical structure, or null when absent. Stored claims are not a conformance result.</summary>
    public PdfStructure? GetStructure(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfStructure?> pending;
        try { pending = ReadStructureCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous structure reading suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits actual source acquisition and returns detached logical structure, or null when absent.</summary>
    public Task<PdfStructure?> GetStructureAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<PdfStructure?> pending;
        try { pending = ReadStructureCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfStructure?> ReadStructureCore(bool asynchronous, CancellationToken token,
        PdfStructureInspectionAccumulator? inspectionDiagnostics = null)
    {
        string operation = asynchronous ? nameof(GetStructureAsync) : nameof(GetStructure);
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; PdfStructure? candidate = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(token, operation); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            {
                Recovery = recovery is { Records.Length: > 0 } ? recovery : null,
                StructureInspectionDiagnostics = inspectionDiagnostics
            };
            parser.SelectStructureInventory();
            if (asynchronous) await parser.ParseAsync().ConfigureAwait(false);
            else parser.Parse();
            candidate = await parser.InspectStructure(asynchronous).ConfigureAwait(false);
            if (inspectionDiagnostics is { HasIssues: true })
            {
                inspectionDiagnostics.Freeze(budget);
                budget.Storage(64);
                candidate = null;
            }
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
                try { parser?.ClearStructureInventory(); }
                catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                catch (Exception error) { primary = error; throw; }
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
}
