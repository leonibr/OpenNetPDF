using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class AnnotationRetirementSample
{
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using var source = new MemoryStream(Png(), false);
        var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 4096, MaxDimension = 8,
            MaxPixels = 64, MaxChunks = 8, MaxDecodedBytes = 4096, MaxInflatedBytes = 4096 };
        return asynchronous ? await builder.AddPngAsync(source, options, token).ConfigureAwait(false)
            : builder.AddPng(source, options, token);
    }

    // Fixed original 1x1 RGBA source with actual alpha; no external image input.
    private static byte[] Png()
    {
        using var output = new MemoryStream(); output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var header = new byte[13]; BinaryPrimitives.WriteUInt32BigEndian(header, 1);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(4), 1); header[8] = 8; header[9] = 6; Chunk("IHDR", header);
        using var payload = new MemoryStream();
        using (var zlib = new ZLibStream(payload, CompressionLevel.SmallestSize, true)) zlib.Write(new byte[] { 0, 30, 140, 220, 190 });
        Chunk("IDAT", payload.ToArray()); Chunk("IEND", []); return output.ToArray();
        void Chunk(string name, byte[] data)
        {
            Span<byte> number = stackalloc byte[4]; BinaryPrimitives.WriteUInt32BigEndian(number, (uint)data.Length); output.Write(number);
            byte[] tag = Encoding.ASCII.GetBytes(name); output.Write(tag); output.Write(data); uint crc = uint.MaxValue;
            foreach (byte b in tag) Step(b); foreach (byte b in data) Step(b);
            BinaryPrimitives.WriteUInt32BigEndian(number, ~crc); output.Write(number);
            void Step(byte b) { crc ^= b; for (int bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xedb88320u : crc >> 1; }
        }
    }

    // Both original Text annotations share the same real normal AP. Repeated
    // page selection also leaves a separate imported page consumer alive.
    private static byte[] Native()
    {
        const string program = "q .8 .4 .1 rg 0 0 m 24 0 l 24 24 l 0 24 l h f Q\n";
        string[] objects = [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 4 0 R /Annots [5 0 R 6 0 R] >>",
            "<< /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Text /P 3 0 R /Rect [30 650 54 674] /NM (target) /F 4 /Name /Note /Contents (Original target comment) /AP << /N 7 0 R >> >>",
            "<< /Type /Annot /Subtype /Text /P 3 0 R /Rect [90 650 114 674] /NM (surviving-native) /F 4 /Name /Note /Contents (Original independent survivor) /AP << /N 7 0 R >> >>",
            "<< /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 24 24] /Resources << >> /Length "
                + program.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + program + "endstream"
        ];
        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new int[objects.Length + 1];
        for (int i = 0; i < objects.Length; i++) {
            offsets[i + 1] = pdf.Length; pdf.Append((i + 1).ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
        }
        int xref = pdf.Length; pdf.Append("xref\n0 ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append("\n0000000000 65535 f \n");
        for (int i = 1; i < offsets.Length; i++) pdf.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(offsets.Length.ToString(CultureInfo.InvariantCulture)).Append(" /Root 1 0 R >>\nstartxref\n")
            .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}
