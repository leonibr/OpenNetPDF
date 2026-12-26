using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class VersionSample
{
    // Original, fixed PDF recipes. Physical offsets are measured during authoring;
    // these are demonstrations, not independent parser/codec conformance oracles.
    private static MemoryStream Fixture(string preset)
    {
        var output = Slab(SourceLimit);
        try
        {
            var offsets = new long[20];
            var info = preset.StartsWith("info-", StringComparison.Ordinal);
            var compatibility = preset.StartsWith("compat-", StringComparison.Ordinal);
            var font = !info && !preset.Contains("mask", StringComparison.Ordinal);
            var header = preset switch
            {
                "v14" or "catalog-upgrade" or "v14-xref" or "v14-mask" or "v14-predictor16" => "1.4",
                "v15" or "v15-xref" or "v15-object" or "v15-predictor16" => "1.5",
                "v16" => "1.6", "v13" or "v13-mask" => "1.3", "future" => "9.9",
                "malformed-version" => "1.x", _ when info => preset == "info-utf8-in-17" ? "1.7" : "2.0",
                _ => "1.7"
            };
            var catalogVersion = preset == "catalog-upgrade" ? " /Version /1.7"
                : preset == "catalog-lower" ? " /Version /1.4" : "";
            Text(output, "%PDF-" + header + "\n% Fixed version and operation recipe\n");
            Obj(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R" + catalogVersion
                + (preset == "signed" ? " /AcroForm 14 0 R" : "")
                + (preset == "info-metadata" ? " /Metadata 12 0 R" : "")
                + (preset == "info-extension" ? " /Extensions << /AM << /BaseVersion /2.0 /ExtensionLevel 1 >> >>" : "") + " >>");
            Obj(output, offsets, 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            var resources = font ? " /Font << /F1 5 0 R >>" : "";
            if (preset.Contains("mask", StringComparison.Ordinal)) resources += " /XObject << /Im1 11 0 R >>";
            if (preset is "compat-form" or "compat-form-cross") resources += " /XObject << /Fm1 11 0 R >>";
            const string pageStart = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources <<";
            var page = pageStart + resources + " >> /Contents " + (preset == "compat-split" ? "[4 0 R 11 0 R]" : "4 0 R") + " >>";
            if (preset != "v15-object") Obj(output, offsets, 3, page);
            const string text = "BT /F1 10 Tf 1 0 0 1 20 150 Tm (H A!) Tj ET\n";
            const string polygon = "q 0 0 m 32 0 l 32 48 l 0 48 l h f Q\n";
            var content = preset switch
            {
                "compat-known" => "BX\n" + text + "EX\n",
                "compat-nested" or "compat-depth" => "BX BX\n" + text + "EX EX\n",
                "compat-unknown" or "compat-operands" => "BX (opaque literal) [1 2 (bounded)] /Example 17 AMOpaque\n" + text + "EX\n",
                "compat-truncated" => "BX 1 AMFirst 2 AMSecond 3 AMThird\n" + text + "EX\n",
                "compat-split" => "BX\n" + text,
                "compat-form" => "BX /Fm1 Do EX\n" + text,
                "compat-form-cross" => "BX /Fm1 Do EX\n",
                "compat-outside" => "1 AMOpaque\n" + text,
                "compat-unclosed" => "BX\n" + text,
                "compat-unmatched" => "EX\n" + text,
                "compat-bad-known" => "BX 1 l EX\n",
                "compat-unsupported" => "BX 0 0 10 10 re EX\n",
                "compat-inline" => "BX BI /W 1 /H 1 ID x EI EX\n",
                _ when info => "",
                _ when preset.Contains("mask", StringComparison.Ordinal) => "q 32 0 0 48 20 20 cm /Im1 Do Q\n",
                _ => text + polygon
            };
            var contentBytes = Encoding.ASCII.GetBytes(content);
            if (preset is "v14-predictor16" or "v15-predictor16")
            {
                // TIFF predictor16, one component, one row; even byte count.
                if ((contentBytes.Length & 1) != 0) contentBytes = [.. contentBytes, 32];
                var difference = new byte[contentBytes.Length];
                ushort previous = 0;
                for (var i = 0; i < contentBytes.Length; i += 2)
                {
                    var current = BinaryPrimitives.ReadUInt16BigEndian(contentBytes.AsSpan(i, 2));
                    BinaryPrimitives.WriteUInt16BigEndian(difference.AsSpan(i, 2), unchecked((ushort)(current - previous)));
                    previous = current;
                }
                StreamObj(output, offsets, 4, "/Filter /FlateDecode /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent 16 /Columns "
                    + N(contentBytes.Length / 2) + " >>", Deflate(difference));
            }
            else StreamObj(output, offsets, 4, "", contentBytes);
            if (font) CopyLicensedFontObjects(output, offsets);
            if (preset.Contains("mask", StringComparison.Ordinal))
            {
                // One RGB pixel with independent one-byte gray soft-mask sample.
                StreamObj(output, offsets, 11, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask 12 0 R /Filter /FlateDecode", Deflate([255, 0, 0]));
                StreamObj(output, offsets, 12, "/Type /XObject /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Filter /FlateDecode", Deflate([128]));
            }
            if (preset == "compat-split") StreamObj(output, offsets, 11, "", "EX\n"u8.ToArray());
            if (preset is "compat-form" or "compat-form-cross")
                StreamObj(output, offsets, 11, "/Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << /Font << /F1 5 0 R >> >>",
                    Encoding.ASCII.GetBytes(preset == "compat-form" ? "BX\n" + text + "EX\n" : "EX\n"));
            if (info)
            {
                Obj(output, offsets, 13, InfoBody(preset));
                if (preset == "info-metadata") StreamObj(output, offsets, 12, "/Type /Metadata /Subtype /XML", "<uninspected/>"u8.ToArray());
            }
            else Obj(output, offsets, 13, "<< /Title <FEFF00460069007800650064002000760065007200730069006F006E> >>");
            if (preset == "signed")
            {
                Obj(output, offsets, 14, "<< /Fields [15 0 R] >>");
                Obj(output, offsets, 15, "<< /FT /Sig /T (Synthetic field) /V 16 0 R >>");
                Obj(output, offsets, 16, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <> >>");
            }
            var xrefStream = preset is "v14-xref" or "v15-xref" or "v15-object";
            long xref;
            if (xrefStream)
            {
                if (preset == "v15-object")
                    StreamObj(output, offsets, 17, "/Type /ObjStm /N 1 /First 4", Encoding.ASCII.GetBytes("3 0 " + page));
                xref = output.Position; offsets[18] = xref;
                var rows = new byte[19 * 11];
                for (var id = 0; id < 19; id++)
                {
                    var row = rows.AsSpan(id * 11, 11);
                    if (id == 3 && preset == "v15-object") { row[0] = 2; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], 17); }
                    else if (offsets[id] != 0) { row[0] = 1; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], checked((ulong)offsets[id])); }
                    else BinaryPrimitives.WriteUInt16BigEndian(row[9..], 65535);
                }
                StreamObj(output, offsets, 18, "/Type /XRef /Size 19 /Root 1 0 R /Info 13 0 R /W [1 8 2] /Index [0 19]", rows);
            }
            else
            {
                xref = output.Position;
                Text(output, "xref\n0 17\n");
                for (var id = 0; id < 17; id++) Text(output, offsets[id] == 0 ? "0000000000 65535 f\r\n"
                    : offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n\r\n");
                Text(output, "trailer\n<< /Size 17 /Root 1 0 R /Info 13 0 R >>\n");
            }
            Text(output, "startxref\n" + N(xref + (preset == "recovered" ? 1 : 0)) + "\n%%EOF\n");
            output.Position = 0; return output;
        }
        catch { output.Dispose(); throw; }
    }

    private static string InfoBody(string preset) => preset switch
    {
        // Literal and hex framing exercise the same selected text-string decoder.
        "info-utf8" or "info-metadata" => "<< /Title <EFBBBF48656C6C6F20F09F9880> /Author (\\357\\273\\277AM) /Subject <EFBBBF> /Keywords <EFBBBFE6BCA2> /Creator <EFBBBF53616D706C65> /Producer <EFBBBF4C696272617279> >>",
        "info-utf8-literal" => "<< /Title (\\357\\273\\277Hello \\360\\237\\230\\200) /Author <EFBBBF414D> /Subject (\\357\\273\\277) /Keywords <EFBBBFE6BCA2> /Creator <EFBBBF53616D706C65> /Producer <EFBBBF4C696272617279> >>",
        "info-utf16" => "<< /Title <FEFF00480065006C006C006F0020D83DDE00> /Author <FEFF0041004D> >>",
        "info-language" => "<< /Title <EFBBBF1B656E5553> >>",
        "info-language16" => "<< /Title <FEFF001B0065006E> >>",
        "info-overlong" => "<< /Title <EFBBBFC0AF> >>",
        "info-surrogate" => "<< /Title <EFBBBFEDA080> >>",
        "info-truncated" => "<< /Title <EFBBBFF09F98> >>",
        "info-too-high" => "<< /Title <EFBBBFF4908080> >>",
        "info-utf16le" => "<< /Title <FFFE4100> >>",
        "info-bare" => "<< /Title (Plain unsupported encoding) >>",
        "info-utf8-in-17" => "<< /Title <EFBBBF4869> >>",
        "info-field" => "<< /Title <EFBBBF41> /Trapped /False >>",
        _ => "<< /Title <EFBBBF41> >>"
    };

    private static void CopyLicensedFontObjects(Stream output, long[] offsets)
    {
        // Reuse original licensed ABeeZee objects from the existing independent
        // I12 fixture. Its notices remain in tests/fixtures/I12 and font assets.
        // This bounded preparation is neither library parsing nor async IO proof.
        using var resource = typeof(VersionSample).Assembly.GetManifestResourceStream("sample-text-literal.pdf")
            ?? throw new InvalidOperationException("The fixed licensed fixture is missing.");
        if (resource.Length is <= 0 or > SourceLimit) throw new InvalidOperationException("The fixed fixture exceeded its envelope.");
        var bytes = new byte[(int)resource.Length]; resource.ReadExactly(bytes);
        for (var id = 5; id <= 10; id++)
        {
            var marker = Encoding.ASCII.GetBytes("\n" + N(id) + " 0 obj\n");
            var start = bytes.AsSpan().IndexOf(marker);
            if (start < 0) throw new InvalidOperationException("The fixed fixture object framing changed.");
            start++;
            var next = id < 10 ? bytes.AsSpan(start).IndexOf(Encoding.ASCII.GetBytes("\n" + N(id + 1) + " 0 obj\n"))
                : bytes.AsSpan(start).IndexOf("\nxref\n"u8);
            if (next < 0) throw new InvalidOperationException("The fixed fixture boundary changed.");
            offsets[id] = output.Position; output.Write(bytes.AsSpan(start, next + 1));
        }
    }
    private static byte[] Deflate(byte[] bytes)
    {
        using var output = Slab(SourceLimit);
        using (var zip = new ZLibStream(output, CompressionLevel.Fastest, true)) zip.Write(bytes);
        return output.ToArray();
    }
    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static void Text(Stream output, string value) => output.Write(Encoding.ASCII.GetBytes(value));
    private static void Obj(Stream output, long[] offsets, int id, string body)
    { offsets[id] = output.Position; Text(output, N(id) + " 0 obj\n" + body + "\nendobj\n"); }
    private static void StreamObj(Stream output, long[] offsets, int id, string dictionary, byte[] bytes)
    {
        offsets[id] = output.Position;
        Text(output, N(id) + " 0 obj\n<< " + dictionary + " /Length " + N(bytes.Length) + " >>\nstream\n");
        output.Write(bytes); Text(output, "\nendstream\nendobj\n");
    }
}
