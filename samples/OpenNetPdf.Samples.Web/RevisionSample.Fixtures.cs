using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RevisionSample
{
    // Original synthetic fixtures, constructed only when requested; no external assets or input.
    // All bodies are fixed; offsets come from actual slab positions, never guessed constants.
    private static MemoryStream Fixture(string preset)
    {
        var output = Slab(FixtureLimit);
        try
        {
            var offsets = new long[16];
            var variant = HasIdentifier(preset);
            var signed = preset is "signed" or "historical-signed";
            Text(output, "%PDF-1.7\n% Synthetic revision sample\n");
            Object(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R" +
                (signed ? " /AcroForm 8 0 R" : preset == "indeterminate"
                    ? " /Extensions << /AM << /BaseVersion /1.7 /ExtensionLevel 1 >> >>" : "") + " >>");
            Object(output, offsets, 2, "<< /Type /Pages /Kids [7 0 R 4 0 R] /Count 2 /MediaBox [0 0 612 792] /Resources << >> >>");
            const string page = "<< /Type /Page /Parent 7 0 R /Rotate 0 >>";
            // Match the reader's admitted BOM UTF-16BE Info profile in ordinary and compressed objects.
            const string info = "<< /Title <FEFF004F0072006900670069006E0061006C002000730079006E00740068006500740069006300200049006E0066006F002000720065007400610069006E0065006400200069006E0020007000720065006600690078> /Author <FEFF004100730068006C006500790020004D006100720071007500650073> >>";
            if (!variant) Object(output, offsets, 3, page);
            Object(output, offsets, 4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 420 595] /Rotate 0 >>");
            if (!variant) Object(output, offsets, 6, info);
            Object(output, offsets, 7, "<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 1 >>");
            if (signed)
            {
                Object(output, offsets, 8, "<< /Fields [9 0 R] >>");
                Object(output, offsets, 9, "<< /FT /Sig /T (Synthetic signature field) /V 10 0 R >>");
                Object(output, offsets, 10, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <> >>");
            }
            long primary;
            if (variant)
            {
                var header = "3 0 6 " + (Encoding.ASCII.GetByteCount(page) + 1).ToString(CultureInfo.InvariantCulture) + " ";
                var members = header + page + "\n" + info + "\n";
                offsets[8] = output.Position;
                Text(output, "8 0 obj\n<< /Type /ObjStm /N 2 /First " + Encoding.ASCII.GetByteCount(header).ToString(CultureInfo.InvariantCulture)
                    + " /Length " + Encoding.ASCII.GetByteCount(members).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + members + "endstream\nendobj\n");
                offsets[9] = output.Position;
                // Fixed 10-row W[1 8 2] map. Object 5 is permanently retired and outside the free chain.
                var rows = new byte[110];
                for (var id = 0; id < 10; id++)
                {
                    var row = rows.AsSpan(id * 11, 11);
                    if (id is 3 or 6)
                    {
                        row[0] = 2; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], 8);
                        BinaryPrimitives.WriteUInt16BigEndian(row[9..], (ushort)(id == 3 ? 0 : 1));
                    }
                    else if (id is 0 or 5) BinaryPrimitives.WriteUInt16BigEndian(row[9..], 65535);
                    else { row[0] = 1; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], checked((ulong)offsets[id])); }
                }
                var trailer = "/Size 10 /Root 1 0 R /Info 6 0 R /ID [<414D2D66697865642D736F75726365> <414D2D66697865642D736F75726365>]";
                Text(output, "9 0 obj\n<< /Type /XRef " + trailer + " /W [1 8 2] /Index [0 10] /Length 110 >>\nstream\n");
                output.Write(rows); Text(output, "\nendstream\nendobj\n");
                if (preset.StartsWith("hybrid", StringComparison.Ordinal))
                {
                    primary = output.Position;
                    // Omit compressed members from the primary, so it cannot mask supplement type-2 rows.
                    Text(output, "xref\n0 3\n"); Free(output, 0, 65535); InUse(output, offsets[1]); InUse(output, offsets[2]);
                    Text(output, "4 2\n"); InUse(output, offsets[4]); Free(output, 0, 65535);
                    Text(output, "7 3\n"); for (var id = 7; id < 10; id++) InUse(output, offsets[id]);
                    Text(output, "trailer\n<< " + trailer + " /XRefStm " + Number(offsets[9]) + " >>\n");
                }
                else primary = offsets[9];
            }
            else
            {
                var size = signed ? 11 : 8; primary = output.Position;
                Text(output, "xref\n0 " + Number(size) + "\n");
                for (var id = 0; id < size; id++)
                    if (offsets[id] == 0) Free(output, 0, 65535); else InUse(output, offsets[id]);
                Text(output, "trailer\n<< /Size " + Number(size) + " /Root 1 0 R /Info 6 0 R >>\n");
            }
            Eof(output, primary);
            if (preset == "historical-signed")
            {
                // Latest Catalog hides AcroForm; historical Catalog/field/value must still be inspected.
                Object(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R >>");
                var latest = output.Position;
                Text(output, "xref\n1 1\n"); InUse(output, offsets[1]);
                Text(output, "trailer\n<< /Size 11 /Root 1 0 R /Info 6 0 R /Prev " + Number(primary) + " >>\n");
                Eof(output, latest);
            }
            output.Position = 0; return output;
        }
        catch { output.Dispose(); throw; }
    }
    private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static void Text(Stream output, string value) => output.Write(Encoding.ASCII.GetBytes(value));
    private static void Object(Stream output, long[] offsets, int id, string body)
    {
        offsets[id] = output.Position; Text(output, Number(id) + " 0 obj\n" + body + "\nendobj\n");
    }
    private static void InUse(Stream output, long offset)
        => Text(output, offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
    private static void Free(Stream output, long next, int generation)
        => Text(output, next.ToString("D10", CultureInfo.InvariantCulture) + " " + generation.ToString("D5", CultureInfo.InvariantCulture) + " f \n");
    private static void Eof(Stream output, long primary) => Text(output, "startxref\n" + Number(primary) + "\n%%EOF\n");
}
