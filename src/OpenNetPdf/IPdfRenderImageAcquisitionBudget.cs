namespace OpenNetPdf;

// An optional consumer cap, applied to validated source dimensions before any
// pixel-derived decoder/plane allocation. Independent masks are acquisitions;
// intrinsic same-grid alpha belongs to the already-charged main grid.
internal interface IPdfRenderImageAcquisitionBudget
{
    void ImagePixels(long width,long height,PdfRenderSource source);
}
