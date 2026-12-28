namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    public byte[]? GetXmpMetadata(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<byte[]?> pending;
        try { pending = ReadXmpMetadataCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous metadata reading suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<byte[]?> GetXmpMetadataAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<byte[]?> pending;
        try { pending = ReadXmpMetadataCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<byte[]?> ReadXmpMetadataCore(bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? "GetXmpMetadataAsync" : "GetXmpMetadata";
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; byte[]? candidate = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Begin(token, operation);
            budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            candidate = await parser.InspectXmpMetadata(asynchronous).ConfigureAwait(false);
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
                parser = null; candidate = null; budget.RestoreStorage(retained);
                try { if (primary is null) budget.Check(); }
                finally { primary = null; Exit(); }
            }
        }
    }
}
