namespace OpenNetPdf;

// Execution views over one Core-validated, guard-owned ICC payload. Table
// samples remain encoded; no expanded floating point CLUT is manufactured.
internal enum PdfRenderIccCurveKind { Identity,Gamma,Sampled,Parametric }
internal sealed record PdfRenderIccCurve(PdfRenderIccCurveKind Kind,int Function,
    ReadOnlyMemory<double> Parameters,ReadOnlyMemory<byte> Samples,int Count,int Precision);
internal sealed record PdfRenderIccClut(ReadOnlyMemory<int> Grid,int Inputs,int Outputs,
    int Precision,ReadOnlyMemory<byte> Samples);
internal sealed record PdfRenderIccTransform(bool Legacy,bool Legacy8,bool Reverse,
    int Inputs,int Outputs,PdfRenderIccCurve[] InputCurves,PdfRenderIccCurve[] MiddleCurves,
    PdfRenderIccCurve[] OutputCurves,ReadOnlyMemory<double> Matrix,PdfRenderIccClut? Clut);
internal sealed record PdfRenderIccProgram(IccProfileFacts Facts,bool LabPcs,uint ProfileClass,
    ReadOnlyMemory<double> MediaWhite,ReadOnlyMemory<double> ChromaticAdaptation,
    PdfRenderIccCurve[] ModelCurves,ReadOnlyMemory<double> ModelMatrix,
    PdfRenderIccTransform?[] Forward,PdfRenderSource Source)
{
    internal PdfRenderIccTransform?[] Reverse { get; init; }=[];
    internal bool ModelInverse { get; init; }
}
