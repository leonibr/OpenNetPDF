using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class StructureObjectsSample
{
    // Original fixed sources; offsets are authored here, without a second parser.
    private static byte[] NativeInput(string recipe)
    {
        bool form = recipe == "native-form", multi = recipe is "component-cut" or "id-collision";
        string paint = form ? "/Fm0 Do" : "/Im0 Do";
        string first = "q 100 0 0 100 40 500 cm " + paint + " Q\n/P <</MCID 0>> BDC 30 40 m 80 40 l S EMC\n";
        if (recipe == "overlap") first = "/P <</MCID 0>> BDC q 100 0 0 100 40 500 cm " + paint + " Q 30 40 m 80 40 l S EMC\n";
        string second = multi || recipe == "extra-render" ? "q 100 0 0 100 40 500 cm " + paint + " Q\n" : "";
        string Stream(string header, string data) => "<< " + header + " /Length " + Encoding.ASCII.GetByteCount(data).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + data + "\nendstream";
        string objr = "<< /Type /OBJR /Obj 11 0 R /Pg 3 0 R >>";
        string k = objr + (multi ? " << /Type /OBJR /Obj 11 0 R /Pg 4 0 R >>" : recipe == "duplicate-objr" ? " " + objr : "");
        string inverse = recipe == "inverse-array" ? "[7 0 R]" : recipe == "inverse-owner" ? "8 0 R" : "7 0 R";
        string resources = form ? "/Fm0 11 0 R" : "/Im0 11 0 R";
        var objects = new List<string> {
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /Lang (en-GB) /MarkInfo << /Marked false >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << " + resources + " >> >> /Contents 12 0 R /Annots [10 0 R] /StructParents 7 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << " + resources + " >> >>" + (second.Length == 0 ? "" : " /Contents 14 0 R") + " >>",
            "<< /Type /StructTreeRoot /K [6 0 R] /ParentTree 13 0 R /ParentTreeNextKey 12" + (recipe == "id-collision" ? " /IDTree 15 0 R" : "") + " >>",
            "<< /Type /StructElem /S /Document /P 5 0 R /K [7 0 R 8 0 R 9 0 R]" + (recipe == "id-collision" ? " /ID (AMOBJ)" : "") + " >>",
            "<< /Type /StructElem /S /Figure /P 6 0 R /Pg 3 0 R /Alt (A caller-described fixed graphic) /K [" + k + "] >>",
            "<< /Type /StructElem /S /Annot /P 6 0 R /Pg 3 0 R /K << /Type /OBJR /Obj 10 0 R >> >>",
            "<< /Type /StructElem /S /P /P 6 0 R /Pg 3 0 R /K 0 >>",
            "<< /Type /Annot /Subtype /Text /Rect [250 650 274 674] /P 3 0 R /F 4 /Contents (A separate native note) /StructParent 11 >>",
            form ? Stream("/Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << >> /StructParent 10", "0 .4 .8 rg 0 0 m 1 0 l .5 1 l h f\n")
                : Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /StructParent 10", "x"),
            Stream("", first),
            "<< /Nums [7 [9 0 R] 10 " + inverse + " 11 8 0 R] >>"
        };
        if (second.Length != 0) objects.Add(Stream("", second));
        if (recipe == "id-collision") objects.Add("<< /Names [(AMOBJ) 6 0 R] >>");
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int i = 0; i < objects.Count; i++) { offsets[i + 1] = text.Length; text.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
