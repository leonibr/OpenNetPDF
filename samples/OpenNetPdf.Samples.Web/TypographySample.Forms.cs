namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    internal static Task<PdfFont> RegisterFormFont(PdfDocumentBuilder builder, string name,
        bool asynchronous, CancellationToken token) => Register(builder, name, asynchronous, token);
}
