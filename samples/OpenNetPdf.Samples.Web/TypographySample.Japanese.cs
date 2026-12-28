namespace OpenNetPdf.Samples.Web;

internal static partial class TypographySample
{
    private static Recipe Japanese() => Single("日本語「こんにちは」。カタカナ 123",
        "japanese", PdfParagraphTextProfile.Japanese);
}
