using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureInventorySample
{
    // Original, bounded teaching syntax. These bytes are NOT CMS signatures and
    // make no cryptographic claim. Construction runs only for an actual request.
    internal static byte[] Source(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        if (recipe is "encrypted-signature-user" or "encrypted-signature-owner")
            return EncryptedSignatureSource(token);
        if (recipe is "encrypted-user" or "encrypted-owner")
        {
            var source = SecurityReadSample.EncryptedSource(recipe == "encrypted-owner" ? "owner" : "user", token);
            if (source.Length <= SourceLimit) return source;
            Array.Clear(source); throw new InvalidOperationException("The fixed encrypted fixture exceeded the inventory source cap.");
        }
        var pdf = new SignatureSourceWriter(token);
        pdf.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R"
            + (recipe == "catalog-docmdp" ? " /Perms << /DocMDP 7 0 R >>" : recipe == "catalog-usage-rights" ? " /Perms << /UR3 7 0 R >>" : "") + " >>");
        pdf.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        pdf.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 120] /Resources << >> /Contents 4 0 R"
            + (recipe is "unreferenced" or "catalog-usage-rights" ? "" : " /Annots [6 0 R]") + " >>");
        pdf.Object(4, "<< /Length 0 >>\nstream\n\nendstream");
        bool unsigned = recipe is "unsigned" or "unsigned-null";
        pdf.Object(5, recipe is "unreferenced" or "catalog-usage-rights" ? "<< /Fields [] >>" : unsigned ? "<< /Fields [6 0 R] >>" : "<< /Fields [6 0 R] /SigFlags 3 >>");
        SignatureSourceRange? first;
        if (recipe == "direct-signature")
        {
            pdf.Begin(6); pdf.Write("<< /Type /Annot /Subtype /Widget /FT /Sig /T (Direct teaching field) /Rect [0 0 0 0] /P 3 0 R /V ");
            first = pdf.Signature(4, "adbe.pkcs7.detached", false, null); pdf.Write(" >>"); pdf.End();
            pdf.Object(7, "<< /Note (No indirect signature value in this example) >>");
        }
        else
        {
            pdf.Object(6, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Teaching field) /Rect [0 0 0 0] /P 3 0 R"
                + (unsigned ? recipe == "unsigned-null" ? " /V null" : "" : " /V 7 0 R") + " >>");
            pdf.Begin(7);
            first = unsigned ? null : pdf.Signature(recipe == "extra-gap" ? 6 : recipe == "odd-range" ? 3 : 4,
                recipe == "unknown-subfilter" ? "AMExample.Unknown" : "adbe.pkcs7.detached", recipe == "empty-contents",
                recipe == "catalog-usage-rights" ? "UR" : recipe == "catalog-docmdp" ? "DocMDP" : null);
            if (unsigned) pdf.Write("<< /Note (Unsigned placeholder has no V) >>");
            pdf.End();
        }
        pdf.Begin(8); int otherStart = pdf.Position; pdf.Write("<11223344>"); int otherEnd = pdf.Position; pdf.End();
        pdf.Object(9, "<< /Producer (AM original inventory teaching source) >>");
        int priorXref = pdf.Revision(); int firstLength = pdf.Position;
        if (first is not null)
        {
            long start = first.ContentsStart, end = first.ContentsEnd;
            long[] ranges = recipe switch {
                "partial-prefix" => [8, start - 8, end, firstLength - end],
                "extra-gap" => [0, 8, 16, start - 16, end, firstLength - end],
                "overlap" => [0, end, start, firstLength - start],
                "out-of-file" => [0, start, end, firstLength - end + 100],
                "odd-range" => [0, start, end],
                "wrong-contents" => [0, otherStart, otherEnd, firstLength - otherEnd],
                _ => [0, start, end, firstLength - end]
            };
            pdf.Ranges(first, ranges);
        }
        if (recipe is "previous-revision" or "removed-field")
        {
            if (recipe == "removed-field") pdf.Object(5, "<< /Fields [] /SigFlags 3 >>");
            else pdf.Object(9, "<< /Producer (AM later revision without replacing the signature) >>");
            pdf.Revision(priorXref);
        }
        else if (recipe is "replaced-signature" or "stale-range-replacement")
        {
            pdf.Begin(7); var replacement = pdf.Signature(4, "adbe.pkcs7.detached", false, null); pdf.End();
            pdf.Revision(priorXref);
            pdf.Ranges(replacement, recipe == "stale-range-replacement"
                ? [0, first!.ContentsStart, first.ContentsEnd, firstLength - first.ContentsEnd]
                : [0, replacement.ContentsStart, replacement.ContentsEnd, pdf.Position - replacement.ContentsEnd]);
        }
        else if (recipe == "two-signatures")
        {
            pdf.Object(5, "<< /Fields [6 0 R 10 0 R] /SigFlags 3 >>");
            pdf.Object(10, "<< /FT /Sig /T (Second teaching field) /V 11 0 R >>");
            pdf.Begin(11); var second = pdf.Signature(4, "adbe.pkcs7.detached", false, null); pdf.End();
            pdf.Revision(priorXref);
            pdf.Ranges(second, [0, second.ContentsStart, second.ContentsEnd, pdf.Position - second.ContentsEnd]);
        }
        if (recipe == "trailing-whitespace") pdf.Write(" \t\n");
        return pdf.Finish();
    }

    private sealed record SignatureSourceRange(int[] Slots, int ContentsStart, int ContentsEnd);

    private static byte[] EncryptedSignatureSource(CancellationToken token)
    {
        SecurityReadSample.SignaturePrefixFacts? facts = null;
        byte[] prefix = SecurityReadSample.SignaturePrefix(token, value => facts = value);
        byte[] suffixBytes = [];
        try
        {
            var f = facts ?? throw new InvalidOperationException("The original teaching writer supplied no prefix facts.");
            int form = f.NextObject, field = checked(form + 1), signature = checked(form + 2);
            var suffix = new StringBuilder();
            var offsets = new long[4];
            int Position() => checked(prefix.Length + suffix.Length);
            string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
            void Write(string value)
            {
                token.ThrowIfCancellationRequested();
                if (value.Length > SourceLimit - Position())
                    throw new InvalidOperationException("The fixed encrypted signature fixture exceeded its source cap.");
                suffix.Append(value);
            }
            void Begin(int slot, int number) { offsets[slot] = Position(); Write(Number(number) + " 0 obj\n"); }
            void End() => Write("\nendobj\n");
            // Only newly authored names/numbers are added outside Contents. No
            // protected ordinary string is introduced or original byte changed.
            Begin(0, f.Root); Write("<< " + f.CatalogEntries + " /AcroForm " + Number(form) + " 0 R >>"); End();
            Begin(1, form); Write("<< /Fields [" + Number(field) + " 0 R] /SigFlags 3 >>"); End();
            Begin(2, field); Write("<< /FT /Sig /V " + Number(signature) + " 0 R >>"); End();
            Begin(3, signature);
            Write("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [");
            var slots = new int[4];
            for (int at = 0; at < slots.Length; at++)
            {
                if (at != 0) Write(" "); slots[at] = suffix.Length; Write("0000000000");
            }
            Write("] /Contents "); int contentsStart = Position();
            Write("<494E56454E544F52592D4F4E4C59>"); int contentsEnd = Position(); Write(" >>"); End();
            long xref = Position();
            Write("xref\n" + Number(f.Root) + " 1\n" + offsets[0].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n"
                + Number(form) + " 3\n");
            for (int at = 1; at < offsets.Length; at++) Write(offsets[at].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size " + Number(signature + 1) + " /Root " + Number(f.Root) + " 0 R /Info "
                + Number(f.Info) + " 0 R /Encrypt " + Number(f.Encrypt) + " 0 R /ID [<" + f.IdentifierHex + "><"
                + f.IdentifierHex + ">] /Prev " + Number(f.Xref) + " >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
            long[] ranges = [0, contentsStart, contentsEnd, Position() - contentsEnd];
            for (int at = 0; at < slots.Length; at++)
            {
                string digits = ranges[at].ToString("D10", CultureInfo.InvariantCulture);
                if (digits.Length != 10) throw new InvalidOperationException("The fixed encrypted range exceeded its lexical width.");
                for (int digit = 0; digit < digits.Length; digit++) suffix[slots[at] + digit] = digits[digit];
            }
            token.ThrowIfCancellationRequested();
            suffixBytes = Encoding.ASCII.GetBytes(suffix.ToString());
            byte[] result = new byte[Position()];
            prefix.CopyTo(result, 0); suffixBytes.CopyTo(result, prefix.Length);
            return result;
        }
        finally { Array.Clear(prefix); Array.Clear(suffixBytes); }
    }

    private sealed class SignatureSourceWriter(CancellationToken token)
    {
        private readonly StringBuilder text = new("%PDF-1.7\n%AM original inventory example\n");
        private readonly int[] offsets = new int[12];
        private int highest;
        internal int Position => text.Length;
        internal void Write(string value) { token.ThrowIfCancellationRequested(); text.Append(value); Bound(); }
        private void Bound() { if (text.Length > SourceLimit) throw new InvalidOperationException("The fixed teaching source exceeded its bounded size."); }
        internal void Begin(int number)
        {
            token.ThrowIfCancellationRequested(); highest = Math.Max(highest, number); offsets[number] = text.Length;
            Write(number.ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
        }
        internal void End() => Write("\nendobj\n");
        internal void Object(int number, string value) { Begin(number); Write(value); End(); }
        internal SignatureSourceRange Signature(int values, string subFilter, bool empty, string? transform)
        {
            Write("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /" + subFilter
                + " /Name (Unverified teaching name) /Reason (Inventory only - inert Contents) /Location (Fixed example) /M (D:20260101000000Z)");
            if (transform is not null) Write(" /Reference [<< /Type /SigRef /TransformMethod /" + transform + " /TransformParams << /Type /TransformParams"
                + (transform == "UR" ? " /V /2.2 /Document [/FullSave]" : " /P 2 /V /1.2") + " >> >>]");
            Write(" /ByteRange [");
            var slots = new int[values];
            for (int at = 0; at < values; at++) { if (at != 0) Write(" "); slots[at] = Position; Write("0000000000"); }
            Write("] /Contents "); int start = Position;
            Write(empty ? "<>" : "<494E56454E544F52592D4F4E4C59>"); int end = Position; Write(" >>");
            return new(slots, start, end);
        }
        internal int Revision(int? previous = null)
        {
            int start = Position;
            Write("xref\n0 " + (highest + 1).ToString(CultureInfo.InvariantCulture) + "\n0000000000 65535 f \n");
            for (int at = 1; at <= highest; at++)
            {
                if (offsets[at] == 0) throw new InvalidOperationException("The original fixture has an unnumbered object.");
                Write(offsets[at].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            }
            Write("trailer\n<< /Size " + (highest + 1).ToString(CultureInfo.InvariantCulture) + " /Root 1 0 R /Info 9 0 R"
                + (previous is { } prior ? " /Prev " + prior.ToString(CultureInfo.InvariantCulture) : "")
                + " >>\nstartxref\n" + start.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            return start;
        }
        internal void Ranges(SignatureSourceRange range, long[] values)
        {
            if (range.Slots.Length != values.Length) throw new InvalidOperationException("The fixed range shape changed.");
            for (int at = 0; at < values.Length; at++)
            {
                token.ThrowIfCancellationRequested(); string digits = values[at].ToString("D10", CultureInfo.InvariantCulture);
                if (digits.Length != 10) throw new InvalidOperationException("The fixed range exceeded its lexical width.");
                for (int digit = 0; digit < digits.Length; digit++) text[range.Slots[at] + digit] = digits[digit];
            }
        }
        internal byte[] Finish() { token.ThrowIfCancellationRequested(); Bound(); return Encoding.ASCII.GetBytes(text.ToString()); }
    }
}
