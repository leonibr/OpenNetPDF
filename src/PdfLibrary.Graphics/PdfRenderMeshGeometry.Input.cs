namespace PdfLibrary;

// Actual native mesh consumer seam. Sampling returns native interpolated channels
// (one function input when present), never converted corner RGB approximations.
internal sealed partial class PdfRenderMeshGeometry : IDisposable
{
    internal static partial PdfRenderMeshGeometry Build(PdfRenderMeshProgram program,PdfRenderMatrix toDevice,
        int width,int height,IPdfRenderBudget budget);
    internal partial bool Sample(double x,double y,Span<double> channels);
    public partial void Dispose();
}
