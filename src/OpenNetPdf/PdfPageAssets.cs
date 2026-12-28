namespace OpenNetPdf;

/// <summary>A detached page inventory. Source-dependent handles require their original live document.</summary>
public sealed class PdfPageAssets
{
    public int PageIndex { get; }
    public PdfPageInfo PageInfo { get; }
    public IReadOnlyList<PdfAsset> Assets { get; }
    public IReadOnlyList<PdfAssetOccurrence> Occurrences { get; }
    internal PdfPageAssets(int page, PdfPageInfo info, PdfAsset[] assets, PdfAssetOccurrence[] occurrences)
    { PageIndex = page; PageInfo = info; Assets = Array.AsReadOnly(assets); Occurrences = Array.AsReadOnly(occurrences); }
}
