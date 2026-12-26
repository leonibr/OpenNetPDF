using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAssemblySample
{
    // Original fixed ASCII bytes, not output from the product being demonstrated.
    // One spanning component includes page, shared OBJR, Form and all-state AP domains.
    private static byte[] Native(string variant = "plain")
    {
        string Stream(string body, string entries = "") => "<< " + entries + " /Length "
            + Encoding.ASCII.GetByteCount(body).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + body + "endstream";
        string Form(string body, string entries = "") => Stream(body,
            "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> " + entries);
        string Appearance(int key) => Form("q /P <</MCID 0>> BDC 0.2 0.4 0.7 rg 10 10 m 90 10 l 50 90 l h f EMC Q\n",
            "/StructParents " + key.ToString(CultureInfo.InvariantCulture));
        string Mcr(int stream, int owner = 22) => "<< /Type /MCR /Pg 4 0 R /Stm "
            + stream.ToString(CultureInfo.InvariantCulture) + " 0 R /StmOwn "
            + owner.ToString(CultureInfo.InvariantCulture) + " 0 R /MCID 0 >>";
        string Element(string role, string content, string extra = "") =>
            "<< /Type /StructElem /P 10 0 R /S /" + role + " " + extra + " /K " + content + " >>";
        bool id = variant == "id";
        string language = variant == "language" ? "fr" : "en-GB";
        string mark = variant == "mark" ? "false" : "true";
        string mapped = variant == "role" ? "Span" : "P";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /Lang (" + language + ") /StructTreeRoot 9 0 R /MarkInfo << /Marked false /Suspects " + mark + " >> /AcroForm 28 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Shared 20 0 R /Tagged 21 0 R >> >> /Contents 6 0 R /StructParents 7 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Shared 20 0 R >> >> /Contents 7 0 R /StructParents 8 /Annots [22 0 R 26 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources " + (variant == "unused" ? "<< /XObject << /Unused 21 0 R >> >>" : "<< >>") + " /Contents 8 0 R >>",
            Stream("/P <</MCID 2>> BDC 30 40 m 80 40 l S EMC\n/Shared Do\n/Tagged Do\n"),
            Stream("/P <</MCID 0>> BDC 30 70 m 80 70 l S EMC\n/Shared Do\n"),
            Stream(""),
            "<< /Type /StructTreeRoot /K [10 0 R 31 0 R] /ParentTree 19 0 R /ParentTreeNextKey 28 /RoleMap << /AMRole /" + mapped + " >>" + (id ? " /IDTree 30 0 R" : "") + " >>",
            "<< /Type /StructElem /S /Document /P 9 0 R /Pg 5 0 R /Lang (" + language + ") /T (Spanning component)" + (id ? " /ID <00414D>" : "") + " /K [11 0 R 12 0 R 13 0 R 14 0 R 15 0 R 16 0 R 17 0 R 18 0 R 29 0 R 32 0 R] >>",
            Element("AMRole", "[<< /Type /MCR /Pg 3 0 R /MCID 2 >> << /Type /MCR /Pg 4 0 R /MCID 0 >>]", "/T (Source logical order is page zero then page one)"),
            Element("P", "[]", "/Pg 5 0 R /T (Originally empty branch retained) /ActualText (Metadata is retained even when its page is excluded)"),
            Element("Figure", "[<< /Type /OBJR /Pg 3 0 R /Obj 20 0 R >> << /Type /OBJR /Pg 4 0 R /Obj 20 0 R >>]", "/Alt (One shared triangular object)"),
            Element("P", "<< /Type /MCR /Pg 3 0 R /Stm 21 0 R /MCID 0 >>", "/Pg 3 0 R /T (Ordinary Form domain)"),
            Element("P", Mcr(23), "/Pg 4 0 R /T (Normal AP domain)"),
            Element("P", Mcr(24), "/Pg 4 0 R /T (Rollover AP domain)"),
            Element("P", Mcr(25), "/Pg 4 0 R /T (Down AP domain)"),
            Element("Annot", "<< /Type /OBJR /Pg 4 0 R /Obj 22 0 R >>", "/Pg 4 0 R /T (Whole note independent from its appearance MCIDs)"),
            "<< /Nums [7 [null null 11 0 R null null] 8 [11 0 R null] 20 13 0 R 21 [14 0 R null null] 22 [15 0 R] 23 [16 0 R null] 24 [17 0 R] 25 [29 0 R null] 26 18 0 R 27 32 0 R] >>",
            Form("10 10 m 90 10 l 50 90 l h f\n", "/StructParent 20"),
            Form("/P <</MCID 0>> BDC 20 20 m 80 80 l S EMC\n", "/StructParents 21"),
            "<< /Type /Annot /Subtype /Text /P 4 0 R /Rect [60 540 160 640] /F 4 /Name /Note /Contents (Independent annotation comment) /StructParent 26 /AP << /N 23 0 R /R 24 0 R /D 25 0 R >> >>",
            Appearance(22), Appearance(23), Appearance(24),
            "<< /Type /Annot /Subtype /Widget /P 4 0 R /Rect [200 540 300 640] /F 4 /FT /Sig /T (unsigned-fixed) /StructParent 27 /AP << /N 27 0 R >> >>",
            Appearance(25),
            "<< /Fields [26 0 R] /SigFlags 1 >>",
            Element("Form", Mcr(27, 26), "/Pg 4 0 R /T (Unsigned widget AP domain)"),
            id ? "<< /Names [<00414D> 10 0 R] >>" : "null",
            "<< /Type /StructElem /S /P /P 9 0 R /Lang (" + language + ") /T (Independent no-page root retained once) /K [] >>",
            Element("Form", "<< /Type /OBJR /Pg 4 0 R /Obj 26 0 R >>", "/Pg 4 0 R /T (Whole widget independent from its appearance MCID)")
        ];
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) {
            offsets[i + 1] = text.Length;
            text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int start = text.Length; text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(start.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
