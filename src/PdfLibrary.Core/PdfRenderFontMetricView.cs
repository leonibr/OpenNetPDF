namespace PdfLibrary;

internal enum PdfRenderVerticalMetricOrigin { Vmtx, Os2Typographic, Hhea }

// Immutable table roles over PdfRenderTrueTypeProgram.Bytes. This view borrows
// that program's lifetime; it owns no copy and cannot escape source execution.
// Fallback values have meaning only when VerticalMetricsValidated is true and
// VerticalOrigin is not Vmtx. An unconsumed vertical role is not a font defect.
internal sealed record PdfRenderFontMetricView(
    int HmtxOffset,int HmtxLength,int HorizontalMetricCount,
    int? VmtxOffset,int? VmtxLength,int? VerticalMetricCount,
    short DefaultAscender,short DefaultDescender,
    PdfRenderVerticalMetricOrigin? VerticalOrigin,ushort HeadFlags,
    bool VerticalMetricsValidated)
{
    internal bool LegacyVerticalProfile => (HeadFlags & 32) != 0;
    internal bool SyntheticVerticalPhantoms => VerticalMetricsValidated && VerticalOrigin != PdfRenderVerticalMetricOrigin.Vmtx;
}
