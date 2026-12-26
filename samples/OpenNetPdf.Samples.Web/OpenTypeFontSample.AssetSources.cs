namespace OpenNetPdf.Samples.Web;

internal static partial class OpenTypeFontSample
{
    internal static async Task<byte[]> AssetSource(string preset, bool asynchronous, CancellationToken token)
    {
        if (preset is not ("cff-regular" or "glyf-regular" or "cff-collection-regular"))
            throw new ArgumentOutOfRangeException(nameof(preset));
        var collection = preset != "cff-regular";
        var cff = preset != "glyf-regular";
        var bytes = collection ? CollectionFixture(cff, false, false, "none", token)
            : ReadAsset("sample-i27-sourcesans-regular.otf", FontLimit, token);
        using var builder = Builder();
        PdfFont font;
        using (var input = new MemoryStream(bytes, writable: false))
        {
            font = collection
                ? asynchronous ? await builder.EmbedOpenTypeCollectionFontAsync(input, 0,
                    new PdfFontCollectionOptions { MaxInputBytes = CollectionLimit, MaxFaces = 2,
                        FontOptions = FontOptions(PdfFontEmbeddingMode.Full) }, token).ConfigureAwait(false)
                    : builder.EmbedOpenTypeCollectionFont(input, 0,
                    new PdfFontCollectionOptions { MaxInputBytes = CollectionLimit, MaxFaces = 2,
                        FontOptions = FontOptions(PdfFontEmbeddingMode.Full) }, token)
                : asynchronous ? await builder.EmbedOpenTypeFontAsync(input, FontOptions(PdfFontEmbeddingMode.Full), token).ConfigureAwait(false)
                    : builder.EmbedOpenTypeFont(input, FontOptions(PdfFontEmbeddingMode.Full), token);
        }
        var page = builder.AddPage(new PdfPageSize(612, 792));
        page.DrawText(font, "First font show", 40, 700, 20, token);
        page.DrawText(font, "Same font resource reused", 40, 650, 16, token);
        using var output = Slab();
        await Save(builder, output, asynchronous, token).ConfigureAwait(false);
        return ((MemoryStream)output).ToArray();
    }
}
