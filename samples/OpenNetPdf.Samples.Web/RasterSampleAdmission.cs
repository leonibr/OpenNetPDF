namespace OpenNetPdf.Samples.Web;

public sealed class RasterSampleAdmission
{
    private int active;
    internal bool TryEnter() => Interlocked.CompareExchange(ref active, 1, 0) == 0;
    internal void Exit() => Volatile.Write(ref active, 0);
}
