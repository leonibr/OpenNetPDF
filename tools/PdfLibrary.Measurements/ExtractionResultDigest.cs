using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PdfLibrary;

internal static class ExtractionResultDigest
{
    internal static string Text(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    internal static string Glyphs(PdfPageText page)
    {
        var lines = new StringBuilder();
        foreach (var glyph in page.Glyphs)
        {
            var fields = new List<string> { Integer(glyph.CharacterCode), Integer(glyph.Utf16Start), Integer(glyph.Utf16Length) };
            Point(fields, glyph.Baseline); Point(fields, glyph.Advance); Quad(fields, glyph.MetricQuad);
            fields.Add(Integer(glyph.RenderingMode)); fields.Add(Nullable(glyph.SourceObject));
            fields.Add(Nullable(glyph.SourceGeneration)); fields.Add(Nullable(glyph.SourceOffset));
            lines.AppendJoin('|', fields).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(lines.ToString())));
    }

    internal static string Matches(IReadOnlyList<PdfTextMatch> matches)
    {
        var lines = new StringBuilder();
        foreach (var match in matches)
        {
            var fields = new List<string> { Integer(match.Utf16Start), Integer(match.Utf16Length),
                string.Join(',', match.GlyphIndices.Select(index => Integer(index))) };
            foreach (var quad in match.MetricQuads) Quad(fields, quad);
            lines.AppendJoin('|', fields).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(lines.ToString())));
    }

    private static string Integer(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static string Nullable(long? value) => value.HasValue ? Integer(value.Value) : "null";
    private static void Point(List<string> fields, PdfTextPoint point)
    {
        fields.Add(Math.Round(point.X, 6, MidpointRounding.ToEven).ToString("F6", CultureInfo.InvariantCulture));
        fields.Add(Math.Round(point.Y, 6, MidpointRounding.ToEven).ToString("F6", CultureInfo.InvariantCulture));
    }
    private static void Quad(List<string> fields, PdfTextQuad quad)
    {
        Point(fields, quad.BottomLeft); Point(fields, quad.BottomRight); Point(fields, quad.TopRight); Point(fields, quad.TopLeft);
    }
}
