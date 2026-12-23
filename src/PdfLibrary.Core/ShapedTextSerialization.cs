using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private IEnumerable<string> ShapedCommandFragments(VectorCommand command, Action<long> charge, bool admission = false)
    {
        var run = command.Text!; var paint = run.Shaped!; var codes = admission ? run.Codes : ShapedCodesFor(run, charge);
        string Number(decimal value) { charge(64); return decimal.Round(value, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture); }
        charge(128);
        yield return "/Span << /ActualText <FEFF";
        foreach (var unit in paint.LogicalText) { charge(4); yield return ((ushort)unit).ToString("X4", CultureInfo.InvariantCulture); }
        yield return "> >> BDC\nq\nBT\n/";
        yield return run.ResourceKey ?? "F" + run.Use.Id.ToString(CultureInfo.InvariantCulture);
        yield return " " + Number(run.Size) + " Tf\n0 Tr\n0 Tc\n0 Tw\n100 Tz\n0 Ts\n";
        decimal penX = 0, penY = 0;
        for (var i = 0; i < paint.Glyphs.Length; i++)
        {
            charge(1); var glyph = paint.Glyphs[i];
            var x = command.X + (penX + glyph.XOffset) * run.Size / paint.UnitsPerEm;
            var y = command.Y + (penY + glyph.YOffset) * run.Size / paint.UnitsPerEm;
            yield return "1 0 0 1 " + Number(x) + " " + Number(y) + " Tm\n<";
            charge(4); yield return codes[i].ToString("X4", CultureInfo.InvariantCulture);
            yield return "> Tj\n";
            penX = checked(penX + glyph.XAdvance); penY = checked(penY + glyph.YAdvance);
        }
        yield return "ET\nQ\nEMC\n";
    }

    private void EmitShapedTextCommand(VectorCommand command, TextFragment emit, Action<long> charge)
    {
        foreach (var fragment in ShapedCommandFragments(command, charge)) { charge(fragment.Length); emit(fragment); }
    }
}
