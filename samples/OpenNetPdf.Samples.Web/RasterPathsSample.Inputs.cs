using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterPathsSample
{
    private static byte[] Native(string recipe)
    {
        string program = recipe switch {
            "fill-rules" => ".15 .45 .75 rg 10 20 100 140 re 30 50 60 80 re f* .8 .3 .1 rg 130 20 100 140 re 150 50 60 80 re f\n",
            "stroke-styles" => "q .1 .2 .4 RG 7 w 0 J 0 j 5 M 15 20 m 55 65 l 95 20 l S 1 J 1 j [12 6] 3 d 20 90 m 100 140 l 150 90 l S 2 J 2 j [] 0 d 150 20 m 180 65 l 220 20 l S Q\n",
            "clip" => "q 25 25 150 120 re W n .1 .5 .8 rg 0 0 240 180 re f .85 .3 .1 rg 90 70 140 100 re f Q\n",
            "curves" => ".1 .2 .4 RG 4 w 20 40 m 45 170 180 170 220 40 c S .2 .6 .4 rg 30 30 m 60 110 160 110 200 30 c h f\n",
            "transforms" => "q 1 .2 .3 1 5 5 cm 4 w 1 J 1 j [9 4] 2 d 20 20 m 150 20 l 150 80 l S Q q 1.7 0 0 .5 10 85 cm .2 .5 .8 rg 10 10 100 120 re f Q\n",
            "thin-flat-fill" => ".15 .45 .75 rg 20 20 0 120 re f 40 20 140 0 re f 60 60 130 .01 re f 20 160 m 220 160 l f .85 .2 .1 rg 100 100 m h f 120 100 m 120 100 l f 140 100 m f\n",
            "degenerate-strokes" => ".1 .2 .4 RG 12 w 1 J 30 40 m 30 40 l S 60 40 m h S 90 40 m 90 40 l h S 0 J 120 40 m 120 40 l S 2 J [0 18] 0 d 30 100 m 210 100 l S 1 J 30 140 m 210 140 l S\n",
            _ => ".15 .45 .75 rg 20 25 170 65 re f .8 .25 .1 rg 40 110 m 190 110 l 110 160 l h f\n"
        };
        bool offset = recipe == "nonzero-origin";
        if (offset) program = "q 1 0 0 1 10 20 cm\n" + program + "Q\n";
        string box = offset ? "/MediaBox [10 20 250 200] /CropBox [30 40 230 180]" : "/MediaBox [0 0 240 180]";
        string rotation = recipe == "rotation" ? " /Rotate 90" : "";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R " + box + rotation + " /Resources << >> /Contents 4 0 R >>",
            "<< /Length " + Encoding.ASCII.GetByteCount(program).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + program + "endstream"
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) {
            offsets[i + 1] = text.Length; text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[i]).Append("\nendobj\n");
        }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
