using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RecoverySample
{
    // Independently authored synthetic references. All physical object offsets are
    // measured before intentionally changing just the named framing/row syntax.
    private static byte[] Fixture(string preset)
    {
        if (preset == "r1-text") return TextFixture();
        using var output = new MemoryStream(new byte[SourceLimit], writable: true);
        output.SetLength(0);
        var offsets = new long[9];
        var signed = preset == "signature";
        var extended = preset == "indeterminate";
        Text(output, "%PDF-1.7\n% Fixed audited recovery sample\n");
        Object(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R" +
            (signed ? " /AcroForm 6 0 R" : extended ? " /Extensions << /AM << /BaseVersion /1.7 /ExtensionLevel 1 >> >>" : "") + " >>");
        Object(output, offsets, 2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 612 792] /Resources << >> >>");
        Object(output, offsets, 3, "<< /Type /Page /Parent 2 0 R /Contents 5 0 R >>");
        Object(output, offsets, 4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 595] /Rotate 90 >>");
        // Direct Length permits the recovery lexer to skip opaque payload exactly.
        const string content = "q\n20 20 m\n100 20 l\n100 80 l\nh\nS\nQ\n";
        Object(output, offsets, 5, "<< /Length " + Number(content.Length) + " >>\nstream\n" + content + "endstream");
        if (signed)
        {
            Object(output, offsets, 6, "<< /Fields [7 0 R] >>");
            Object(output, offsets, 7, "<< /FT /Sig /T (Synthetic signature) /V 8 0 R >>");
            Object(output, offsets, 8, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <> >>");
        }
        else Object(output, offsets, 6, "<< /Title <FEFF004600690078006500640020007200650063006F00760065007200790020007200650066006500720065006E00630065> /Author <FEFF004100730068006C006500790020004D006100720071007500650073> >>");

        var size = signed ? 9 : 7;
        var primary = output.Position;
        Text(output, "xref\n0 " + Number(size) + "\n0000000000 65535 f\r\n");
        for (var id = 1; id < size; id++)
        {
            var shortRow = (preset is "r2" or "combined") && id == 3
                || preset == "r2-multiple" && (id is 3 or 4);
            var digits = shortRow ? 9 : preset == "r2-eight-digits" && id == 3 ? 8 : 10;
            Text(output, offsets[id].ToString("D" + Number(digits), CultureInfo.InvariantCulture) + " 00000 n\r\n");
        }
        Text(output, "trailer\n<< /Size " + Number(size) + " /Root 1 0 R" + (signed ? "" : " /Info 6 0 R") + " >>\n");
        var declared = primary + (preset == "r1-minus64" ? 64 : preset == "r1-plus64" ? -64
            : preset == "r1-too-far" ? 65 : preset is "r1" or "signature" or "indeterminate" or "combined" ? 1 : 0);
        Text(output, "startxref\n" + Number(declared) + "\n%%EOF\n");
        if (preset == "history")
        {
            // A valid latest table with a damaged operand does not authorize history repair.
            var latest = output.Position;
            Text(output, "xref\n0 1\n0000000000 65535 f\r\ntrailer\n<< /Size " + Number(size)
                + " /Root 1 0 R /Info 6 0 R /Prev " + Number(primary) + " >>\nstartxref\n" + Number(latest + 1) + "\n%%EOF\n");
        }
        return output.ToArray();
    }

    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static void Text(Stream stream, string value) => stream.Write(Encoding.ASCII.GetBytes(value));
    private static void Object(Stream stream, long[] offsets, int id, string body)
    {
        offsets[id] = stream.Position;
        Text(stream, Number(id) + " 0 obj\n" + body + "\nendobj\n");
    }
}
