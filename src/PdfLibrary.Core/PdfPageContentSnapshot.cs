namespace PdfLibrary;

/// <summary>A detached inventory of ordinary painting occurrences on one page.</summary>
/// <remarks>
/// Elements follow expanded execution order, including repeated Form invocations
/// and hidden content. This is an editing inventory, not a visibility or reading-order result.
/// </remarks>
public sealed class PdfPageContentSnapshot
{
    /// <summary>The page index when this snapshot was created.</summary>
    public int PageIndex { get; }

    /// <summary>The immutable occurrence selections created for this snapshot.</summary>
    public IReadOnlyList<PdfContentElement> Elements { get; }

    // The producer precharges and transfers exclusive ownership of this array.
    internal PdfPageContentSnapshot(int pageIndex, PdfContentElement[] ownedElements)
    {
        PageIndex = pageIndex;
        Elements = Array.AsReadOnly(ownedElements);
    }
}
