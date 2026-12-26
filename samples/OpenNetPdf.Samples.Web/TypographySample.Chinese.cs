namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    private static Recipe Chinese() => Single("简体中文「你好，世界！」123",
        "chinese", PdfParagraphTextProfile.ChineseSimplified);
}
