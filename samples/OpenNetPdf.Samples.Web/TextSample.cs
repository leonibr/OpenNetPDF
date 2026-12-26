using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static class TextSample
{
    internal const string PrintableLatin = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";
    internal const int OutputLimit = 262144;

    internal static byte[] FontBytes(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var resource = typeof(TextSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The fixed sample font is missing.");
        var bytes = new byte[46016];
        var offset = 0;
        while (offset < bytes.Length)
        {
            token.ThrowIfCancellationRequested();
            var read = resource.Read(bytes, offset, Math.Min(1024, bytes.Length - offset));
            if (read == 0) throw new InvalidOperationException("The fixed sample font is truncated.");
            offset += read;
        }
        token.ThrowIfCancellationRequested();
        if (resource.ReadByte() != -1 || Convert.ToHexString(SHA256.HashData(bytes)) !=
            "2901C8DF256648CC2BB2E3AFB381CB8D28E65ED3DBE11DE20695AE4D5FFDEDA9")
            throw new InvalidOperationException("The fixed sample font identity changed.");
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    internal static byte[] Download(PdfContentCompression compression, CancellationToken token, bool stateRecipe = false)
    {
        var fontBytes = FontBytes(token);
        using var source = new MemoryStream(fontBytes, writable: false);
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0);
        using (var builder = PdfDocumentBuilder.Create())
        {
            var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = true }, token);
            if (stateRecipe) DrawStateRecipe(builder, font, token);
            else builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, PrintableLatin, 40m, 700m, 8m, token);
            builder.Save(output, new PdfSaveOptions { ContentCompression = compression, MaxOutputBytes = OutputLimit, LeaveOpen = true }, token);
        }
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    private static void DrawStateRecipe(PdfDocumentBuilder builder, PdfFont font, CancellationToken token)
    {
        var page = builder.AddPage(new PdfPageSize(612, 792));
        for (var row = 0; row < 5; row++)
            page.DrawText(font, PrintableLatin.Substring(row * 19, 19), 40m, 720m - 80m * row, 20m, token);
        page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "H A! (\\)<>", 40m, 700m, 40m, token);
        page.SaveGraphicsState(token);
        page.Transform(2, 0, 0, 2, 10, 20, token);
        page.MoveTo(30, 180, token); page.LineTo(60, 180, token);
        page.LineTo(60, 280, token); page.LineTo(30, 280, token);
        page.ClosePath(token); page.Clip(PdfFillRule.Nonzero, token); page.EndPath(token);
        page.DrawText(font, "H A!", 40m, 200m, 12m, token);
        page.RestoreGraphicsState(token);
        page.MoveTo(20, 20, token); page.LineTo(70, 20, token);
        page.LineTo(70, 70, token); page.LineTo(20, 70, token);
        page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        page.DrawText(font, "After vector", 40m, 100m, 20m, token);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "Shared page font", 40m, 700m, 20m, token);
    }

    internal static void RepertoireRefusal(CancellationToken token)
    {
        using var source = new MemoryStream(FontBytes(token), writable: false);
        using var builder = PdfDocumentBuilder.Create();
        var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = true }, token);
        builder.AddPage(new PdfPageSize(612, 792)).DrawText(font, "\u0300", 40m, 700m, 8m, token);
    }

    internal static void ByteLimit(CancellationToken token)
    {
        using var source = new MemoryStream(FontBytes(token), writable: false);
        using var builder = PdfDocumentBuilder.Create();
        builder.EmbedTrueTypeFont(source, new PdfFontOptions { LeaveOpen = true, MaxInputBytes = 46015 }, token);
    }
}
