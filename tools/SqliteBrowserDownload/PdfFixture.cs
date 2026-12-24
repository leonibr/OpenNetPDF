using System.Globalization;
using System.Security.Cryptography;
using System.Text;

internal static class PdfFixture
{
    internal static void Write(Stream output, IncrementalHash hash, long size)
    {
        // A one-page PDF with a deterministic embedded file supplies the bulk.
        // Only the fixed PDF structure and one payload chunk occupy scratch memory.
        var offsets = new long[8];
        WriteBytes("%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n");
        WriteObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(fixture.dat) 6 0 R] >> >> >>");
        WriteObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        WriteObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>");
        WriteObject(4, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        const string contents = "BT /F1 18 Tf 72 720 Td (SQLite streaming fixture) Tj ET\n";
        WriteObject(5, FormattableString.Invariant($"<< /Length {contents.Length} >>\nstream\n{contents}endstream"));
        WriteObject(6, "<< /Type /Filespec /F (fixture.dat) /EF << /F 7 0 R >> >>");

        offsets[7] = output.Position;
        WriteBytes("7 0 obj\n<< /Type /EmbeddedFile /Length ");
        const string afterLength = " >>\nstream\n";
        const string afterPayload = "\nendstream\nendobj\n";
        const int numberWidth = 10;
        long payloadStart = output.Position + numberWidth + afterLength.Length;
        int trailerLength = BuildTrailer(0).Length;
        long payloadSize = size - payloadStart - afterPayload.Length - trailerLength;
        if (payloadSize < 0)
            throw new ArgumentOutOfRangeException(nameof(size));

        WriteBytes(FixedWidth(payloadSize) + afterLength);
        var buffer = new byte[256 * 1024];
        var random = new Random(42);
        for (long remaining = payloadSize; remaining > 0;)
        {
            int count = (int)Math.Min(remaining, buffer.Length);
            var chunk = buffer.AsSpan(0, count);
            random.NextBytes(chunk);
            output.Write(chunk);
            hash.AppendData(chunk);
            remaining -= count;
        }

        WriteBytes(afterPayload);
        WriteBytes(BuildTrailer(output.Position));
        if (output.Position != size)
            throw new InvalidDataException("The generated PDF length did not match the fixture size.");

        void WriteObject(int number, string body)
        {
            offsets[number] = output.Position;
            WriteBytes(FormattableString.Invariant($"{number} 0 obj\n{body}\nendobj\n"));
        }

        string BuildTrailer(long xref)
        {
            var table = new StringBuilder("xref\n0 8\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Length; i++)
                table.Append(FixedWidth(offsets[i])).Append(" 00000 n \n");
            return table.Append("trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n")
                .Append(FixedWidth(xref)).Append("\n%%EOF\n").ToString();
        }

        void WriteBytes(string text)
        {
            byte[] bytes = Encoding.Latin1.GetBytes(text);
            output.Write(bytes);
            hash.AppendData(bytes);
        }

        static string FixedWidth(long value) => value.ToString("D10", CultureInfo.InvariantCulture);
    }
}
