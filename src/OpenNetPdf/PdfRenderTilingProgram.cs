namespace OpenNetPdf;

// Guard-owned, fully acquired typed cell execution. Replay performs no I/O and
// calls only the original guarded execution sink, never another PDF parser.
internal sealed record PdfRenderTilingProgram(PdfRenderRectangle Box,PdfRenderMatrix ToPage,
    double XStep,double YStep,int TilingType,PdfRenderCompositeState Inner,
    PdfRenderingIntent Intent,PdfRenderSource Source,Action<PdfRenderMatrix> Replay,
    Action<long> Preflight);
