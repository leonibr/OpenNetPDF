using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureDocumentTimestampSample
{
    private const string Policy = "1.3.6.1.4.1.55555.1";
    private static readonly DateTimeOffset Instant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    internal static readonly string[] Recipes = ["whole-current", "accuracy-absent", "default-null", "unknown-trust",
        "caller-time", "claimed-time", "policy-not-accepted", "window-outside", "accuracy-too-wide", "expired-caller",
        "revoked", "status-missing", "conflicting-status", "partial-range", "imprint-wrong", "token-wrong",
        "nonzero-padding", "covered-byte-tamper", "late-dss", "same-revision-dss", "earlier-dss", "removed-dss", "replaced-dss",
        "current-only", "two-timestamps", "decreasing-time", "overlapping-time", "nonce-absent", "nonseekable"];

    private sealed class TeachingSource(byte[] pdf, byte[] anchor, byte[] crl, byte[] conflictingCrl, object facts) : IDisposable
    {
        internal readonly byte[] Pdf = pdf, Anchor = anchor, Crl = crl, ConflictingCrl = conflictingCrl;
        internal readonly object Construction = facts;
        internal bool Closed;
        public void Dispose() { if (Closed) return; Closed = true; Array.Clear(Pdf); Array.Clear(Anchor); Array.Clear(Crl); Array.Clear(ConflictingCrl); }
    }

    private static TeachingSource Create(string recipe, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var rootKey = RSA.Create(2048); using var leafKey = RSA.Create(2048);
        var rootRequest = new CertificateRequest("CN=AM document timestamp teaching anchor", rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        rootRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(rootRequest.PublicKey, false));
        using var root = rootRequest.CreateSelfSigned(Instant.AddYears(-2), Instant.AddYears(10));
        var request = new CertificateRequest("CN=AM document timestamp teaching TSA", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.8") }, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        using var leaf = request.Create(root, Instant.AddYears(-1), recipe == "expired-caller" ? Instant.AddDays(1) : Instant.AddYears(5), [0x42, 0x17]);
        byte[]? anchor = null, crl = null, conflict = null;
        try
        {
            anchor = root.Export(X509ContentType.Cert);
            crl = MakeCrl(root, rootKey, recipe == "revoked", 1, token);
            conflict = recipe == "conflicting-status" ? MakeCrl(root, rootKey, true, 2, token) : [];
            using var writer = new TimestampPdf(token);
            writer.Base();
            bool dss = recipe is "same-revision-dss" or "earlier-dss" or "removed-dss" or "replaced-dss" or "current-only";
            if (dss) writer.Evidence(anchor, crl);
            if (recipe == "earlier-dss") { writer.UnsignedForm(); writer.Revision(); }
            writer.Timestamp(leafKey, leaf, recipe, Instant, signature: 7, field: 6, fields: "6 0 R", dss);
            if (recipe == "covered-byte-tamper") writer.TamperCoveredByte();
            if (recipe is "late-dss" or "replaced-dss") { writer.Evidence(anchor, crl); writer.Revision(); }
            if (recipe is "removed-dss" or "current-only") { writer.Catalog(false); writer.Revision(); }
            if (recipe is "two-timestamps" or "decreasing-time" or "overlapping-time")
                writer.Timestamp(leafKey, leaf, "whole-current", recipe == "decreasing-time" ? Instant.AddHours(-1)
                    : recipe == "overlapping-time" ? Instant : Instant.AddHours(1), signature: 12, field: 11, fields: "6 0 R 11 0 R", dss);
            var pdf = writer.Finish();
            var result = new TeachingSource(pdf, anchor, crl, conflict, new { sourceBytes = pdf.Length,
                revisions = writer.Ends.ToArray(), timestamps = writer.Facts.ToArray(), originalTypedProducer = true,
                interpretation = "Original fixed PDF object/range slots and genuine request-time RFC3161 tokens. No scan, guessed imported IDs, production timestamp-creation API or execution claim." });
            anchor = crl = conflict = null; return result;
        }
        finally { if (anchor is not null) Array.Clear(anchor); if (crl is not null) Array.Clear(crl); if (conflict is not null) Array.Clear(conflict); }
    }

    private static byte[] MakeCrl(X509Certificate2 issuer, RSA key, bool revoked, int number, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] ski = Convert.FromHexString(issuer.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single().SubjectKeyIdentifier!);
        byte[]? body = null, signature = null;
        try
        {
            var w = new AsnWriter(AsnEncodingRules.DER); w.PushSequence(); w.WriteInteger(1); RsaAlgorithm(w);
            w.WriteEncodedValue(issuer.SubjectName.RawData); w.WriteUtcTime(Instant.AddDays(-1)); w.WriteUtcTime(Instant.AddDays(2));
            if (revoked) { w.PushSequence(); w.PushSequence(); w.WriteIntegerUnsigned([0x42, 0x17]); w.WriteUtcTime(Instant.AddDays(-2)); w.PopSequence(); w.PopSequence(); }
            var context = new Asn1Tag(TagClass.ContextSpecific, 0, true); w.PushSequence(context); w.PushSequence();
            var aki = new AsnWriter(AsnEncodingRules.DER); aki.PushSequence(); aki.WriteOctetString(ski, new Asn1Tag(TagClass.ContextSpecific, 0)); aki.PopSequence();
            w.PushSequence(); w.WriteObjectIdentifier("2.5.29.35"); w.WriteOctetString(aki.Encode()); w.PopSequence();
            var n = new AsnWriter(AsnEncodingRules.DER); n.WriteInteger(number);
            w.PushSequence(); w.WriteObjectIdentifier("2.5.29.20"); w.WriteOctetString(n.Encode()); w.PopSequence();
            w.PopSequence(); w.PopSequence(context); w.PopSequence(); body = w.Encode();
            token.ThrowIfCancellationRequested(); signature = key.SignData(body, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var outer = new AsnWriter(AsnEncodingRules.DER); outer.PushSequence(); outer.WriteEncodedValue(body); RsaAlgorithm(outer); outer.WriteBitString(signature); outer.PopSequence();
            byte[] result = outer.Encode(); if (result.Length <= 8192) return result;
            Array.Clear(result); throw new InvalidOperationException("Fixed timestamp CRL cap exceeded.");
        }
        finally { Array.Clear(ski); if (body is not null) Array.Clear(body); if (signature is not null) Array.Clear(signature); }
    }
    private static void RsaAlgorithm(AsnWriter w) { w.PushSequence(); w.WriteObjectIdentifier("1.2.840.113549.1.1.11"); w.WriteNull(); w.PopSequence(); }

    // Original bounded fixture writer. Slots and IDs are assigned here, never
    // located by scanning a serialized PDF. Existing prefix bytes stay immutable.
    private sealed class TimestampPdf : IDisposable
    {
        private readonly byte[] backing = new byte[65536];
        private readonly MemoryStream output;
        private readonly CancellationToken token;
        private readonly SortedDictionary<int, long> objects = [];
        private long previous = -1;
        private int highest = 10;
        private int contentBytePosition;
        internal readonly List<long> Ends = [];
        internal readonly List<object> Facts = [];
        internal TimestampPdf(CancellationToken token) { this.token = token; output = new(backing, true); output.SetLength(0); Text("%PDF-1.7\n"); }
        private static string N(long n) => n.ToString(CultureInfo.InvariantCulture);
        private void Text(string value)
        {
            token.ThrowIfCancellationRequested(); if (value.Length > backing.Length - output.Position) throw new InvalidOperationException("Fixed timestamp PDF cap exceeded.");
            foreach (char c in value) { if (c > 127) throw new InvalidOperationException("Fixture syntax must be ASCII."); output.WriteByte((byte)c); }
        }
        private void Raw(ReadOnlySpan<byte> bytes) { token.ThrowIfCancellationRequested(); if (bytes.Length > backing.Length - output.Position) throw new InvalidOperationException("Fixed timestamp PDF cap exceeded."); output.Write(bytes); }
        private void Begin(int number) { token.ThrowIfCancellationRequested(); if (!objects.TryAdd(number, output.Position)) throw new InvalidOperationException("Duplicate fixture definition in revision."); highest = Math.Max(highest, number); Text(N(number) + " 0 obj\n"); }
        private void Object(int number, string value) { Begin(number); Text(value + "\nendobj\n"); }
        private void Stream(int number, ReadOnlySpan<byte> data) { Begin(number); Text("<< /Length " + N(data.Length) + " >>\nstream\n"); if (number == 4) contentBytePosition = checked((int)output.Position); Raw(data); Text("\nendstream\nendobj\n"); }
        internal void TamperCoveredByte() { token.ThrowIfCancellationRequested(); backing[contentBytePosition] = (byte)'1'; }
        internal void Catalog(bool dss) => Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R /Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 1 >> >>" + (dss ? " /DSS 8 0 R" : "") + " >>");
        internal void Base()
        {
            Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 160] /Resources << >> /Contents 4 0 R >>");
            Stream(4, "0.2 0.4 0.7 rg 20 20 160 120 re f\n"u8);
        }
        internal void UnsignedForm() => Object(5, "<< /Fields [] /SigFlags 3 >>");
        internal void Evidence(byte[] cert, byte[] crl)
        {
            Stream(9, cert); Stream(10, crl); Object(8, "<< /Certs [9 0 R] /CRLs [10 0 R] >>");
            Catalog(true);
        }
        internal void Timestamp(RSA key, X509Certificate2 cert, string recipe, DateTimeOffset time, int signature, int field, string fields, bool dss)
        {
            // Evidence() may already have supplied the same Catalog in this
            // revision; retain that actual definition rather than duplicate it.
            if (!objects.ContainsKey(1)) Catalog(dss);
            Object(5, "<< /Fields [" + fields + "] /SigFlags 3 >>"); Object(field, "<< /FT /Sig /V " + N(signature) + " 0 R >>");
            Begin(signature); Text("<< /Type /DocTimeStamp /Filter /Adobe.PPKLite /SubFilter /ETSI.RFC3161 /ByteRange [");
            long slots = output.Position; Text("0000000000 0000000000 0000000000 0000000000] /Contents ");
            long gapStart = output.Position; Text("<" + new string('0', 16384) + ">"); long gapEnd = output.Position;
            Text(" >>\nendobj\n"); Revision(); long end = output.Length;
            long first = recipe == "partial-range" ? 1 : 0;
            string ranges = (N(first).PadLeft(10, '0') + " " + N(gapStart - first).PadLeft(10, '0') + " "
                + N(gapEnd).PadLeft(10, '0') + " " + N(end - gapEnd).PadLeft(10, '0'));
            for (int i = 0; i < ranges.Length; i++) backing[checked((int)slots + i)] = (byte)ranges[i];
            byte[]? hash = null, request = null;
            try
            {
                using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                digest.AppendData(backing.AsSpan((int)first, checked((int)(gapStart - first))));
                digest.AppendData(backing.AsSpan((int)gapEnd, checked((int)(end - gapEnd)))); hash = digest.GetHashAndReset();
                var w = new AsnWriter(AsnEncodingRules.DER); w.PushSequence(); w.WriteInteger(1); w.PushSequence();
                w.PushSequence(); w.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1"); w.PopSequence(); w.WriteOctetString(hash); w.PopSequence();
                w.WriteObjectIdentifier(Policy); w.WriteInteger(1); w.WriteBoolean(true); w.PopSequence(); request = w.Encode();
                using var tsa = new SignatureTimestampSample.TeachingTsa(key, cert, time,
                    recipe == "accuracy-absent" ? null : recipe == "accuracy-too-wide" ? 120 : 1);
                var response = tsa.Respond(request, token, recipe switch { "imprint-wrong" => "imprint-wrong", "token-wrong" => "signature-wrong", "nonce-absent" => "nonce-missing", _ => "native" });
                var reader = new AsnReader(response, AsnEncodingRules.DER); var envelope = reader.ReadSequence();
                var status = envelope.ReadSequence(); if (status.ReadInteger() != 0) throw new InvalidOperationException("Unexpected fixture TSA status."); status.ThrowIfNotEmpty();
                var cms = envelope.ReadEncodedValue(); envelope.ThrowIfNotEmpty(); reader.ThrowIfNotEmpty();
                if (cms.Length > 8192) throw new InvalidOperationException("Fixed timestamp Contents cap exceeded.");
                const string hex = "0123456789ABCDEF"; int at = (int)gapStart + 1;
                foreach (byte b in cms.Span) { backing[at++] = (byte)hex[b >> 4]; backing[at++] = (byte)hex[b & 15]; }
                if (recipe == "nonzero-padding") backing[(int)gapEnd - 2] = (byte)'1';
                Facts.Add(new { signatureObject = signature, fieldObject = field, gapStart, gapEnd, coveredEnd = end,
                    tokenBytes = cms.Length, paddedBytes = 8192, generationTime = time, requestedRecipe = recipe });
            }
            finally { if (hash is not null) Array.Clear(hash); if (request is not null) Array.Clear(request); }
        }
        internal void Revision()
        {
            long xref = output.Position; Text("xref\n");
            if (previous < 0) Text("0 1\n0000000000 65535 f \n");
            foreach (var pair in objects) Text(N(pair.Key) + " 1\n" + pair.Value.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text("trailer\n<< /Size " + N(highest + 1) + " /Root 1 0 R" + (previous < 0 ? "" : " /Prev " + N(previous))
                + " >>\nstartxref\n" + N(xref) + "\n%%EOF\n"); previous = xref; objects.Clear(); Ends.Add(output.Length);
        }
        internal byte[] Finish() { token.ThrowIfCancellationRequested(); return output.ToArray(); }
        public void Dispose() { try { output.Dispose(); } finally { Array.Clear(backing); objects.Clear(); } }
    }
}
