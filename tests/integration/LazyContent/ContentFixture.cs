using System.Globalization;
using System.Text;

namespace OpenNetPdf.Tests;

internal static class ContentFixture
{
    // Copy only the font objects from the repository's ABeeZee fixture.
    internal static byte[] Create(string fixture, int pages, bool damageFirst = false)
    {
        var font = Encoding.Latin1.GetString(File.ReadAllBytes(fixture));
        var objects = new string[2 * pages + 9];
        objects[1] = "<< /Type /Catalog /Pages 2 0 R >>";
        var kids = new StringBuilder();
        for (int i = 5; i <= 10; i++)
        {
            var marker = FormattableString.Invariant($"\n{i} 0 obj\n");
            int start = font.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
            objects[i] = font[start..font.IndexOf("\nendobj", start, StringComparison.Ordinal)];
        }
        for (int i = 0; i < pages; i++)
        {
            int id = i == 0 ? 3 : 9 + 2 * i;
            if (i > 0) kids.Append(' ');
            kids.Append(CultureInfo.InvariantCulture, $"{id} 0 R");
            bool last = i == pages - 1;
            var resources = last ? "/Resources << /Font << /F1 5 0 R >> >> " : "";
            objects[id] = FormattableString.Invariant($"<< /Type /Page /Parent 2 0 R /Contents {id + 1} 0 R {resources}>>");
            var body = "0.25 0.5 0.75 rg 10 10 30 20 re f\n";
            if (last) body += "BT /F1 14 Tf 1 0 0 1 10 70 Tm (H A!) Tj ET\n";
            int length = damageFirst && i == 0 ? 1 : body.Length;
            objects[id + 1] = FormattableString.Invariant($"<< /Length {length} >>\nstream\n{body}endstream");
        }
        objects[2] = FormattableString.Invariant($"<< /Type /Pages /Kids [{kids}] /Count {pages} /MediaBox [0 0 120 120] >>");
        var pdf = new StringBuilder("%PDF-1.7\n");
        var table = new StringBuilder(FormattableString.Invariant($"xref\n0 {objects.Length}\n0000000000 65535 f \n"));
        for (int id = 1; id < objects.Length; id++)
        {
            table.Append(CultureInfo.InvariantCulture, $"{pdf.Length:D10} 00000 n \n");
            pdf.Append(CultureInfo.InvariantCulture, $"{id} 0 obj\n{objects[id]}\nendobj\n");
        }
        int offset = pdf.Length;
        pdf.Append(table).Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length} /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
