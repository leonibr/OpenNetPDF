using System.Globalization;
using System.Text;

namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private void MapInput(string text)
    {
        var hasBase = false; var marks = 0;
        for (var start = 0; start < text.Length;)
        {
            Charge(1); var c = text[start]; int scalar, length;
            if (char.IsHighSurrogate(c))
            {
                if (start + 1 >= text.Length || !char.IsLowSurrogate(text[start + 1])) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
                scalar = char.ConvertToUtf32(c, text[start + 1]); length = 2;
            }
            else { if (char.IsLowSurrogate(c)) throw new ArgumentException("Ill-formed UTF16.", nameof(text)); scalar = c; length = 1; }
            int originalScalar = scalar;
            var control = options.Paragraph ? ParagraphShaping.Nonpainting(scalar) : options.Arabic && scalar is 0x200C or 0x200D;
            bool mark;
            if (options.Paragraph)
            {
                ParagraphAdmission(scalar, control, out mark);
                if (!control && options.RightToLeft)
                {
                    scalar = ParagraphBidi.MirroredScalar(scalar, 1, Charge);
                    if (scalar != originalScalar) ParagraphAdmission(scalar, false, out _);
                }
            }
            else if (options.Arabic)
            {
                if (!ArabicAdmission(scalar, out mark) && scalar is not (0x20 or 0x60C or 0x61B or 0x61F or 0x640 or 0x200C or 0x200D)) throw Unsupported();
            }
            else
            {
                if (!(scalar is >= 0x20 and <= 0x7E or >= 0xA0 and <= 0x24F or >= 0x300 and <= 0x36F or >= 0x1E00 and <= 0x1EFF or >= 0xFB00 and <= 0xFB06)) throw Unsupported();
                var category = Rune.GetUnicodeCategory(new Rune(scalar));
                mark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
            }
            if (mark)
            {
                if (!hasBase) throw Unsupported();
                if (++marks > options.MaxMarksPerCluster) throw Limit("MaxMarksPerCluster");
            }
            else if (!control)
            {
                hasBase = scalar is not (0x20 or 0xA0 or 0x60C or 0x61B or 0x61F); marks = 0;
            }
            if (count >= options.MaxOutputGlyphs) throw Limit("MaxOutputGlyphs");
            var id = control ? (ushort)0 : Map(scalar); if (!control && id == 0) throw MissingGlyph();
            var ccc = ShapingUnicode.CanonicalCombiningClass(scalar, Charge);
            glyphs[count++] = new Glyph { Id = id, Start = start, Length = length,
                Scalar = originalScalar, Identity = ++serial, Ccc = ccc, InputMark = mark,
                Parent = -1, Ligature = -1, Components = 1 };
            start += length;
        }
        // Controls still delimit canonical-ordering segments at this point.
        // Their joining effect is computed before they are removed from painting.
        for (var i = 1; i < count; i++)
        {
            var g = glyphs[i]; if (g.Ccc == 0) continue; var j = i;
            while (j > 0 && glyphs[j - 1].Ccc > g.Ccc)
            { Charge(1); glyphs[j] = glyphs[j - 1]; j--; }
            glyphs[j] = g;
        }
        if (options.Arabic)
        {
            for (var i = 0; i < count; i++)
            {
                var jt = ShapingUnicode.JoiningType(glyphs[i].Scalar, Charge);
                if (jt == ShapingJoiningType.Transparent) continue;
                var prev = i - 1;
                while (prev >= 0 && ShapingUnicode.JoiningType(glyphs[prev].Scalar, Charge) == ShapingJoiningType.Transparent) prev--;
                var next = i + 1;
                while (next < count && ShapingUnicode.JoiningType(glyphs[next].Scalar, Charge) == ShapingJoiningType.Transparent) next++;
                var before = prev >= 0 && ConnectsLeft(ShapingUnicode.JoiningType(glyphs[prev].Scalar, Charge)) && ConnectsRight(jt);
                var after = next < count && ConnectsLeft(jt) && ConnectsRight(ShapingUnicode.JoiningType(glyphs[next].Scalar, Charge));
                glyphs[i].Mask = before ? after ? (byte)4 : (byte)2 : after ? (byte)8 : (byte)1;
            }
        }
        if (options.Arabic || options.Paragraph)
        {
            var target = 0;
            for (var i = 0; i < count; i++)
            { Charge(1); if (!(options.Paragraph ? ParagraphShaping.Nonpainting(glyphs[i].Scalar) : glyphs[i].Scalar is 0x200C or 0x200D)) glyphs[target++] = glyphs[i]; }
            count = target;
        }
    }
    private static bool ConnectsLeft(ShapingJoiningType j) => j is ShapingJoiningType.LeftJoining or ShapingJoiningType.DualJoining or ShapingJoiningType.JoinCausing;
    private static bool ConnectsRight(ShapingJoiningType j) => j is ShapingJoiningType.RightJoining or ShapingJoiningType.DualJoining or ShapingJoiningType.JoinCausing;
}
