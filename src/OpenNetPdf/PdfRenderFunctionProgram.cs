namespace OpenNetPdf;

internal sealed record PdfRenderFunctionProgram(int Type,int Inputs,int Outputs,
    ReadOnlyMemory<double> Domain,ReadOnlyMemory<double> Range,
    ReadOnlyMemory<double> C0,ReadOnlyMemory<double> C1,double Exponent,
    ReadOnlyMemory<double> Bounds,ReadOnlyMemory<double> Encode,ReadOnlyMemory<double> Decode,
    ReadOnlyMemory<int> Size,int Bits,int Order,ReadOnlyMemory<byte> Samples,
    PdfRenderFunctionProgram[] Children,PdfRenderSource Source)
{
    internal PdfCalculatorProgram? Calculator { get; init; }
}
