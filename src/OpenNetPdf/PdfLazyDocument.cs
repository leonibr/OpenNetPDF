namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    private BlankPageParser? lazyIndex;

    private void CheckExecutedPage(PdfPageGeometry[] result, int pageIndex)
    {
        if (lazyIndex is not null)
        {
            if (result.Length != 1 || !lazyIndex.MatchesSelection(result[0], pageIndex)) throw budget.Malformed();
        }
        else if (result.Length != pages.Length || !SamePageGeometry(result[pageIndex], pages[pageIndex]))
            throw budget.Malformed();
    }

    public static PdfLazyDocument OpenLazy(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var limits = PreparePreview(source, options, cancellationToken);
        using var security = PdfSecurityOpening.CreateForSource(options ?? limits, limits, cancellationToken, "Open", source);
        var lazy = new PdfLazyDocument(source, limits, false);
        OpenCore(source, limits, cancellationToken, securityOpening: security, preview: true, lazy: lazy);
        return lazy;
    }

    public static async Task<PdfLazyDocument> OpenLazyAsync(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var limits = PreparePreview(source, options, cancellationToken);
        using var security = PdfSecurityOpening.CreateForSource(options ?? limits, limits, cancellationToken, "OpenAsync", source);
        var lazy = new PdfLazyDocument(source, limits, true);
        await OpenClassicAsync(source, limits, cancellationToken, securityOpening: security, preview: true, lazy: lazy)
            .ConfigureAwait(false);
        return lazy;
    }
}

public sealed class PdfLazyDocument : IDisposable
{
    private Stream? source;
    private readonly PdfOpenOptions limits;
    private readonly bool asynchronous;
    private PdfDocument? owner;
    private BlankPageParser? parser;
    private int active;

    internal PdfLazyDocument(Stream source, PdfOpenOptions limits, bool asynchronous)
        => (this.source, this.limits, this.asynchronous) = (source, limits, asynchronous);

    internal void Attach(PdfDocument owner, BlankPageParser parser)
        => (this.owner, this.parser, PageCount) = (owner, parser, parser.LazyPageCount);

    public int PageCount { get; private set; }

    public PdfPageInfo GetPageInfo(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (asynchronous) throw new InvalidOperationException("Use GetPageInfoAsync for an asynchronous reader.");
        var result = ReadPageAsync(pageIndex, cancellationToken);
        if (!result.IsCompleted) throw new InvalidOperationException("Synchronous page lookup suspended.");
        return result.GetAwaiter().GetResult();
    }

    public ValueTask<PdfPageInfo> GetPageInfoAsync(int pageIndex, CancellationToken cancellationToken = default)
    {
        if (!asynchronous) throw new InvalidOperationException("Use GetPageInfo for a synchronous reader.");
        return ReadPageAsync(pageIndex, cancellationToken);
    }

    public PdfPageText GetPageText(int pageIndex, PdfTextExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var pending = BeginContentAsync(pageIndex, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous page selection suspended.");
        var document = pending.GetAwaiter().GetResult();
        try { return document.GetPageText(pageIndex, options, cancellationToken); }
        finally { EndContent(); }
    }

    public async Task<PdfPageText> GetPageTextAsync(int pageIndex, PdfTextExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var document = await BeginContentAsync(pageIndex, true, cancellationToken).ConfigureAwait(false);
        try { return await document.GetPageTextAsync(pageIndex, options, cancellationToken).ConfigureAwait(false); }
        finally { EndContent(); }
    }

    internal async ValueTask<PdfDocument> BeginContentAsync(int pageIndex, bool asyncRead, CancellationToken token)
    {
        if (asynchronous != asyncRead) throw new InvalidOperationException("Match the lazy reader's I/O mode.");
        Enter();
        try
        {
            await SelectPageAsync(pageIndex, token).ConfigureAwait(false);
            parser!.RequireLazyContent();
            return owner!;
        }
        catch { EndContent(); throw; }
    }

    internal void EndContent() => Volatile.Write(ref active, 0);

    private async ValueTask<PdfPageInfo> ReadPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        Enter();
        try { return await SelectPageAsync(pageIndex, cancellationToken).ConfigureAwait(false); }
        finally { EndContent(); }
    }

    private async ValueTask<PdfPageInfo> SelectPageAsync(int pageIndex, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(parser is null, this);
        if ((uint)pageIndex >= (uint)PageCount) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        cancellationToken.ThrowIfCancellationRequested();
        try { return await parser.LazyPageAsync(pageIndex, cancellationToken).ConfigureAwait(false); }
        catch (Exception error)
        {
            try
            {
                if (asynchronous) await parser.ClearAsyncParsingAsync(error).ConfigureAwait(false);
            }
            finally { Release(clearParser: false); }
            throw;
        }
    }

    public PdfDocument Validate(ReadOnlyMemory<char>? password = null, CancellationToken cancellationToken = default)
        => PdfDocument.ValidatePreview(TakeSource(cancellationToken), limits, password, cancellationToken);

    public Task<PdfDocument> ValidateAsync(ReadOnlyMemory<char>? password = null, CancellationToken cancellationToken = default)
        => PdfDocument.ValidatePreviewAsync(TakeSource(cancellationToken), limits, password, cancellationToken);

    private void Enter()
    {
        if (Interlocked.CompareExchange(ref active, 1, 0) != 0)
            throw new InvalidOperationException("A lazy document operation is in progress.");
    }

    private Stream TakeSource(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Enter();
        try
        {
            ObjectDisposedException.ThrowIf(source is null, this);
            var result = source;
            Release();
            return result;
        }
        finally { Volatile.Write(ref active, 0); }
    }

    private void Release(bool clearParser = true)
    {
        try { if (clearParser && asynchronous) parser?.ClearAsyncParsing(); }
        finally
        {
            parser = null;
            source = null;
            owner?.Dispose();
            owner = null;
        }
    }

    public void Dispose()
    {
        Enter();
        try { Release(); }
        finally { Volatile.Write(ref active, 0); }
    }
}
