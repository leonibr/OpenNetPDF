using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private IEnumerable<string> ParagraphCommandFragments(ParagraphPaint paint, Action<long> charge, bool admission = false,
        bool includeActualText = true, int firstGlyph = 0, int? glyphCount = null)
    {
        string Number(decimal value) { charge(64); return decimal.Round(value, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture); }
        if (includeActualText)
        {
            yield return "/Span << /ActualText <FEFF";
            foreach (var unit in paint.ActualTextOverride??paint.LogicalText) { charge(4); yield return ((ushort)unit).ToString("X4", CultureInfo.InvariantCulture); }
            yield return "> >> BDC\n";
        }
        int count = glyphCount ?? paint.Glyphs.Length;
        if (firstGlyph < 0 || count < 0 || count > paint.Glyphs.Length - firstGlyph) throw new InvalidOperationException("Paragraph glyph range differs.");
        if (count != 0)
        {
            var codes = admission ? null : ParagraphCodesFor(paint, charge);
            yield return "q\nBT\n"+paint.RenderMode.ToString(CultureInfo.InvariantCulture)+" Tr\n0 Tc\n0 Tw\n100 Tz\n0 Ts\n";
            for (var i = firstGlyph; i < firstGlyph + count; i++)
            {
                charge(1); var glyph = paint.Glyphs[i];
                yield return "/" + (glyph.ResourceKey ?? "F" + glyph.Use.Id.ToString(CultureInfo.InvariantCulture)) + " " + Number(paint.GlyphSizes?[i] ?? paint.Size) + " Tf\n";
                var matrix=paint.GlyphMatrices?[i];
                yield return (matrix is { } m?Number(m.A)+" "+Number(m.B)+" "+Number(m.C)+" "+Number(m.D):"1 0 0 1")
                    +" " + Number(glyph.X) + " " + Number(glyph.Y) + " Tm\n<";
                charge(4); yield return (admission ? (ushort)1 : codes![i]).ToString("X4", CultureInfo.InvariantCulture);
                yield return "> Tj\n";
            }
            yield return "ET\nQ\n";
        }
        if (includeActualText) yield return "EMC\n";
    }
}
