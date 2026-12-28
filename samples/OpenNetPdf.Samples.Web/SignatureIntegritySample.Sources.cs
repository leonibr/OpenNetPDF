using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace OpenNetPdf.Samples.Web;

// Original teaching producers, executed only by a requested demo. No key or
// generated certificate is persisted; these self-signed identities imply no trust.
internal static partial class SignatureIntegritySample
{
    internal static readonly string[] Recipes = ["detached-sha256", "detached-sha384", "detached-sha512",
        "signed-attributes", "wrong-attribute-tag", "wrong-message-digest", "duplicate-message-digest",
        "missing-content-type", "signature-tamper", "pdf-tamper", "nonzero-padding", "second-container",
        "missing-certificate", "duplicate-certificate", "ambiguous-certificate", "unsupported-subfilter",
        "partial-coverage", "previous-revision", "trailing-whitespace", "two-signers", "two-signers-one-tampered",
        "subject-key-identifier"];
    private const int ContentsReservation = 8192, SourceLimit = 65536;
    private const string DataOid = "1.2.840.113549.1.7.1", SignedDataOid = "1.2.840.113549.1.7.2";
    private static readonly DateTimeOffset CertificateStart = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CertificateEnd = new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // Detached construction facts, not values inferred by parsing output. The
    // callback owner retires the complete padded Contents copy after its use.
    internal sealed class ProducerFacts(int nextObject, long xref, int contentsStart, int contentsEnd,
        string catalogEntries, int contentsUsedBytes, byte[] ownedContents) : IDisposable
    {
        internal int RootObject => 1;
        internal int InfoObject => 8;
        internal int SignatureObject => 7;
        internal int Generation => 0;
        internal int NextObject { get; } = nextObject;
        internal long XrefOffset { get; } = xref;
        internal int ContentsStart { get; } = contentsStart;
        internal int ContentsEnd { get; } = contentsEnd;
        internal string CatalogEntries { get; } = catalogEntries;
        internal int ContentsUsedBytes { get; } = contentsUsedBytes;
        internal ReadOnlyMemory<byte> PaddedContents => ownedContents;
        public void Dispose() => Array.Clear(ownedContents);
    }

    internal static byte[] CreateSource(string recipe, CancellationToken token, bool includeUnsignedField = false)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        using RSA key = RSA.Create(2048);
        var request = new CertificateRequest("CN=AM local integrity teaching identity", key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (recipe == "subject-key-identifier")
            request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        using var certificate = request.CreateSelfSigned(CertificateStart, CertificateEnd);
        token.ThrowIfCancellationRequested();
        return CreateSourceWithCertificate(recipe, key, certificate, [], token, includeUnsignedField);
    }

    // The caller retains key/certificate ownership. Only the bounded original PDF
    // bytes escape; no private key or borrowed provider memory enters the result.
    internal static byte[] CreateSourceWithCertificate(string recipe, RSA key, X509Certificate2 certificate,
        IReadOnlyList<X509Certificate2> additionalCertificates, CancellationToken token, bool includeUnsignedField = false,
        Action<ProducerFacts>? producerFacts = null, string? catalogExtensionEntries = null)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        if (additionalCertificates.Count > 4) throw new ArgumentOutOfRangeException(nameof(additionalCertificates));
        if (producerFacts is not null && recipe != "signed-attributes") throw new ArgumentException("Producer facts require the fixed base signature recipe.", nameof(recipe));
        if (catalogExtensionEntries is { Length: > 256 }) throw new ArgumentOutOfRangeException(nameof(catalogExtensionEntries));
        token.ThrowIfCancellationRequested();
        var source = new SignedTeachingPdf(recipe, token, includeUnsignedField, catalogExtensionEntries);
        byte[]? bytes = null, digest = null, attributes = null, signedHash = null, signature = null, cms = null, serial = null;
        try
        {
            bytes = source.Bytes();
            HashAlgorithmName algorithm = recipe switch { "detached-sha384" => HashAlgorithmName.SHA384,
                "detached-sha512" => HashAlgorithmName.SHA512, _ => HashAlgorithmName.SHA256 };
            using (var hash = IncrementalHash.CreateHash(algorithm))
            {
                int start = recipe == "partial-coverage" ? 8 : 0;
                hash.AppendData(bytes.AsSpan(start, source.ContentsStart - start));
                hash.AppendData(bytes.AsSpan(source.ContentsEnd));
                digest = hash.GetHashAndReset();
            }
            bool withAttributes = recipe is "signed-attributes" or "wrong-attribute-tag" or "wrong-message-digest"
                or "duplicate-message-digest" or "missing-content-type";
            if (withAttributes)
            {
                attributes = SignedAttributes(digest, recipe);
                if (recipe == "wrong-attribute-tag") attributes[0] = 0xA0;
                using var hash = IncrementalHash.CreateHash(algorithm);
                hash.AppendData(attributes); signedHash = hash.GetHashAndReset();
                // Encode the ordinary implicit tag even when deliberately signing
                // the wrong tag, so the negative example isolates the hash input.
                attributes[0] = 0xA0;
            }
            token.ThrowIfCancellationRequested();
            signature = key.SignHash(signedHash ?? digest, algorithm, RSASignaturePadding.Pkcs1);
            token.ThrowIfCancellationRequested();
            if (recipe == "signature-tamper") signature[^1] ^= 1;
            serial = certificate.GetSerialNumber(); Array.Reverse(serial);
            int first = 0; while (first < serial.Length - 1 && serial[first] == 0) first++;
            if (first != 0) { var original = serial; serial = original.AsSpan(first).ToArray(); Array.Clear(original); }
            cms = Cms(certificate, key, serial, attributes, signature, algorithm, recipe, token, additionalCertificates);
            source.FillContents(bytes, cms, recipe);
            if (producerFacts is not null)
            {
                var facts = source.Facts(cms);
                try { producerFacts(facts); }
                catch { facts.Dispose(); throw; }
            }
            if (recipe == "pdf-tamper") bytes[source.MarkerOffset] = (byte)'B';
            if (recipe == "previous-revision")
            {
                var prior = bytes;
                try { bytes = source.AppendRevision(prior); }
                finally { Array.Clear(prior); }
            }
            else if (recipe == "trailing-whitespace")
            {
                var prior = bytes;
                try { bytes = new byte[prior.Length + 3]; prior.CopyTo(bytes, 0); bytes[^3] = 32; bytes[^2] = 9; bytes[^1] = 10; }
                finally { Array.Clear(prior); }
            }
            token.ThrowIfCancellationRequested();
            byte[] result = bytes; bytes = null; return result;
        }
        finally
        {
            if (bytes is not null) Array.Clear(bytes);
            if (digest is not null) Array.Clear(digest);
            if (attributes is not null) Array.Clear(attributes);
            if (signedHash is not null) Array.Clear(signedHash);
            if (signature is not null) Array.Clear(signature);
            if (cms is not null) Array.Clear(cms);
            if (serial is not null) Array.Clear(serial);
        }
    }

    private static byte[] SignedAttributes(byte[] digest, string recipe)
    {
        var writer = new AsnWriter(AsnEncodingRules.DER);
        writer.PushSetOf();
        if (recipe != "missing-content-type")
        {
            writer.PushSequence(); writer.WriteObjectIdentifier("1.2.840.113549.1.9.3");
            writer.PushSetOf(); writer.WriteObjectIdentifier(DataOid); writer.PopSetOf(); writer.PopSequence();
        }
        byte[] messageDigest = (byte[])digest.Clone();
        try
        {
            if (recipe == "wrong-message-digest") messageDigest[0] ^= 1;
            for (int at = 0; at < (recipe == "duplicate-message-digest" ? 2 : 1); at++)
            {
                writer.PushSequence(); writer.WriteObjectIdentifier("1.2.840.113549.1.9.4");
                writer.PushSetOf(); writer.WriteOctetString(messageDigest); writer.PopSetOf(); writer.PopSequence();
            }
            writer.PopSetOf(); return writer.Encode();
        }
        finally { Array.Clear(messageDigest); }
    }

    private static byte[] Cms(X509Certificate2 certificate, RSA key, byte[] serial, byte[]? attributes,
        byte[] signature, HashAlgorithmName algorithm, string recipe, CancellationToken token,
        IReadOnlyList<X509Certificate2> additionalCertificates)
    {
        string digestOid = algorithm == HashAlgorithmName.SHA384 ? "2.16.840.1.101.3.4.2.2"
            : algorithm == HashAlgorithmName.SHA512 ? "2.16.840.1.101.3.4.2.3" : "2.16.840.1.101.3.4.2.1";
        var writer = new AsnWriter(AsnEncodingRules.DER);
        var context = new Asn1Tag(TagClass.ContextSpecific, 0, true);
        writer.PushSequence(); writer.WriteObjectIdentifier(SignedDataOid); writer.PushSequence(context);
        writer.PushSequence(); writer.WriteInteger(recipe == "subject-key-identifier" ? 3 : 1);
        writer.PushSetOf(); WriteAlgorithm(writer, digestOid); writer.PopSetOf();
        writer.PushSequence(); writer.WriteObjectIdentifier(DataOid); writer.PopSequence();
        if (recipe != "missing-certificate")
        {
            writer.PushSetOf(context); writer.WriteEncodedValue(certificate.RawData);
            foreach (var additional in additionalCertificates)
            {
                token.ThrowIfCancellationRequested(); writer.WriteEncodedValue(additional.RawData);
            }
            if (recipe == "duplicate-certificate") writer.WriteEncodedValue(certificate.RawData);
            if (recipe == "ambiguous-certificate")
            {
                token.ThrowIfCancellationRequested();
                var request = new CertificateRequest("CN=AM distinct teaching certificate with duplicate signer identifier", key,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                using var alternate = request.Create(certificate.IssuerName,
                    X509SignatureGenerator.CreateForRSA(key, RSASignaturePadding.Pkcs1), CertificateStart, CertificateEnd, serial);
                token.ThrowIfCancellationRequested(); writer.WriteEncodedValue(alternate.RawData);
            }
            writer.PopSetOf(context);
        }
        writer.PushSetOf();
        int signers = recipe is "two-signers" or "two-signers-one-tampered" ? 2 : 1;
        for (int at = 0; at < signers; at++)
        {
            writer.PushSequence(); writer.WriteInteger(recipe == "subject-key-identifier" ? 3 : 1);
            WriteSignerIdentifier(writer, certificate, serial, recipe == "subject-key-identifier");
            WriteAlgorithm(writer, digestOid);
            if (attributes is not null) writer.WriteEncodedValue(attributes);
            WriteAlgorithm(writer, "1.2.840.113549.1.1.1");
            if (at == 1 && recipe == "two-signers-one-tampered")
            {
                byte[] tampered = (byte[])signature.Clone();
                try { tampered[^1] ^= 1; writer.WriteOctetString(tampered); }
                finally { Array.Clear(tampered); }
            }
            else writer.WriteOctetString(signature);
            writer.PopSequence();
        }
        writer.PopSetOf(); writer.PopSequence(); writer.PopSequence(context); writer.PopSequence();
        return writer.Encode();
    }

    private static void WriteAlgorithm(AsnWriter writer, string oid)
    { writer.PushSequence(); writer.WriteObjectIdentifier(oid); writer.WriteNull(); writer.PopSequence(); }

    private static void WriteSignerIdentifier(AsnWriter writer, X509Certificate2 certificate, byte[] serial, bool keyIdentifier)
    {
        if (!keyIdentifier)
        {
            writer.PushSequence(); writer.WriteEncodedValue(certificate.IssuerName.RawData);
            writer.WriteIntegerUnsigned(serial); writer.PopSequence(); return;
        }
        var extension = certificate.Extensions["2.5.29.14"]
            ?? throw new InvalidOperationException("The original teaching certificate has no key identifier.");
        var reader = new AsnReader(extension.RawData, AsnEncodingRules.DER);
        byte[] identifier = reader.ReadOctetString();
        try
        {
            reader.ThrowIfNotEmpty();
            writer.WriteOctetString(identifier, new Asn1Tag(TagClass.ContextSpecific, 0));
        }
        finally { Array.Clear(identifier); }
    }

    private sealed class SignedTeachingPdf
    {
        private readonly StringBuilder text = new("%PDF-1.7\n%AM original CMS teaching source\n");
        private readonly int[] offsets;
        private readonly CancellationToken token;
        private readonly int[] rangeSlots = new int[4];
        private readonly int xref;
        internal int ContentsStart { get; }
        internal int ContentsEnd { get; }
        internal int MarkerOffset { get; }
        private readonly string catalogEntries;
        internal SignedTeachingPdf(string recipe, CancellationToken token, bool includeUnsignedField, string? catalogExtensionEntries)
        {
            this.token = token;
            offsets = new int[includeUnsignedField ? 10 : 9];
            catalogEntries = "/Type /Catalog /Pages 2 0 R /AcroForm 5 0 R" + (catalogExtensionEntries is null ? "" : " " + catalogExtensionEntries);
            Object(1, "<< " + catalogEntries + " >>");
            Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 120] /Resources << >> /Contents 4 0 R /Annots [6 0 R] >>");
            Object(4, "<< /Length 0 >>\nstream\n\nendstream");
            Object(5, "<< /Fields [6 0 R" + (includeUnsignedField ? " 9 0 R" : "") + "] /SigFlags 3 >>");
            Object(6, "<< /Type /Annot /Subtype /Widget /FT /Sig /T (AM integrity teaching field) /Rect [0 0 0 0] /P 3 0 R /V 7 0 R >>");
            Begin(7); Write("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /"
                + (recipe == "unsupported-subfilter" ? "ETSI.CAdES.detached" : "adbe.pkcs7.detached") + " /ByteRange [");
            for (int at = 0; at < 4; at++) { if (at != 0) Write(" "); rangeSlots[at] = text.Length; Write("0000000000"); }
            Write("] /Contents "); ContentsStart = text.Length; Write("<"); Write(new string('0', ContentsReservation * 2)); Write(">");
            ContentsEnd = text.Length; Write(" /Reason (Local teaching signature; no trust claim) >>\nendobj\n");
            Begin(8); Write("<< /Producer ("); MarkerOffset = text.Length; Write("AM original CMS source) >>\nendobj\n");
            if (includeUnsignedField) Object(9, "<< /FT /Sig /T (Approval2) >>");
            xref = text.Length; Write("xref\n0 " + offsets.Length.ToString(CultureInfo.InvariantCulture) + "\n0000000000 65535 f \n");
            for (int at = 1; at < offsets.Length; at++) Write(offsets[at].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root 1 0 R /Info 8 0 R >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            int start = recipe == "partial-coverage" ? 8 : 0;
            int[] ranges = [start, ContentsStart - start, ContentsEnd, text.Length - ContentsEnd];
            for (int at = 0; at < 4; at++)
            {
                string value = ranges[at].ToString("D10", CultureInfo.InvariantCulture);
                for (int digit = 0; digit < 10; digit++) text[rangeSlots[at] + digit] = value[digit];
            }
        }
        private void Begin(int number) { offsets[number] = text.Length; Write(number.ToString(CultureInfo.InvariantCulture) + " 0 obj\n"); }
        private void Object(int number, string value) { Begin(number); Write(value + "\nendobj\n"); }
        private void Write(string value)
        { token.ThrowIfCancellationRequested(); if (value.Length > SourceLimit - text.Length) throw new InvalidOperationException("Teaching source cap exceeded."); text.Append(value); }
        internal byte[] Bytes() => Encoding.ASCII.GetBytes(text.ToString());
        internal ProducerFacts Facts(byte[] cms)
        {
            var padded = new byte[ContentsReservation];
            cms.CopyTo(padded, 0);
            return new(offsets.Length, xref, ContentsStart, ContentsEnd, catalogEntries, cms.Length, padded);
        }
        internal void FillContents(byte[] bytes, byte[] cms, string recipe)
        {
            int used = checked(cms.Length * (recipe == "second-container" ? 2 : 1));
            if (used >= ContentsReservation) throw new InvalidOperationException("Teaching CMS reservation exceeded.");
            ReadOnlySpan<byte> hex = "0123456789ABCDEF"u8;
            for (int at = 0; at < used; at++)
            {
                if ((at & 255) == 0) token.ThrowIfCancellationRequested();
                byte value = cms[at % cms.Length]; int target = ContentsStart + 1 + at * 2;
                bytes[target] = hex[value >> 4]; bytes[target + 1] = hex[value & 15];
            }
            if (recipe == "nonzero-padding") bytes[ContentsStart + 1 + used * 2 + 1] = (byte)'1';
        }
        internal byte[] AppendRevision(byte[] prefix)
        {
            int objectOffset = prefix.Length;
            const string added = "8 0 obj\n<< /Producer (AM later revision; no change acceptance implied) >>\nendobj\n";
            string trailer = added + "xref\n8 1\n" + objectOffset.ToString("D10", CultureInfo.InvariantCulture)
                + " 00000 n \ntrailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root 1 0 R /Info 8 0 R /Prev " + xref.ToString(CultureInfo.InvariantCulture)
                + " >>\nstartxref\n" + (objectOffset + added.Length).ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n";
            if (prefix.Length + trailer.Length > SourceLimit) throw new InvalidOperationException("Teaching append cap exceeded.");
            byte[] result = new byte[prefix.Length + trailer.Length];
            try { prefix.CopyTo(result, 0); Encoding.ASCII.GetBytes(trailer, result.AsSpan(prefix.Length)); return result; }
            catch { Array.Clear(result); throw; }
        }
    }
}
