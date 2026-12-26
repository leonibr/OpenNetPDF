using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTextSample
{
    internal static readonly string[] Recipes = ["fill", "stroke", "fill-stroke", "invisible",
        "fill-clip", "stroke-clip", "fill-stroke-clip", "clip-only", "spacing", "matrices",
        "composite", "explicit-binding", "metric-origin", "metric-horizontal", "metric-vertical",
        "metric-empty", "metric-nested", "metric-use-last", "metric-vmtx"];
    private const int SourceLimit = 262144;

    internal static async Task<byte[]> FontProgram(bool asynchronous, CancellationToken token)
    {
        using var source = typeof(RasterTextSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
            ?? throw new InvalidOperationException("The licensed rendering font is missing.");
        if (source.Length is < 1 or > 65536) throw new InvalidOperationException("The fixed font exceeds its sample allowance.");
        byte[] bytes = new byte[checked((int)source.Length)];
        if (asynchronous) await source.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        else { token.ThrowIfCancellationRequested(); source.ReadExactly(bytes); }
        return bytes;
    }

    internal static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        if (Array.IndexOf(MetricRecipes, recipe) >= 0) return MetricSource(recipe, token);
        byte[] font = await FontProgram(asynchronous, token).ConfigureAwait(false);
        try {
            int mode = recipe switch {
                "stroke" => 1, "fill-stroke" => 2, "invisible" => 3, "fill-clip" => 4,
                "stroke-clip" => 5, "fill-stroke-clip" => 6, "clip-only" => 7, _ => 0
            };
            string text = recipe switch {
                "spacing" => "BT /F1 22 Tf 2 Tc 5 Tw 85 Tz 3 Ts 24 TL 1 0 0 1 15 130 Tm (PDF PDF) Tj T* [(PDF) -180 (PDF)] TJ (PDF) ' 2 3 (PDF) \" ET\n",
                "matrices" => "q 1 .1 .2 1 0 0 cm BT /F1 32 Tf .9 .25 -.15 1 30 60 Tm (PDF) Tj ET Q\n",
                "composite" => "BT /F1 52 Tf 1 0 0 1 20 70 Tm <E9E0E4> Tj ET\n",
                _ => "BT /F1 52 Tf " + Number(mode) + " Tr 1 0 0 1 20 70 Tm (PDF) Tj ET\n"
            };
            string program = ".15 .45 .75 rg .85 .15 .1 RG 1.5 w\n" + text;
            if (mode >= 4) program += ".9 .6 .1 rg 0 0 240 180 re f\n";
            using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
            var offsets = new List<long> { 0 };
            Write("%PDF-1.7\n");
            Object("<< /Type /Catalog /Pages 2 0 R >>");
            Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>");
            Object("<< /Length " + Number(Encoding.ASCII.GetByteCount(program)) + " >>\nstream\n" + program + "endstream");
            string widths = string.Join(" ", Enumerable.Repeat("600", 224));
            Object("<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 255 /Widths [" + widths + "] /FontDescriptor 6 0 R /ToUnicode " + (recipe == "explicit-binding" ? "7" : "8") + " 0 R >>");
            Object("<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox [-300 -400 1400 1200] /ItalicAngle 0 /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80" +
                (recipe == "explicit-binding" ? "" : " /FontFile2 7 0 R") + " >>");
            if (recipe != "explicit-binding") {
                offsets.Add(output.Position); Write("7 0 obj\n<< /Length " + Number(font.Length) + " /Length1 " + Number(font.Length) + " >>\nstream\n");
                output.Write(font); Write("\nendstream\nendobj\n");
            }
            const string mapping = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /AMRenderingText def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n7 beginbfchar\n<20> <0020>\n<44> <0044>\n<46> <0046>\n<50> <0050>\n<E0> <00E0>\n<E4> <00E4>\n<E9> <00E9>\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n";
            Object("<< /Length " + Number(Encoding.ASCII.GetByteCount(mapping)) + " >>\nstream\n" + mapping + "endstream");
            long xref = output.Position;
            Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
            token.ThrowIfCancellationRequested(); return output.ToArray();

            void Object(string body) {
                token.ThrowIfCancellationRequested(); offsets.Add(output.Position);
                Write(Number(offsets.Count - 1) + " 0 obj\n" + body + "\nendobj\n");
            }
            void Write(string value) => output.Write(Encoding.ASCII.GetBytes(value));
        }
        finally { Array.Clear(font); }
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
}
