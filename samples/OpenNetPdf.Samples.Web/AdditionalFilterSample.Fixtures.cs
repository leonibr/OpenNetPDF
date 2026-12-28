using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class AdditionalFilterSample
{
    // Original synthetic drawing sources. Encoders below create fixed recipes,
    // not independent decoder oracles. No uploaded data or external resources.
    private static MemoryStream Fixture(string preset)
    {
        // The supported polygon is 36 ASCII bytes. 64 rows supply 2304 literals:
        // all three LZW width transitions, below the 4096-entry saturation boundary.
        var content = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat(preset == "run"
            ? "q 0000000000 0 m 32 0 l 32 48 l 0 48 l h f Q\n"
            : "q 0 0 m 32 0 l 32 48 l 0 48 l h f Q\n", preset is "lzw0-widths" or "lzw1-widths" ? 64 : 1)));
        string filter; string parameters = ""; byte[] encoded;
        if (preset.StartsWith("tiff", StringComparison.Ordinal))
        {
            var bits = int.Parse(preset.AsSpan(4), CultureInfo.InvariantCulture);
            if ((content.Length & 1) != 0) content = [.. content, 32];
            encoded = Lzw(Tiff(content, bits), 1);
            filter = "/LZWDecode";
            parameters = $" /DecodeParms << /Predictor 2 /Colors 1 /BitsPerComponent {bits} /Columns {content.Length * 8 / bits} >>";
        }
        else if (preset.StartsWith("png", StringComparison.Ordinal))
        {
            var predictor = int.Parse(preset.AsSpan(3), CultureInfo.InvariantCulture);
            // Five real drawing rows, using tags 0..4 even for fixed predictor10..14.
            encoded = Lzw(Png(content), 1); filter = "/LZWDecode";
            parameters = $" /DecodeParms << /Predictor {predictor} /Colors 1 /BitsPerComponent 8 /Columns {content.Length} >>";
        }
        else if (preset == "mixed")
        {
            encoded = Encoding.ASCII.GetBytes(Convert.ToHexString(RunLength(Lzw(content, 0))) + ">");
            filter = "[/ASCIIHexDecode /RunLengthDecode /LZWDecode]";
            parameters = " /DecodeParms [null null << /EarlyChange 0 >>]";
        }
        else if (preset == "lzw-special")
        {
            // Space followed by nextFree258 expands to three harmless whitespace
            // bytes before genuine drawing operators. This exercises KwKwK.
            encoded = PackNine([256, 32, 258, .. content.Select(value => (int)value), 257]); filter = "/LZWDecode";
        }
        else if (preset is "lzw-no-clear" or "lzw-padding" or "lzw-trailing")
        {
            // Independently fixed structural controls: clear+EOD=80 40 40;
            // its final six bits must be zero. EOD without clear=80 80.
            encoded = preset switch { "lzw-no-clear" => [0x80, 0x80], "lzw-padding" => [0x80, 0x40, 0x41], _ => [0x80, 0x40, 0x40, 0x00] };
            filter = "/LZWDecode";
        }
        else if (preset.StartsWith("lzw", StringComparison.Ordinal))
        {
            var early = preset.StartsWith("lzw0", StringComparison.Ordinal) ? 0 : 1;
            encoded = Lzw(content, early); filter = "/LZWDecode";
            parameters = " /DecodeParms << /EarlyChange " + early + " >>";
        }
        else if (preset == "unknown") { encoded = [0]; filter = "/AMUnknownCodec"; }
        else
        {
            encoded = RunLength(content); filter = "/RunLengthDecode";
            if (preset == "run-trailing") encoded = [.. encoded, 32];
            if (preset == "run-truncated") encoded = [2, 48];
        }
        var output = Slab(SourceLimit); var offsets = new long[9];
        try
        {
            Text(output, "%PDF-1.7\n% Fixed filter sample\n");
            Obj(output, offsets, 1, "<< /Type /Catalog /Pages 2 0 R" + (preset == "extension"
                ? " /Extensions << /AM << /BaseVersion /1.7 /ExtensionLevel 0 >> >>" : "") + " >>");
            Obj(output, offsets, 2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Obj(output, offsets, 3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>");
            offsets[4] = output.Position;
            Text(output, $"4 0 obj\n<< /Length {encoded.Length} /Filter {filter}{parameters} >>\nstream\n");
            output.Write(encoded); Text(output, "\nendstream\nendobj\n");
            Obj(output, offsets, 5, "<< /Title <FEFF00460069007800650064002000660069006C0074006500720073> >>");
            if (preset == "incomplete")
            {
                // The requested Catalog (object6) lives in object7. Inspection
                // cannot resolve its extension declarations through this unknown codec.
                var catalog = Encoding.ASCII.GetBytes("6 0 << /Type /Catalog /Pages 2 0 R >>");
                offsets[7] = output.Position;
                Text(output, $"7 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {catalog.Length} /Filter /AMUnknownCodec >>\nstream\n");
                output.Write(catalog); Text(output, "\nendstream\nendobj\n");
                offsets[8] = output.Position;
                var rows = new byte[99];
                for (var id = 0; id < 9; id++)
                {
                    var row = rows.AsSpan(id * 11, 11);
                    if (id == 0) BinaryPrimitives.WriteUInt16BigEndian(row[9..], 65535);
                    else if (id == 6) { row[0] = 2; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], 7); }
                    else { row[0] = 1; BinaryPrimitives.WriteUInt64BigEndian(row[1..9], checked((ulong)offsets[id])); }
                }
                Text(output, "8 0 obj\n<< /Type /XRef /Size 9 /Root 6 0 R /Info 5 0 R /W [1 8 2] /Length 99 >>\nstream\n");
                output.Write(rows); Text(output, "\nendstream\nendobj\nstartxref\n" + N(offsets[8]) + "\n%%EOF\n");
            }
            else
            {
                var xref = output.Position;
                Text(output, "xref\n0 6\n0000000000 65535 f \n");
                for (var id = 1; id < 6; id++) Text(output, offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                Text(output, "trailer\n<< /Size 6 /Root 1 0 R /Info 5 0 R >>\nstartxref\n" + N(xref) + "\n%%EOF\n");
            }
            output.Position = 0; return output;
        }
        catch { output.Dispose(); throw; }
    }
    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
    private static void Text(Stream output, string text) => output.Write(Encoding.ASCII.GetBytes(text));
    private static void Obj(Stream output, long[] offsets, int id, string body)
    { offsets[id] = output.Position; Text(output, N(id) + " 0 obj\n" + body + "\nendobj\n"); }
    private static byte[] RunLength(byte[] input)
    {
        var bytes = new List<byte>(input.Length + input.Length / 128 + 2);
        for (var i = 0; i < input.Length;)
        {
            var run = 1; while (run < 128 && i + run < input.Length && input[i + run] == input[i]) run++;
            if (run >= 3) { bytes.Add((byte)(257 - run)); bytes.Add(input[i]); i += run; }
            else
            {
                var count = 1;
                while (count < 128 && i + count < input.Length)
                {
                    var cursor = i + count;
                    if (cursor + 2 < input.Length && input[cursor] == input[cursor + 1] && input[cursor] == input[cursor + 2]) break;
                    count++;
                }
                bytes.Add((byte)(count - 1)); bytes.AddRange(input.AsSpan(i, count).ToArray()); i += count;
            }
        }
        bytes.Add(128); return bytes.ToArray();
    }
    private static byte[] Lzw(byte[] input, int early)
    {
        // Literal-only code packer follows the contract's DECODER timeline, not
        // an optimizing encoder's one-entry-lag threshold. Fixed input is <4096 bytes.
        var bytes = new List<byte>(input.Length * 2); var bits = 0; uint pending = 0;
        void Code(int code, int width)
        {
            pending = (pending << width) | (uint)code; bits += width;
            while (bits >= 8) { bits -= 8; bytes.Add((byte)(pending >> bits)); }
            pending &= bits == 0 ? 0 : (1u << bits) - 1;
        }
        var width = 9; var next = 258; var previous = false; Code(256, width);
        foreach (var value in input)
        {
            Code(value, width);
            if (previous) { next++; if (width < 12 && next + early == 1 << width) width++; }
            previous = true;
        }
        Code(257, width); if (bits != 0) bytes.Add((byte)(pending << (8 - bits))); return bytes.ToArray();
    }
    private static byte[] PackNine(int[] codes)
    {
        var output = new byte[(codes.Length * 9 + 7) / 8]; var position = 0;
        foreach (var code in codes)
            for (var bit = 8; bit >= 0; bit--, position++) output[position / 8] |= (byte)(((code >> bit) & 1) << (7 - position % 8));
        return output;
    }
    private static byte[] Tiff(byte[] row, int bits)
    {
        var encoded = new byte[row.Length]; var previous = 0; var mask = (1 << bits) - 1;
        for (var sample = 0; sample < row.Length * 8 / bits; sample++)
        {
            var value = 0;
            for (var bit = 0; bit < bits; bit++) { var offset = sample * bits + bit; value = (value << 1) | ((row[offset / 8] >> (7 - offset % 8)) & 1); }
            var delta = (value - previous) & mask; previous = value;
            for (var bit = 0; bit < bits; bit++) { var offset = sample * bits + bit; encoded[offset / 8] |= (byte)(((delta >> (bits - 1 - bit)) & 1) << (7 - offset % 8)); }
        }
        return encoded;
    }
    private static byte[] Png(byte[] row)
    {
        var encoded = new byte[5 * (row.Length + 1)];
        for (var tag = 0; tag < 5; tag++)
        {
            var start = tag * (row.Length + 1); encoded[start] = (byte)tag;
            for (var i = 0; i < row.Length; i++)
            {
                int left = i == 0 ? 0 : row[i - 1], up = tag == 0 ? 0 : row[i], corner = tag == 0 || i == 0 ? 0 : row[i - 1];
                var p = left + up - corner; var a = Math.Abs(p - left); var b = Math.Abs(p - up); var c = Math.Abs(p - corner);
                var prediction = tag switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => a <= b && a <= c ? left : b <= c ? up : corner };
                encoded[start + i + 1] = unchecked((byte)(row[i] - prediction));
            }
        }
        return encoded;
    }
}
