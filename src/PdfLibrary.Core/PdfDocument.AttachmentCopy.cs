namespace PdfLibrary;

public sealed partial class PdfDocument
{
    /// <summary>Copies decoded embedded file bytes to an open caller-owned destination.</summary>
    /// <remarks>Discard partial destination output after failure or cancellation. A wrapper over the source's backing storage must not be used.</remarks>
    public PdfAttachmentCopyResult CopyAttachmentTo(string name, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(destination);
        Enter(); ValueTask<PdfAttachmentCopyResult> pending;
        try { pending = CopyAttachmentCore(name, destination, false, cancellationToken); }
        catch { Exit(); throw; }
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment copying suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits decoded attachment reads and caller-destination writes.</summary>
    /// <remarks>Leaves the destination open. Discard partial output after failure or cancellation; never use the source backing storage as the destination.</remarks>
    public Task<PdfAttachmentCopyResult> CopyAttachmentToAsync(string name, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(destination);
        Enter(); ValueTask<PdfAttachmentCopyResult> pending;
        try { pending = CopyAttachmentCore(name, destination, true, cancellationToken); }
        catch { Exit(); throw; }
        return pending.AsTask();
    }

    private async ValueTask<PdfAttachmentCopyResult> CopyAttachmentCore(string name, Stream destination, bool asynchronous, CancellationToken token)
    {
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; Exception? primary = null;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            budget.Begin(token, asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo");
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            if (ReferenceEquals(destination, source) || ReferenceEquals(destination, budget.Source))
                throw new ArgumentException("Destination must not be the document backing source.", nameof(destination));
            budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, budget.OperationName, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            return await parser.CopySourceAttachment(name, destination, asynchronous).ConfigureAwait(false);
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
                parser = null; destination = null!; name = null!; budget.RestoreStorage(retained);
                try { if (primary is null) budget.Check(); }
                finally { primary = null; Exit(); }
            }
        }
    }
}
