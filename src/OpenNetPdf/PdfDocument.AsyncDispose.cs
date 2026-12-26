namespace OpenNetPdf;

public sealed partial class PdfDocument : IAsyncDisposable
{
    private const long AsyncReaderDisposeStorage = 2048;

    public ValueTask DisposeAsync()
    {
        Enter(); // Detected overlap is a synchronous usage error, with no queued cleanup.
        AsyncReaderDisposal? cleanup = null;
        var transferred = false;
        var reserved = false;
        try
        {
            if (disposed) return ValueTask.CompletedTask;
            disposed = true;
            pages = [];
            documentInfo = null;
            var scratch = scratchOwnership;
            if (scratch is null) budget.ReleaseAllStorage();
            else budget.ClearForScratchDisposal();
            if (leaveOpen && scratch is null) return ValueTask.CompletedTask;

            // Storage admission deliberately does not use the last token/deadline/source checks.
            budget.Storage(AsyncReaderDisposeStorage);
            reserved = true;
            if (scratch is not null)
            {
                var scratchResult = DisposeScratchReaderAsync(this, scratch);
                scratchOwnership = null;
                transferred = true;
                return scratchResult;
            }
            cleanup = new AsyncReaderDisposal(this, source);
            var result = DisposeOwnedReaderSourceAsync(cleanup);
            transferred = true;
            return result;
        }
        catch (Exception failure)
        {
            // Preserve the original operation/startup exception through the returned ValueTask.
            return ValueTask.FromException(failure);
        }
        finally
        {
            if (!transferred)
            {
                if (cleanup is not null) cleanup.Finish();
                else
                {
                    try { if (reserved) budget.ReleaseAllStorage(); }
                    finally { Exit(); }
                }
            }
        }
    }

    private sealed class AsyncReaderDisposal(PdfDocument owner, Stream source)
    {
        internal PdfDocument? Owner = owner;
        internal Stream? Source = source;
        private bool finished;

        internal void Finish()
        {
            if (finished) return;
            finished = true;
            var disposing = Owner!;
            Owner = null; Source = null;
            try { disposing.budget.ReleaseAllStorage(); }
            finally { disposing.Exit(); }
        }
    }

    private static async ValueTask DisposeOwnedReaderSourceAsync(AsyncReaderDisposal cleanup)
    {
        try { await cleanup.Source!.DisposeAsync().ConfigureAwait(false); }
        finally { cleanup.Finish(); }
    }

    private static async ValueTask DisposeScratchReaderAsync(PdfDocument owner, ScratchOwnership scratch)
    {
        try { await scratch.DisposeAsync().ConfigureAwait(false); }
        finally { owner.budget.ReleaseAllStorage(); owner.Exit(); }
    }
}
