using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTransparencySample
{
    private static TransparencySample.Result NativeMaskSource(string recipe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        bool clipReuse = recipe == "mask-clip-reuse";
        bool singular = recipe == "alpha-singular-calrgb";
        bool combined = recipe == "combined-fill-stroke";
        string content = ".15 .4 .85 rg 0 0 240 180 re f\n" + (combined
            ? "/Paint gs .9 .2 .1 rg .1 .8 .2 RG 16 w 45 40 150 100 re B\n"
            : clipReuse
                ? "q 20 20 60 60 re W n /Paint gs .9 .2 .1 rg 0 0 240 180 re f Q\n/Paint gs .1 .8 .2 rg 100 20 120 140 re f\n"
                : "q 1 0 0 1 60 60 cm /Paint gs 1 0 0 1 20 0 cm .9 .2 .1 rg -60 -40 180 140 re f Q\n");
        string color = singular
            ? "[/CalRGB << /WhitePoint [.9505 1 1.089] /Gamma [1 1 1] /Matrix [0 0 0 0 0 0 0 0 0] >>]"
            : "/DeviceGray";
        string groupPaint = singular ? "0 0 0 scn" : "1 g";
        if (singular) groupPaint = "/Native cs " + groupPaint;
        using var output = new MemoryStream(new byte[16384], true); output.SetLength(0);
        var offsets = new List<long>(10) { 0 };
        Write("%PDF-1.7\n");
        Object("<< /Type /Catalog /Pages 2 0 R >>");
        Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /ExtGState << /Paint 5 0 R >> >> /Contents 4 0 R >>");
        Stream("", Encoding.ASCII.GetBytes(content));
        Object(combined ? "<< /Type /ExtGState /ca .5 /CA .75 /BM /Multiply /AIS true >>"
            : "<< /Type /ExtGState /SMask 6 0 R /ca .8 /CA .8 /AIS false >>");
        Object("<< /S /Alpha /G 7 0 R /TR 8 0 R >>");
        string box = clipReuse ? "0 0 200 140" : "0 0 80 80";
        Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [" + box + "] /Group << /S /Transparency /CS " + color
            + " /I true /K false >> /Resources << /ExtGState << /Half 9 0 R >> /ColorSpace << /Native " + color + " >> >>",
            Encoding.ASCII.GetBytes("/Half gs " + groupPaint + " " + (clipReuse ? "0 0 200 140" : "0 0 80 80") + " re f\n"));
        if (recipe == "mask-transfer-sampled")
            Stream("/FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 /Order 1 /Encode [0 1] /Decode [0 1]", [51, 204]);
        else if (recipe == "mask-transfer-stitching")
            Object("<< /FunctionType 3 /Domain [0 1] /Range [0 1] /Functions [<< /FunctionType 2 /Domain [0 1] /C0 [.2] /C1 [.4] /N 1 >> << /FunctionType 2 /Domain [0 1] /C0 [.4] /C1 [.8] /N 1 >>] /Bounds [.5] /Encode [0 1 0 1] >>");
        else Object("<< /FunctionType 2 /Domain [0 1] /Range [0 1] /C0 [.2] /C1 [.8] /N 1 >>");
        Object("<< /Type /ExtGState /ca .5 /CA .5 >>");
        long xref = output.Position;
        Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
        token.ThrowIfCancellationRequested();
        return new(output.ToArray(), new {
            recipe, originalNativeSource = true, clipReuse, alphaOnlySingularCalRgb = singular,
            combinedFillStroke = combined, outsideGroupTransfer = .2,
            qualification = "Fixed CPU-authored native input facts, not executed pixel expectations. Mask coordinates are captured before a later translation; transfer maps zero to .2 outside the group. Clip reuse reassigns the same mask after Q restores the clip. Singular CalRGB is used only by an Alpha mask; no color inverse is needed for mask alpha. The combined path uses B with distinct fill/stroke alpha and AIS. No generation or rendering has run."
        });

        void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(Number(offsets.Count - 1) + " 0 obj\n"); }
        void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
        void Stream(string entries, byte[] bytes) {
            Begin(); Write("<< " + entries + " /Length " + Number(bytes.Length) + " >>\nstream\n");
            token.ThrowIfCancellationRequested(); output.Write(bytes); Write("\nendstream\nendobj\n");
        }
        void Write(string value) { token.ThrowIfCancellationRequested(); output.Write(Encoding.ASCII.GetBytes(value)); }
    }
}
