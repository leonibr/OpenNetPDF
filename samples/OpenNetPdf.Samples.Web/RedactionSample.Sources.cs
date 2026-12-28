using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionSample
{
    // Original fixed teaching sources. Object numbers, stream lengths and xref
    // positions are assigned by this producer, never discovered by byte scans.
    // No uploaded source, parser, or second redaction implementation is involved.
    private static byte[] Source(string recipe)
    {
        string selected = recipe switch {
            "stroke" => "0.7 0.1 0.2 RG 6 w 1 J 1 j 20 20 m 65 65 l S\n",
            "curve" => "0.7 0.1 0.2 RG 4 w 20 20 m 25 70 60 70 65 20 c S\n",
            "nonuniform" => "q 1.5 0 0 0.5 0 10 cm 0.7 0.1 0.2 RG 4 w 15 30 m 40 70 l S Q\n",
            "reflection" => "q -1 0 0 1 85 0 cm 0.7 0.1 0.2 rg 20 20 40 40 re f Q\n",
            "shear" => "q 1 0.25 0.2 1 0 0 cm 0.7 0.1 0.2 rg 20 20 30 30 re f Q\n",
            "mixed-ctm" => "q 4 w 20 20 m 2 0 0 0.5 0 0 cm 30 60 l 20 100 l S Q\n",
            "save-restore-path" => "q 20 20 m 60 20 l Q 60 60 l h f\n",
            "curve-v" => "4 w 20 20 m 40 65 65 20 v S\n",
            "curve-y" => "4 w 20 20 m 30 65 65 20 y S\n",
            "compound" => "20 20 40 40 re 150 100 30 15 re f*\n",
            "miter-dash" => "q 7 w 2 J 0 j 8 M [6 4] 1 d 15 65 m 40 15 l 65 65 l S Q\n",
            "close-stroke" => "q 5 w 1 J 2 j 20 20 m 60 20 l 40 60 l s Q\n",
            "negative-origin" => "q 1 0 0 1 -100 -80 cm 20 20 40 40 re f Q\n",
            "boundary" => "0.7 0.1 0.2 rg 80 20 20 20 re f\n",
            "clip" => "q 20 20 40 40 re W n 0.7 0.1 0.2 rg 0 0 100 100 re f Q\n",
            "hairline" => "0 w 20 20 m 65 65 l S\n",
            "singular" => "q 0 0 0 1 20 0 cm 20 20 40 40 re f Q\n",
            "tagged" => "/P << /MCID 0 /ActualText (associated teaching replacement) >> BDC 20 20 40 40 re f EMC\n",
            _ => "0.7 0.1 0.2 rg 20 20 40 40 re f\n"
        };
        string program = "% selected-path original program comment\n" + selected
            + (recipe == "negative-origin" ? "0.1 0.3 0.7 rg 20 20 60 40 re f\n" : "0.1 0.3 0.7 rg 150 130 60 40 re f\n");
        bool twoPages = recipe is "shared-program" or "independent-programs";
        bool separate = recipe == "independent-programs";
        var objects = new List<string>();
        int Add(string value) { objects.Add(value); return objects.Count; }
        int catalog = Add(""); int pages = Add("");
        int page = Add(""); int content = Add(StreamObject(program));
        int secondPage = twoPages ? Add("") : 0;
        int secondContent = separate ? Add(StreamObject(program)) : content;
        int structure = recipe == "tagged" ? Add("") : 0;
        int element = structure != 0 ? Add("") : 0;
        int parentTree = structure != 0 ? Add("<< /Nums [0 [" + Reference(element) + "]] >>") : 0;
        string resources = "<< >>", pageEntries = "", catalogEntries = "";
        const string survivor = "0.1 0.3 0.7 rg 150 130 60 40 re f\n";
        if (recipe is "form-root" or "appearance-root")
        {
            int form = Add(StreamObject("0.7 0.1 0.2 rg 20 20 40 40 re f\n",
                "/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Resources << >>"));
            if (recipe == "form-root") {
                resources = "<< /XObject << /Fm " + Reference(form) + " >> >>";
                objects[content - 1] = StreamObject("q /Fm Do Q\n" + survivor);
            }
            else {
                int annotation = Add("<< /Type /Annot /Subtype /Stamp /Rect [10 10 80 80] /P "
                    + Reference(page) + " /F 4 /AP << /N " + Reference(form) + " >> >>");
                pageEntries = " /Annots [" + Reference(annotation) + "]";
            }
        }
        if (recipe == "tiling-root")
        {
            int pattern = Add(StreamObject("0.7 0.1 0.2 rg 20 20 40 40 re f\n",
                "/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 80 80] /XStep 80 /YStep 80 /Resources << >>"));
            resources = "<< /Pattern << /Tile " + Reference(pattern) + " >> >>";
            objects[content - 1] = StreamObject("/Pattern cs /Tile scn 10 10 70 70 re f\n" + survivor);
        }
        if (recipe == "image-root")
        {
            int image = Add(StreamObject("FF0000 00FF00 0000FF FFFFFF>\n",
                "/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /ASCIIHexDecode"));
            resources = "<< /XObject << /Image " + Reference(image) + " >> >>";
            objects[content - 1] = StreamObject("q 40 0 0 40 20 20 cm /Image Do Q\n" + survivor);
        }
        if (recipe == "hidden-root")
        {
            int group = Add("<< /Type /OCG /Name (Hidden teaching paths) >>");
            resources = "<< /Properties << /Hidden " + Reference(group) + " >> >>";
            catalogEntries = " /OCProperties << /OCGs [" + Reference(group) + "] /D << /Order ["
                + Reference(group) + "] /BaseState /ON /OFF [" + Reference(group) + "] >> >>";
            objects[content - 1] = StreamObject("/OC /Hidden BDC 20 20 40 40 re f EMC\n" + survivor);
        }
        if (recipe == "metadata-root")
        {
            int metadata = Add(StreamObject("<x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/></x:xmpmeta>\n",
                "/Type /Metadata /Subtype /XML"));
            catalogEntries = " /Metadata " + Reference(metadata);
        }
        if (structure != 0) {
            objects[structure - 1] = "<< /Type /StructTreeRoot /K [" + Reference(element) + "] /ParentTree "
                + Reference(parentTree) + " /ParentTreeNextKey 1 >>";
            objects[element - 1] = "<< /Type /StructElem /S /P /P " + Reference(structure) + " /Pg "
                + Reference(page) + " /K 0 /ActualText (associated teaching replacement) >>";
        }
        objects[catalog - 1] = "<< /Type /Catalog /Pages " + Reference(pages)
            + (structure != 0 ? " /MarkInfo << /Marked true >> /StructTreeRoot " + Reference(structure) : "") + catalogEntries + " >>";
        objects[pages - 1] = "<< /Type /Pages /Kids [" + Reference(page)
            + (twoPages ? " " + Reference(secondPage) : "") + "] /Count " + (twoPages ? "2" : "1") + " >>";
        string box = recipe == "negative-origin" ? "/MediaBox [-120 -90 120 90]"
            : recipe == "nonzero-origin" ? "/MediaBox [10 10 250 190] /CropBox [100 90 240 180]"
            : recipe == "outside-crop" ? "/MediaBox [0 0 240 180] /CropBox [100 90 240 180]" : "/MediaBox [0 0 240 180]";
        string Page(int stream) => "<< /Type /Page /Parent " + Reference(pages) + " " + box
            + (recipe == "rotation" ? " /Rotate 90" : "") + (structure != 0 ? " /StructParents 0" : "")
            + " /Resources " + resources + pageEntries + " /Contents " + Reference(stream) + " >>";
        objects[page - 1] = Page(content); if (twoPages) objects[secondPage - 1] = Page(secondContent);
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Count + 1];
        for (int at = 0; at < objects.Count; at++)
        {
            offsets[at + 1] = text.Length;
            text.Append((at + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n")
                .Append(objects[at]).Append("\nendobj\n");
        }
        int xref = text.Length;
        text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int at = 1; at < offsets.Length; at++)
            text.Append(offsets[at].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture))
            .Append(" /Root ").Append(Reference(catalog)).Append(" >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        if (text.Length > 65536) throw new InvalidOperationException("The original redaction teaching source exceeds its cap.");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
    private static string Reference(int number) => number.ToString(CultureInfo.InvariantCulture) + " 0 R";
    private static string StreamObject(string program, string entries = "") => "<< /Length "
        + Encoding.ASCII.GetByteCount(program).ToString(CultureInfo.InvariantCulture) + " " + entries + " >>\nstream\n" + program + "endstream";
}
