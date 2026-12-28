using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureSigningSample
{
    internal static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token, int additionalSignatureFields = 0)
    {
        if (additionalSignatureFields is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(additionalSignatureFields));
        token.ThrowIfCancellationRequested();
        if (recipe == "authored")
        {
            using var builder = FormAuthoringSample.Builder();
            builder.AddPage(new(240, 180));
            builder.SetForm(new([new PdfUnsignedSignatureFieldDefinition("Approval"),
                .. Enumerable.Range(2, additionalSignatureFields).Select(index => new PdfUnsignedSignatureFieldDefinition("Approval" + index.ToString(CultureInfo.InvariantCulture)))]), token);
            byte[] backing = new byte[SourceLimit];
            try
            {
                using var output = new MemoryStream(backing, writable: true); output.SetLength(0);
                var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = SourceLimit, Deadline = TimeSpan.FromSeconds(30) };
                if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
                else builder.Save(output, options, token);
                return output.ToArray();
            }
            finally { Array.Clear(backing); }
        }
        if (recipe == "already-signed") return SignatureInventorySample.Source("whole-current", token);
        // Original native teaching syntax, built only for an actual request.
        // The optional appearance already exists; signing must not regenerate it.
        var text = new StringBuilder("%PDF-1.7\n%AM original approval signing input\n");
        var offsets = new int[10 + additionalSignatureFields];
        string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        void Write(string value)
        {
            token.ThrowIfCancellationRequested();
            if (value.Length > SourceLimit - text.Length) throw new InvalidOperationException("The fixed signing input exceeded its cap.");
            text.Append(value);
        }
        void Object(int number, string body)
        { offsets[number] = text.Length; Write(Number(number) + " 0 obj\n" + body + "\nendobj\n"); }
        bool hierarchy = recipe == "hierarchy", widgetless = recipe == "widgetless";
        Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>");
        Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << >> /Contents 4 0 R"
            + (widgetless ? "" : " /Annots [7 0 R]") + " >>");
        const string content = ".9 .94 .98 rg 10 10 220 160 re f\n";
        Object(4, "<< /Length " + Number(content.Length) + " >>\nstream\n" + content + "endstream");
        string extraFields = string.Concat(Enumerable.Range(10, additionalSignatureFields).Select(number => " " + Number(number) + " 0 R"));
        Object(5, "<< /Fields [" + (hierarchy ? "9" : "6") + " 0 R" + extraFields + "] /SigFlags 1 /NeedAppearances false >>");
        Object(6, "<< /FT /Sig /T (Approval)"
            + (hierarchy ? " /Parent 9 0 R" : "") + (widgetless ? "" : " /Kids [7 0 R]")
            + (recipe == "null-value" ? " /V null /DV null" : "")
            + (recipe == "read-only" ? " /Ff 1" : "")
            + (recipe == "seed" ? " /SV << /Filter /Adobe.PPKLite >>" : "")
            + (recipe == "lock" ? " /Lock << /Type /SigFieldLock /Action /All >>" : "") + " >>");
        Object(7, "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /P 3 0 R /Rect [30 30 210 70] /F 4 /AP << /N 8 0 R >> >>");
        const string appearance = "q .15 .35 .65 rg 0 0 180 40 re f .8 .9 1 rg 4 4 172 32 re f Q\n";
        Object(8, "<< /Type /XObject /Subtype /Form /BBox [0 0 180 40] /Resources << >> /Length "
            + Number(appearance.Length) + " >>\nstream\n" + appearance + "endstream");
        Object(9, hierarchy ? "<< /T (Review) /Kids [6 0 R] >>" : "null");
        for (int at = 0; at < additionalSignatureFields; at++)
            Object(10 + at, "<< /FT /Sig /T (Approval" + Number(at + 2) + ") >>");
        int xref = text.Length;
        Write("xref\n0 " + Number(offsets.Length) + "\n0000000000 65535 f \n");
        for (int at = 1; at < offsets.Length; at++) Write(offsets[at].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + Number(offsets.Length) + " /Root 1 0 R /ID [<1122334455667788><1122334455667788>] >>\nstartxref\n"
            + Number(xref) + "\n%%EOF\n");
        return Encoding.ASCII.GetBytes(text.ToString());
    }
}
