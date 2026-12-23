namespace PdfLibrary;

internal readonly record struct SvgTextFontSpan(int Start,int Length,PdfFont Font,PdfParagraphTextProfile Profile,bool Kerning=true,ReadOnlyMemory<PdfFont> Fallbacks=default);
internal readonly record struct SvgTextFontMetrics(PdfFont Font,int UnitsPerEm,decimal Ascent,decimal Descent,
    decimal? XHeight,decimal? UnderlinePosition,decimal? UnderlineThickness,decimal? StrikePosition,decimal? StrikeThickness,
    decimal? SubscriptOffset,decimal? SuperscriptOffset);
internal readonly record struct SvgTextShapedGlyph(PdfFont Font,ushort GlyphId,int Start,int Length,byte Level,
    decimal X,decimal Y,decimal Advance,decimal Origin,decimal CellAdvance);
internal sealed record SvgTextShape(SvgTextShapedGlyph[] Glyphs,SvgTextFontMetrics[] Metrics,decimal Advance);
internal readonly record struct SvgNativeTextGlyph(PdfFont Font,ushort GlyphId,int Start,int Length,
    decimal Size,decimal A,decimal B,decimal C,decimal D,decimal X,decimal Y,
    decimal Left,decimal Bottom,decimal Right,decimal Top,bool Empty=false);
internal sealed record SvgNativeTextSource(string LogicalText,ReadOnlyMemory<SvgNativeTextGlyph> Glyphs,bool SuppressActualText=false,
    ReadOnlyMemory<decimal> ObjectBounds=default);
