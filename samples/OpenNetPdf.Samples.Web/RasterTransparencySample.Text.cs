using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTransparencySample
{
    private static TransparencySample.Result NativeTextSource(string recipe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var fontInput = typeof(RasterTransparencySample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The licensed fixed font is missing.");
        if (fontInput.Length > 65536) throw new InvalidOperationException("The fixed font exceeds its allowance.");
        var font = new byte[checked((int)fontInput.Length)]; fontInput.ReadExactly(font);
        bool knockout = recipe != "text-knockout-off";
        string text = recipe == "text-state-changes"
            ? "1 0 0 1 30 90 Tm (A) Tj /Changed gs .9 .2 .1 rg 1 0 0 1 42 90 Tm (A) Tj .1 .8 .2 rg 1 0 0 1 54 90 Tm (A) Tj"
            : "1 0 0 1 30 90 Tm [(A) 450 (A) 450 (A)] TJ";
        string textPaint = recipe == "text-fill-stroke" ? "2 Tr .1 .8 .2 RG 3 w " : "";
        string content = ".15 .4 .85 rg 10 10 220 160 re f\n/Paint gs .9 .2 .1 rg BT /F1 48 Tf " + textPaint + text + " ET\n";
        using var output = new MemoryStream(new byte[131072], true); output.SetLength(0);
        var offsets = new List<long>(10) { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /Font << /F1 5 0 R >> /ExtGState << /Paint 8 0 R /Changed 9 0 R >> >> /Contents 4 0 R >>");
        Stream("", Encoding.ASCII.GetBytes(content));
        Object("<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R >>");
        Object("<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox [-1000 -1000 2000 2000] /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80 /FontFile2 7 0 R >>");
        Stream("/Length1 " + Number(font.Length), font);
        Object("<< /Type /ExtGState /ca .5 /CA .5 /BM /Normal /TK " + (knockout ? "true" : "false") + " >>");
        Object("<< /Type /ExtGState /ca .8 /CA .8 /BM /Multiply >>");
        long xref = output.Position;
        Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new {
            recipe, originalNativeSource = true, knockout,
            font = "Bundled SIL OFL ABeeZee; original program, explicit source PDF width600",
            glyphs = 3, oneTextObject = true, stateChangesInsideText = recipe == "text-state-changes",
            combinedFillStroke = recipe == "text-fill-stroke",
            qualification = "TK is set before BT; the state-changing recipe changes alpha/blend/color inside BT without assigning TK there. Other recipes use TJ450 with font size48 and declared width600 for overlapping A glyphs. Source descriptor metrics are declared input facts, not a measured font oracle. No source or renderer has run."
        });

        void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(Number(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void Stream(string entries, byte[] bytes) {
            Begin(); Write("<< " + entries + " /Length " + Number(bytes.Length) + " >>\nstream\n");
            for (int i = 0; i < bytes.Length; i += 1024) {
                token.ThrowIfCancellationRequested(); output.Write(bytes, i, Math.Min(1024, bytes.Length - i));
            }
            Write("\nendstream\nendobj\n");
        }
        void Write(string value) { token.ThrowIfCancellationRequested(); output.Write(Encoding.ASCII.GetBytes(value)); }
    }
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
