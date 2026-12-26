using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAttributesSample
{
    // Original fixed ASCII source. The header and data cells intentionally belong
    // to different root components, so partial assembly needs metadata closure.
    private static byte[] Native(string variant)
    {
        string Stream(string body, string extra = "") => "<< " + extra + " /Length " + Encoding.ASCII.GetByteCount(body).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + body + "endstream";
        bool noHeaders = variant is "no-headers" or "class-collision";
        bool stale = variant == "stale-missing";
        string header = variant is "headers-missing" or "stale-missing" ? "(missing)" : "<0048>";
        string headers = noHeaders ? "" : " /Headers [" + (variant == "headers-empty" ? "" : header + " " + header) + "]";
        string classes = variant == "classes-empty" ? "" : " /C [/Cell 2 /Multi 0]";
        string width = variant == "edge-unresolved" ? "" : " /BorderThickness " + (variant == "class-collision" ? "3" : "2");
        string line = variant == "line-height-auto" ? "/Auto" : variant == "line-height-number" ? "14.5" : "/Normal";
        string layout = "/O /Layout /Placement /Block /SpaceBefore -2 /SpaceAfter 3 /StartIndent -1 /EndIndent 4 /TextIndent -3 /TextAlign /Start"
            + " /BaselineShift 2 /LineHeight " + line + " /TextDecorationColor [0.2 0.3 0.4] /TextDecorationThickness 0 /TextDecorationType /Underline";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R /Lang (en-GB) /StructTreeRoot 9 0 R /MarkInfo << /Marked false /Suspects true >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 6 0 R /StructParents 7 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 7 0 R /StructParents 8 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 8 0 R >>",
            Stream("/TH <</MCID 0>> BDC 30 60 m 100 60 l S EMC\n"),
            Stream("/TD <</MCID 0>> BDC 30 30 m 100 30 l S EMC\n"),
            Stream(""),
            "<< /Type /StructTreeRoot /K [10 0 R 28 0 R 14 0 R 15 0 R 16 0 R 17 0 R 18 0 R 19 0 R] /ClassMap 20 0 R /ParentTree 21 0 R /IDTree 22 0 R /ParentTreeNextKey 9 >>",
            "<< /Type /StructElem /S /Table /P 9 0 R /Lang (en-GB) /T (Data component) /R 2 /A [<< /O /Layout /WritingMode /RlTb >> 2 << /O /Table /Summary (Fixed cross-component header metadata) >> 2] /K [11 0 R] >>",
            "<< /Type /StructElem /S /TR /P 10 0 R /K [13 0 R] >>",
            "<< /Type /StructElem /S /" + (variant == "headers-role" ? "TD" : "TH") + " /P 29 0 R /Pg 3 0 R /ID <0048> /R 2 /A << /O /Table" + (variant == "headers-role" ? "" : " /Scope /Column") + " /RowSpan 2 /ColSpan 1 >> /K 0 >>",
            "<< /Type /StructElem /S /TD /P 11 0 R /Pg 4 0 R /R 2 /A [<< /O /Table /RowSpan 1 /ColSpan 2" + headers + " >> " + (stale ? "1" : "2") + " << /O /Layout /Width 120 /Height /Auto /Padding [1 2 -3 4] /TextAlign /End /BorderStyle [/None /Solid null /Dashed] >> 2]" + classes + " /K 0 >>",
            "<< /Type /StructElem /S /P /P 9 0 R /T (No-page paragraph metadata) /A " + (variant == "attributes-empty" ? "[] /C [] /R 0" : "<< " + layout + " >>") + " /K [] >>",
            "<< /Type /StructElem /S /L /P 9 0 R /A << /O /List /ListNumbering /ProducerNumbering >> /K [] >>",
            "<< /Type /StructElem /S /Div /P 9 0 R /A << /O /Layout /ColumnCount 3 /ColumnGap [4 5] /ColumnWidths [120 130 140 999] >> /K [] >>",
            "<< /Type /StructElem /S /Ruby /P 9 0 R /A << /O /Layout /RubyAlign /Distribute /RubyPosition /Warichu >> /K [] >>",
            "<< /Type /StructElem /S /Figure /P 9 0 R /A << /O /Layout /Placement /Block /BBox [0 0 100 50] /Width /Auto /Height 50 >> /K [] >>",
            "<< /Type /StructElem /S /Span /P 9 0 R /A << /O /Layout /WritingMode /TbRl /GlyphOrientationVertical 90 /LineHeight /Auto >> /K [] >>",
            variant == "classes-empty" ? "<< >>" : "<< /Cell 23 0 R /Unused 24 0 R /Multi [25 0 R 26 0 R] >>",
            "<< /Nums [7 [12 0 R null null] 8 [13 0 R null]] >>",
            "<< /Names [<0048> 12 0 R] >>",
            "<< /O /Layout /BorderColor [[1 0 0] null [0 1 0] [0 0 1]] /BorderStyle /Solid" + width + " /TBorderStyle [/Dotted /Dashed /Solid /Double] /TPadding -2 /BlockAlign /Middle /InlineAlign /Center /Color [0.1 0.2 0.3] /BackgroundColor [0.9 0.8 0.7] >>",
            "<< /O /Layout /Width /Auto /Height 44 /BBox [0 0 5 5] /ColumnGap 4 /ColumnWidths [] >>",
            "<< /O /Layout /TextAlign /Center >>",
            "<< /O /List /ListNumbering /Decimal >>",
            "null",
            "<< /Type /StructElem /S /Table /P 9 0 R /Lang (en-GB) /T (Header-only component on excluded page) /K [29 0 R] >>",
            "<< /Type /StructElem /S /TR /P 28 0 R /K [12 0 R] >>"
        ];
        if (variant == "attribute-owner") objects[13] = objects[13].Replace("/O /Layout", "/O /PrintField", StringComparison.Ordinal);
        if (variant == "attribute-stream") objects[13] = objects[13].Replace("/A << " + layout + " >>", "/A 27 0 R", StringComparison.Ordinal);
        if (variant == "attribute-stream") objects[26] = Stream("", "/O /Layout");
        if (variant == "unknown-property") objects[13] = objects[13].Replace("/O /Layout", "/O /Layout /FutureProperty 1", StringComparison.Ordinal);
        if (variant == "bad-revision") objects[12] = objects[12].Replace("/R 2", "/R -1", StringComparison.Ordinal);
        if (variant is "revision-freshness" or "future-revision") objects[12] = objects[12].Replace("/R 2", "/R 1", StringComparison.Ordinal);
        if (variant == "missing-class") objects[12] = objects[12].Replace("/Cell 2", "/Missing 2", StringComparison.Ordinal);
        if (variant == "bad-color") objects[22] = objects[22].Replace("/Color [0.1 0.2 0.3]", "/Color [1.1 0.2 0.3]", StringComparison.Ordinal);
        if (variant == "bad-null-padding") objects[12] = objects[12].Replace("/Padding [1 2 -3 4]", "/Padding [1 null 3 4]", StringComparison.Ordinal);
        if (variant == "precedence") objects[13] = objects[13].Replace("/A << " + layout + " >>", "/A [<< /O /Layout /TextAlign /Start >> << /O /Layout /TextAlign /End >>]", StringComparison.Ordinal);
        if (variant == "user-properties") objects[13] = objects[13].Replace("/A << " + layout + " >>", "/A << /O /UserProperties /P [] >>", StringComparison.Ordinal);
        // Original metadata branches observe inherited declarations separately
        // from each ancestor's local computed border. No expected-result assert.
        if (variant is "thickness-none" or "thickness-hidden-class" or "thickness-mixed" or "thickness-cell") {
            objects[8] = objects[8].Replace("/K [10 0 R", "/K [30 0 R 10 0 R", StringComparison.Ordinal);
            string[] additions;
            if (variant == "thickness-cell") additions = [
                "<< /Type /StructElem /S /Table /P 9 0 R /Pg 4 0 R /T (Cell inheritance: declared width through default None ancestors) /A << /O /Layout /BorderThickness 4 /TBorderStyle /Hidden >> /K [31 0 R] >>",
                "<< /Type /StructElem /S /TR /P 30 0 R /K [32 0 R] >>",
                "<< /Type /StructElem /S /TD /P 31 0 R /T (Cell Solid fallback consumes selected ancestor width) /A << /O /Layout /TBorderStyle /Solid >> /K [33 0 R] >>",
                "<< /Type /StructElem /S /Span /P 32 0 R /T (Further Solid descendant) /A << /O /Layout /BorderStyle /Solid >> /K [] >>"
            ];
            else if (variant == "thickness-mixed") additions = [
                "<< /Type /StructElem /S /Div /P 9 0 R /Pg 4 0 R /T (Mixed declaration with a known no-edge) /A << /O /Layout /BorderThickness [4 null 6 8] /BorderStyle [/None /Hidden /Solid null] >> /K [31 0 R] >>",
                "<< /Type /StructElem /S /P /P 30 0 R /T (Solid child consumes selected mixed declaration) /A << /O /Layout /BorderStyle /Solid >> /K [32 0 R 33 0 R] >>",
                "<< /Type /StructElem /S /Span /P 31 0 R /T (Grandchild computes its own mixed styles) /A << /O /Layout /BorderStyle [/Solid /Hidden null /Solid] >> /K [] >>",
                "<< /Type /StructElem /S /Span /P 31 0 R /T (Local width overrides inheritance) /A << /O /Layout /BorderThickness 9 /BorderStyle /Solid >> /K [] >>",
                "<< /Type /StructElem /S /Div /P 9 0 R /Pg 4 0 R /T (Unspecified width with mixed local styles) /A << /O /Layout /BorderStyle [/None /Solid null /Hidden] >> /K [35 0 R] >>",
                "<< /Type /StructElem /S /P /P 34 0 R /T (Solid child retains unresolved width) /A << /O /Layout /BorderStyle /Solid >> /K [] >>"
            ];
            else {
                bool fromClass = variant == "thickness-hidden-class";
                string attachment = fromClass ? "/C /InheritedThickness"
                    : "/A [<< /O /Layout /BorderThickness 4 /BorderStyle /None >> << /O /Layout /BorderThickness 4 >>]";
                if (fromClass) objects[19] = objects[19].Replace("<< /Cell", "<< /InheritedThickness [<< /O /Layout /BorderThickness 4 /BorderStyle /Hidden >> << /O /Layout /BorderThickness 4 >>] /Cell", StringComparison.Ordinal);
                additions = [
                    "<< /Type /StructElem /S /Div /P 9 0 R /Pg 4 0 R /T (" + (fromClass ? "Class Hidden" : "Direct None") + " ancestor with tied thickness declarations) " + attachment + " /K [31 0 R] >>",
                    "<< /Type /StructElem /S /P /P 30 0 R /T (Solid child inherits declared width) /A << /O /Layout /BorderStyle /Solid >> /K [32 0 R] >>",
                    "<< /Type /StructElem /S /Span /P 31 0 R /T (Solid grandchild inherits same declaration origins) /A << /O /Layout /BorderStyle /Solid >> /K [] >>"
                ];
            }
            if (variant == "thickness-mixed") objects[8] = objects[8].Replace("/K [30 0 R", "/K [30 0 R 34 0 R", StringComparison.Ordinal);
            objects = [.. objects, .. additions];
        }
        var text = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) { offsets[i + 1] = text.Length; text.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        int xref = text.Length; text.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) text.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        text.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
