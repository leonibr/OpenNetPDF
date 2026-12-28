namespace OpenNetPdf;

// Never expose the partial document or keep the caller's password in this object.
public sealed class PdfDocumentPreview
{
    private Stream? source;
    private readonly PdfOpenOptions limits;
    private readonly PdfPageGeometry[] pages;

    internal PdfDocumentPreview(Stream source, PdfOpenOptions limits, PdfPageGeometry[] pages)
        => (this.source, this.limits, this.pages) = (source, limits, pages);

    public int PageCount => pages.Length;

    public PdfPageInfo GetPageInfo(int pageIndex)
    {
        if ((uint)pageIndex >= (uint)pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        return pages[pageIndex].ToPageInfo(pageIndex);
    }

    public PdfDocument Validate(ReadOnlyMemory<char>? password = null, CancellationToken cancellationToken = default)
        => PdfDocument.ValidatePreview(TakeSource(cancellationToken), limits, password, cancellationToken);

    public Task<PdfDocument> ValidateAsync(ReadOnlyMemory<char>? password = null, CancellationToken cancellationToken = default)
        => PdfDocument.ValidatePreviewAsync(TakeSource(cancellationToken), limits, password, cancellationToken);

    // A second attempt could seek underneath the document returned by the first.
    private Stream TakeSource(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Interlocked.Exchange(ref source, null) ?? throw new InvalidOperationException("Validation already started.");
    }
}
