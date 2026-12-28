using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureRevocationSample
{
    private enum TeachingReason { KeyCompromise = 1, CertificateHold = 6, RemoveFromCrl = 8 }

    // Original bounded DER authoring, not a parser or a revocation service.
    // RFC5280 section5 CertificateList/TBSCertList, signed by the actual issuer.
    private static byte[] Crl(X509Certificate2 issuer, RSA key, string recipe, int number, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] ski = Convert.FromHexString(issuer.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single().SubjectKeyIdentifier!);
        byte[]? tbs = null, signature = null;
        try
        {
            if (recipe == "wrong-aki") ski[0] ^= 1;
            var writer = new AsnWriter(AsnEncodingRules.DER);
            writer.PushSequence(); writer.WriteInteger(1); Algorithm(writer);
            writer.WriteEncodedValue(recipe == "wrong-issuer"
                ? new X500DistinguishedName("CN=AM unrelated CRL issuer").RawData : issuer.SubjectName.RawData);
            var thisUpdate = recipe is "stale" or "stale-revoked-conflict" ? EvaluationInstant.AddDays(-22)
                : recipe == "future" ? EvaluationInstant.AddDays(1) : EvaluationInstant.AddDays(-1);
            writer.WriteUtcTime(thisUpdate);
            if (recipe != "missing-next-update") writer.WriteUtcTime(thisUpdate.AddDays(2));
            bool revoked = recipe is "leaf-revoked" or "certificate-hold" or "future-revocation" or "remove-from-crl"
                or "duplicate-serial" or "conflicting-evidence" or "stale-revoked-conflict" or "revoke-intermediate" or "indirect";
            if (revoked || recipe == "complete-unrelated")
            {
                writer.PushSequence();
                int count = recipe is "duplicate-serial" or "complete-unrelated" ? 2 : 1;
                for (int at = 0; at < count; at++)
                {
                    token.ThrowIfCancellationRequested(); writer.PushSequence();
                    if (recipe == "complete-unrelated") writer.WriteInteger(0x100 + at);
                    else writer.WriteIntegerUnsigned(recipe == "revoke-intermediate" ? new byte[] { 0x12, 0x31 } : new byte[] { 0x23, 0x41 });
                    writer.WriteUtcTime(recipe == "future-revocation" ? EvaluationInstant.AddDays(1) : thisUpdate.AddDays(-1));
                    writer.PushSequence();
                    var reason = new AsnWriter(AsnEncodingRules.DER);
                    reason.WriteEnumeratedValue(recipe == "certificate-hold" ? TeachingReason.CertificateHold
                        : recipe == "remove-from-crl" ? TeachingReason.RemoveFromCrl : TeachingReason.KeyCompromise);
                    Extension(writer, "2.5.29.21", false, reason.Encode());
                    if (recipe == "indirect")
                    {
                        var names = new AsnWriter(AsnEncodingRules.DER); names.PushSequence();
                        var directory = new Asn1Tag(TagClass.ContextSpecific, 4, isConstructed: true);
                        names.PushSequence(directory); names.WriteEncodedValue(issuer.SubjectName.RawData); names.PopSequence(directory); names.PopSequence();
                        Extension(writer, "2.5.29.29", true, names.Encode());
                    }
                    writer.PopSequence(); writer.PopSequence();
                }
                writer.PopSequence();
            }
            var explicitExtensions = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
            writer.PushSequence(explicitExtensions); writer.PushSequence();
            var authority = new AsnWriter(AsnEncodingRules.DER); authority.PushSequence();
            authority.WriteOctetString(ski, new Asn1Tag(TagClass.ContextSpecific, 0)); authority.PopSequence();
            Extension(writer, "2.5.29.35", false, authority.Encode());
            if (recipe != "missing-crl-number")
            {
                var crlNumber = new AsnWriter(AsnEncodingRules.DER); crlNumber.WriteInteger(number);
                Extension(writer, "2.5.29.20", false, crlNumber.Encode());
            }
            if (recipe == "delta")
            {
                var delta = new AsnWriter(AsnEncodingRules.DER); delta.WriteInteger(0);
                Extension(writer, "2.5.29.27", true, delta.Encode());
            }
            if (recipe is "indirect" or "scoped")
            {
                var distribution = new AsnWriter(AsnEncodingRules.DER); distribution.PushSequence();
                distribution.WriteBoolean(true, new Asn1Tag(TagClass.ContextSpecific, recipe == "indirect" ? 4 : 1));
                distribution.PopSequence(); Extension(writer, "2.5.29.28", true, distribution.Encode());
            }
            if (recipe == "unknown-critical") Extension(writer, "1.3.6.1.4.1.55555.1", true, [0x05, 0x00]);
            writer.PopSequence(); writer.PopSequence(explicitExtensions); writer.PopSequence();
            tbs = writer.Encode(); token.ThrowIfCancellationRequested();
            signature = key.SignData(tbs, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (recipe == "tampered-signature") signature[^1] ^= 1;
            var envelope = new AsnWriter(AsnEncodingRules.DER); envelope.PushSequence();
            envelope.WriteEncodedValue(tbs); Algorithm(envelope); envelope.WriteBitString(signature); envelope.PopSequence();
            token.ThrowIfCancellationRequested();
            byte[] result = envelope.Encode();
            if (result.Length <= 8192) return result;
            Array.Clear(result); throw new InvalidOperationException("The original CRL teaching input exceeded its fixed cap.");
        }
        finally { Array.Clear(ski); if (tbs is not null) Array.Clear(tbs); if (signature is not null) Array.Clear(signature); }
    }
    private static void Algorithm(AsnWriter writer)
    { writer.PushSequence(); writer.WriteObjectIdentifier("1.2.840.113549.1.1.11"); writer.WriteNull(); writer.PopSequence(); }
    private static void Extension(AsnWriter writer, string oid, bool critical, byte[] ownedValue)
    {
        try
        {
            writer.PushSequence(); writer.WriteObjectIdentifier(oid); if (critical) writer.WriteBoolean(true);
            writer.WriteOctetString(ownedValue); writer.PopSequence();
        }
        finally { Array.Clear(ownedValue); }
    }
}
