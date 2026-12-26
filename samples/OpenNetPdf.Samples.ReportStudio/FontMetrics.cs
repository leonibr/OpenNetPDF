using OpenNetPdf;

namespace OpenNetPdf.Samples.Reporting;

internal sealed record FontMetrics(decimal Ascent, decimal Descent, decimal[] Advances, Dictionary<int, decimal> Extended)
{
    internal static FontMetrics[] Read(string assets, IEnumerable<string> fontFiles)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 30_000_000 });
        return fontFiles.Select(file =>
        {
            using var source = File.OpenRead(Path.Combine(assets, "fonts", file));
            var font = builder.EmbedTrueTypeFont(source, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full });
            source.Position = 0;
            return ReadMetrics(builder, font, source);
        }).ToArray();
    }

    internal static FontMetrics ReadImported(SceneFont font, CancellationToken token)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxWorkPerOperation = 30_000_000 });
        using var stream = OpenImported(font);
        var registered = builder.EmbedTrueTypeFont(stream, cancellationToken: token);
        stream.Position = 0;
        return ReadMetrics(builder, registered, stream, token);
    }

    internal static PdfFont RegisterImported(PdfDocumentBuilder builder, SceneFont font, CancellationToken token)
    {
        using var stream = OpenImported(font);
        return builder.EmbedTrueTypeFont(stream, cancellationToken: token);
    }

    internal static MemoryStream OpenImported(SceneFont font)
    {
        if (font is null || !Guid.TryParseExact(font.Id, "D", out _) || string.IsNullOrWhiteSpace(font.Name)
            || font.Name.Length > 100 || font.Name.Any(char.IsControl)
            || font.Data is null || font.Data.Length > 2_700_000)
            throw new ArgumentException("Invalid imported font metadata or font size exceeds 2 MB.");

        byte[] bytes;
        try { bytes = Convert.FromBase64String(font.Data); }
        catch (FormatException) { throw new ArgumentException("Invalid imported font data."); }

        if (bytes.Length is < 12 or > 2_000_000 || bytes[0] != 0 || bytes[1] != 1 || bytes[2] != 0 || bytes[3] != 0)
            throw new ArgumentException("Use a TrueType .ttf font under 2 MB.");

        return new MemoryStream(bytes, writable: false);
    }

    private static FontMetrics ReadMetrics(PdfDocumentBuilder builder, PdfFont font, Stream source, CancellationToken token = default)
    {
        const decimal referenceSize = 1000;
        var line = builder.MeasureText(font, "", referenceSize, token);
        var advances = Enumerable.Range(32, 95)
            .Select(code => builder.MeasureText(font, ((char)code).ToString(), referenceSize, token).Advance)
            .ToArray();
        var extended = new Dictionary<int, decimal>();
        try
        {
            var unicode = builder.EmbedOpenTypeFont(source, cancellationToken: token);
            var widths = builder.MeasureUnicodeGlyphs(unicode, ReportText.Extended, token);
            for (int index = 0; index < widths.Length; index++)
                if (widths[index] is { } width)
                    extended.Add(ReportText.Extended[index], width);
        }
        catch (PdfException error) when (error.Code is "UnsupportedFeature" or "MalformedInput")
        {
            // A font admitted for existing ASCII text may not support Unicode embedding.
        }
        return new FontMetrics(line.Ascent, line.Descent, advances, extended);
    }
}
