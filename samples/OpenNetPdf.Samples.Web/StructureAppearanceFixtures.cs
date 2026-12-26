using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

// Original bounded native inputs for the selected I46 appearance-owner profile.
// Constructing bytes performs no PDF admission, verification or host acquisition.
internal static class StructureAppearanceFixtures
{
    internal static readonly string[] Recipes = ["normal", "owner-absent", "rollover", "down", "all-slots", "states", "inactive-states", "escaped-state", "binary-state", "rollover-states", "down-states", "whole-annotation", "sparse", "link", "widget"];
    internal static readonly string[] Controls = ["wrong-owner", "wrong-inverse", "missing-mcid", "shared-slot", "ordinary-use"];

    internal static byte[] Create(string recipe, bool linkToOtherPage = false, bool linkLocked = false)
    {
        if (Array.IndexOf(Recipes, recipe) < 0 && Array.IndexOf(Controls, recipe) < 0)
            throw new ArgumentOutOfRangeException(nameof(recipe));
        bool states = recipe is "states" or "inactive-states" or "escaped-state" or "binary-state";
        bool secondaryStates = recipe is "rollover-states" or "down-states";
        bool second = states || secondaryStates || recipe is "rollover" or "down" or "all-slots";
        bool third = secondaryStates || recipe == "all-slots";
        bool whole = recipe == "whole-annotation";
        string normal = states
            ? recipe == "escaped-state" ? "<< /A#20B 10 0 R /Off 11 0 R >>"
                : recipe == "binary-state" ? "<< /A#FFB 10 0 R /Off 11 0 R >>" : "<< /On 10 0 R /Off 11 0 R >>"
            : "10 0 R";
        string appearance = "/N " + normal;
        if (recipe is "rollover" or "all-slots") appearance += " /R 11 0 R";
        if (recipe == "down") appearance += " /D 11 0 R";
        if (recipe == "all-slots") appearance += " /D 15 0 R";
        if (secondaryStates) appearance += (recipe == "rollover-states" ? " /R" : " /D") + " << /On 11 0 R /Off 15 0 R >>";
        if (recipe == "shared-slot") appearance += " /R 10 0 R";
        string selection = states ? recipe switch
        {
            "inactive-states" => " /AS /Missing", "escaped-state" => " /AS /A#20B",
            "binary-state" => " /AS /A#FFB", _ => " /AS /On"
        } : "";
        string children = "12 0 R" + (second ? " 13 0 R" : "") + (third ? " 16 0 R" : "") + (whole ? " 14 0 R" : "");
        string firstInverse = recipe == "wrong-inverse" ? "7 0 R" : "12 0 R";
        string inverse = "20 [" + (recipe == "sparse" ? "null null " : "") + firstInverse + " null]";
        if (second) inverse += " 21 [13 0 R]";
        if (third) inverse += " 22 [16 0 R]";
        if (whole) inverse += " 23 14 0 R";
        int mcid = recipe == "sparse" ? 2 : 0;
        string owner = recipe == "owner-absent" ? "" : " /StmOwn " + (recipe == "wrong-owner" ? "4" : "9") + " 0 R";
        string resources = recipe == "ordinary-use" ? "<< /XObject << /AP 10 0 R >> >>" : "<< >>";
        string pageContent = recipe == "ordinary-use" ? "q /AP Do Q\n" : "";

        bool widget = recipe == "widget", link = recipe == "link";
        string[] objects = new string[widget ? 18 : 16];
        objects[0] = "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 5 0 R /Lang (en-GB) /MarkInfo << /Marked false >>"
            + (widget ? " /AcroForm 17 0 R" : "") + " >>";
        objects[1] = "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>";
        objects[2] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources " + resources + " /Annots [9 0 R] /Contents 6 0 R >>";
        objects[3] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>";
        objects[4] = "<< /Type /StructTreeRoot /K [7 0 R] /ParentTree 8 0 R /ParentTreeNextKey 24 >>";
        objects[5] = Stream("", pageContent);
        objects[6] = "<< /Type /StructElem /S /Document /P 5 0 R /K [" + children + "] >>";
        objects[7] = "<< /Nums [" + inverse + "] >>";
        string subtype = widget ? "/Subtype /Widget /FT /Tx /T (fixed.field) /V ()"
            : link ? "/Subtype /Link /Dest [" + (linkToOtherPage ? "4" : "3") + " 0 R /Fit] /Border [0 0 0] /H /N" : "/Subtype /Text /Name /Note";
        objects[8] = "<< /Type /Annot " + subtype + " /P 3 0 R /Rect [60 540 160 640] /F "
            + (link && linkLocked ? 132 : 4).ToString(CultureInfo.InvariantCulture)
            + " /Contents (Independent native comment) /AP << " + appearance + " >>" + selection + (whole ? " /StructParent 23" : "") + " >>";
        objects[9] = recipe == "missing-mcid"
            ? Stream("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents 20",
                "q 0.2 0.4 0.7 rg 10 10 m 90 10 l 50 90 l h f Q\n")
            : Appearance(20, mcid);
        objects[10] = second ? Appearance(21, 0) : "null";
        objects[11] = Element(10, mcid, owner);
        objects[12] = second ? Element(11, 0, owner) : "null";
        objects[13] = whole ? "<< /Type /StructElem /S /Annot /P 7 0 R /Pg 3 0 R /K << /Type /OBJR /Pg 3 0 R /Obj 9 0 R >> >>" : "null";
        objects[14] = third ? Appearance(22, 0) : "null";
        objects[15] = third ? Element(15, 0, owner) : "null";
        if (widget)
        {
            objects[16] = "<< /Fields [9 0 R] /DA (/F0 12 Tf 0 g) /DR << /Font << /F0 18 0 R >> >> /NeedAppearances false >>";
            objects[17] = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";
        }
        return Pdf(objects);
    }

    private static string Element(int stream, int mcid, string owner) =>
        "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K << /Type /MCR /Pg 3 0 R /Stm "
        + stream.ToString(CultureInfo.InvariantCulture) + " 0 R" + owner + " /MCID "
        + mcid.ToString(CultureInfo.InvariantCulture) + " >> >>";

    private static string Appearance(int parentKey, int mcid) => Stream(
        "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >> /StructParents "
            + parentKey.ToString(CultureInfo.InvariantCulture),
        "q /P << /MCID " + mcid.ToString(CultureInfo.InvariantCulture)
            + " >> BDC 0.2 0.4 0.7 rg 10 10 m 90 10 l 50 90 l h f EMC Q\n");

    private static string Stream(string entries, string content) =>
        "<< " + entries + " /Length " + Encoding.ASCII.GetByteCount(content).ToString(CultureInfo.InvariantCulture)
            + " >>\nstream\n" + content + "endstream";

    private static byte[] Pdf(string[] objects)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = text.Length;
            text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[i]).Append("\nendobj\n");
        }
        int start = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++)
            text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root 1 0 R >>\nstartxref\n").Append(start.ToString(CultureInfo.InvariantCulture))
            .Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
