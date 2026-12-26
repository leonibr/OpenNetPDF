namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    private static Recipe Korean() => Single("한국어「안녕하세요」。漢字 123",
        "korean", PdfParagraphTextProfile.Korean);
}
