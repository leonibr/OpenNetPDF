namespace OpenNetPdf.Samples.Web;

internal static partial class VersionSample
{
    // The known-only BX/EX source is ordinarily importable. Unknown operators
    // have a separate import-admission hold and cannot demonstrate a Save refusal.
    internal static byte[] OptimizationSource(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var source=Fixture("compat-known");
        try{token.ThrowIfCancellationRequested();return source.ToArray();}
        finally{if(source.TryGetBuffer(out var backing))Array.Clear(backing.Array!);}
    }
}
