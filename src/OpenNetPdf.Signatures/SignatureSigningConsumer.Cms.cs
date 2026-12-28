using System.Formats.Asn1;

namespace OpenNetPdf;

internal sealed partial class SignatureSigningConsumer
{
    private byte[] Attributes(byte[] digest, SignatureBudget b)
    {
        const int capacity = 1024;
        b.Reserve(4096); b.Work(8192);
        var writer = new AsnWriter(AsnEncodingRules.DER, capacity);
        try
        {
            using (writer.PushSetOf())
            {
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.113549.1.9.3");
                    using (writer.PushSetOf()) writer.WriteObjectIdentifier(SignatureCms.DataOid);
                }
                using (writer.PushSequence())
                {
                    writer.WriteObjectIdentifier("1.2.840.113549.1.9.4");
                    using (writer.PushSetOf()) writer.WriteOctetString(digest);
                }
                if (signingTime is { } time)
                    using (writer.PushSequence())
                    {
                        writer.WriteObjectIdentifier("1.2.840.113549.1.9.5");
                        using (writer.PushSetOf())
                        {
                            var utc = time.ToUniversalTime();
                            if (utc.Year is >= 1950 and <= 2049) writer.WriteUtcTime(utc);
                            else writer.WriteGeneralizedTime(utc, omitFractionalSeconds: true);
                        }
                    }
            }
            int length = writer.GetEncodedLength();
            if (length > capacity) throw new InvalidOperationException("Signing attribute bound was exceeded.");
            var result = b.Bytes(length);
            try { writer.Encode(result); return result; }
            catch { b.Clear(result); throw; }
        }
        finally { writer.Reset(); }
    }

    private byte[] Cms(CmsCertificate leaf, byte[] attributes, byte[] signature, SignatureBudget b,
        ReadOnlyMemory<byte> timestampToken = default)
    {
        long total = 0;
        foreach (var certificate in certificates) { b.Work(1); total = checked(total + certificate.Length); }
        long upper = checked(1024L + total + leaf.Issuer.Length + leaf.Serial.Length + attributes.Length + signature.Length + timestampToken.Length);
        if (upper > Array.MaxLength) throw b.Limit("MaxSigningCmsBytes");
        // Includes BCL writer/set ordering workspace and the simultaneous frozen output.
        b.Reserve(checked(512L + 3L * upper + 128L * certificates.Length));
        b.Work(checked(8L * upper + ((long)certificates.Length * certificates.Length + 1) * total));
        var writer = new AsnWriter(AsnEncodingRules.DER, (int)upper);
        try
        {
            using (writer.PushSequence())
            {
                writer.WriteObjectIdentifier(SignatureCms.SignedDataOid);
                using (writer.PushSequence(SignatureCms.Context0))
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSetOf()) Algorithm(writer, "2.16.840.1.101.3.4.2.1");
                    using (writer.PushSequence()) writer.WriteObjectIdentifier(SignatureCms.DataOid);
                    using (writer.PushSetOf(SignatureCms.Context0))
                        foreach (var certificate in certificates) writer.WriteEncodedValue(certificate);
                    using (writer.PushSetOf())
                    using (writer.PushSequence())
                    {
                        writer.WriteInteger(1);
                        using (writer.PushSequence())
                        { writer.WriteEncodedValue(leaf.Issuer.Span); writer.WriteInteger(leaf.Serial.Span); }
                        Algorithm(writer, "2.16.840.1.101.3.4.2.1");
                        attributes[0] = 0xA0;
                        try { writer.WriteEncodedValue(attributes); }
                        finally { attributes[0] = 0x31; }
                        Algorithm(writer, SignatureCms.RsaOid); writer.WriteOctetString(signature);
                        if (!timestampToken.IsEmpty)
                        {
                            using (writer.PushSetOf(SignatureCms.Context1))
                            using (writer.PushSequence())
                            {
                                writer.WriteObjectIdentifier("1.2.840.113549.1.9.16.2.14");
                                using (writer.PushSetOf()) writer.WriteEncodedValue(timestampToken.Span);
                            }
                        }
                    }
                }
            }
            int length = writer.GetEncodedLength();
            if (length > options.Limits.MaxSigningCmsBytes) throw b.Limit("MaxSigningCmsBytes");
            if (length > upper) throw new InvalidOperationException("Signing CMS bound was exceeded.");
            var output = b.Bytes(length);
            try { writer.Encode(output); return output; }
            catch { b.Clear(output); throw; }
        }
        finally { writer.Reset(); }
    }
    private static void Algorithm(AsnWriter writer, string oid)
    { using (writer.PushSequence()) { writer.WriteObjectIdentifier(oid); writer.WriteNull(); } }
}
