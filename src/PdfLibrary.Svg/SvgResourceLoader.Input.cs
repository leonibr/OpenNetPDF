namespace PdfLibrary;

internal sealed record SvgResourceBytes(string Identity,string MediaType,byte[] Bytes,string? Charset=null);

// One import's explicit resource authority. References are opaque to this layer;
// it never opens a URI, host path, network connection or system codec.
internal sealed partial class SvgResourceLoader(SvgImportBudget budget,bool asynchronous)
{
    internal partial ValueTask<SvgResourceBytes> Load(string reference,string? referringResource,PdfSvgResourceKind kind);
    internal partial void Enter(string identity);
    internal partial void Exit(string identity);
}
