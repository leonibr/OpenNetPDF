namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    /// <summary>Reads detached inert metadata without extracting embedded payloads.</summary>
    public IReadOnlyList<PdfAttachmentInfo> GetAttachments(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<IReadOnlyList<PdfAttachmentInfo>> pending;
        try { pending = ReadAttachmentInventoryCore(false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment inspection suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits source metadata reads without extracting embedded payloads.</summary>
    public Task<IReadOnlyList<PdfAttachmentInfo>> GetAttachmentsAsync(CancellationToken cancellationToken = default)
    {
        Enter(); ValueTask<IReadOnlyList<PdfAttachmentInfo>> pending;
        try { pending = ReadAttachmentInventoryCore(true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<IReadOnlyList<PdfAttachmentInfo>> ReadAttachmentInventoryCore(bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? "GetAttachmentsAsync" : "GetAttachments";
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; IReadOnlyList<PdfAttachmentInfo>? candidate = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this); budget.Begin(token, operation); budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            candidate = await parser.InspectAttachments(asynchronous).ConfigureAwait(false);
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
