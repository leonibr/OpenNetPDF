using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureOcspSample
{
    private enum ProtocolStatus { Successful = 0, TryLater = 3 }
    private enum ReasonCode { KeyCompromise = 1 }
    private static Asn1Tag Explicit(int number) => new(TagClass.ContextSpecific, number, isConstructed: true);
    private static void Algorithm(AsnWriter writer, string oid)
    { writer.PushSequence(); writer.WriteObjectIdentifier(oid); writer.WriteNull(); writer.PopSequence(); }
    private static void Extension(AsnWriter writer, string oid, bool critical, byte[] value)
    {
        try
        {
            writer.PushSequence(); writer.WriteObjectIdentifier(oid); if (critical) writer.WriteBoolean(true);
            writer.WriteOctetString(value); writer.PopSequence();
        }
        finally { Array.Clear(value); }
    }
    private static byte[] KeyIdentifier(X509Certificate2 certificate)
    {
        byte[] key = certificate.GetPublicKey();
        try { return SHA1.HashData(key); } // Protocol identifier only, never a signature digest.
        finally { Array.Clear(key); }
    }

    // Original RFC6960 teaching authoring; no parser, nonce request or transport.
    private static byte[] Ocsp(X509Certificate2 issuer, X509Certificate2 signer, RSA signingKey,
        IReadOnlyList<X509Certificate2> certificates, byte[] serial, string recipe, CancellationToken token,
        ReadOnlyMemory<byte> nonce = default)
    {
        token.ThrowIfCancellationRequested();
        if (recipe == "try-later")
        {
            var unavailable = new AsnWriter(AsnEncodingRules.DER); unavailable.PushSequence();
            unavailable.WriteEnumeratedValue(ProtocolStatus.TryLater); unavailable.PopSequence(); return unavailable.Encode();
        }
        byte[]? data = null, signature = null, basic = null;
        try
        {
            var response = new AsnWriter(AsnEncodingRules.DER); response.PushSequence();
            if (recipe == "issuer-key")
            {
                byte[] id = KeyIdentifier(signer);
                try { response.PushSequence(Explicit(2)); response.WriteOctetString(id); response.PopSequence(Explicit(2)); }
                finally { Array.Clear(id); }
            }
            else
            {
                response.PushSequence(Explicit(1));
                response.WriteEncodedValue(recipe == "wrong-responder" ? new X500DistinguishedName("CN=AM different OCSP responder").RawData : signer.SubjectName.RawData);
                response.PopSequence(Explicit(1));
            }
            var thisUpdate = recipe == "stale" ? Instant.AddDays(-3) : recipe == "future" ? Instant.AddHours(1) : Instant.AddHours(-1);
            var producedAt = recipe == "produced-future" ? Instant.AddHours(2)
                : recipe == "produced-before-this" ? thisUpdate.AddHours(-1) : thisUpdate.AddMinutes(30);
            response.WriteGeneralizedTime(producedAt, omitFractionalSeconds: true); response.PushSequence();
            int count = recipe is "duplicate-matching" or "two-responses" ? 2 : 1;
            for (int at = 0; at < count; at++)
            {
                token.ThrowIfCancellationRequested(); response.PushSequence(); response.PushSequence();
                bool sha1 = recipe == "certid-sha1";
                Algorithm(response, sha1 ? "1.3.14.3.2.26" : "2.16.840.1.101.3.4.2.1");
                byte[] name = issuer.SubjectName.RawData, key = issuer.GetPublicKey();
                byte[] nameHash = [], keyHash = [];
                try
                {
                    nameHash = sha1 ? SHA1.HashData(name) : SHA256.HashData(name);
                    keyHash = sha1 ? SHA1.HashData(key) : SHA256.HashData(key);
                    if (recipe == "wrong-name-hash") nameHash[0] ^= 1;
                    if (recipe == "wrong-key-hash") keyHash[0] ^= 1;
                    response.WriteOctetString(nameHash); response.WriteOctetString(keyHash);
                }
                finally { Array.Clear(name); Array.Clear(key); Array.Clear(nameHash); Array.Clear(keyHash); }
                response.WriteIntegerUnsigned(recipe == "wrong-serial" || recipe == "two-responses" && at == 0 ? new byte[] { 0x7f } : serial);
                response.PopSequence();
                if (recipe is "revoked" or "future-revocation" or "conflicting-ocsp")
                {
                    response.PushSequence(Explicit(1));
                    response.WriteGeneralizedTime(recipe == "future-revocation" ? Instant.AddHours(1) : Instant.AddHours(-2), omitFractionalSeconds: true);
                    response.PushSequence(Explicit(0)); response.WriteEnumeratedValue(ReasonCode.KeyCompromise); response.PopSequence(Explicit(0));
                    response.PopSequence(Explicit(1));
                }
                else response.WriteNull(new Asn1Tag(TagClass.ContextSpecific, recipe == "unknown" ? 2 : 0));
                response.WriteGeneralizedTime(thisUpdate, omitFractionalSeconds: true);
                if (recipe != "no-next-update")
                {
                    response.PushSequence(Explicit(0)); response.WriteGeneralizedTime(thisUpdate.AddHours(2), omitFractionalSeconds: true); response.PopSequence(Explicit(0));
                }
                response.PopSequence();
            }
            response.PopSequence();
            if (recipe == "unknown-critical" || !nonce.IsEmpty)
            {
                response.PushSequence(Explicit(1)); response.PushSequence();
                if (recipe == "unknown-critical") Extension(response, "1.3.6.1.4.1.55555.21", true, [0x05, 0x00]);
                if (!nonce.IsEmpty)
                {
                    var nonceValue = new AsnWriter(AsnEncodingRules.DER); nonceValue.WriteOctetString(nonce.Span);
                    Extension(response, "1.3.6.1.5.5.7.48.1.2", false, nonceValue.Encode());
                }
                response.PopSequence(); response.PopSequence(Explicit(1));
            }
            response.PopSequence(); data = response.Encode();
            HashAlgorithmName algorithm = recipe switch { "signature-sha384" => HashAlgorithmName.SHA384,
                "signature-sha512" => HashAlgorithmName.SHA512, "unsupported-signature" => HashAlgorithmName.SHA1, _ => HashAlgorithmName.SHA256 };
            string oid = recipe switch { "signature-sha384" => "1.2.840.113549.1.1.12", "signature-sha512" => "1.2.840.113549.1.1.13",
                "unsupported-signature" => "1.2.840.113549.1.1.5", _ => "1.2.840.113549.1.1.11" };
            token.ThrowIfCancellationRequested(); signature = signingKey.SignData(data, algorithm, RSASignaturePadding.Pkcs1);
            if (recipe == "tampered") signature[^1] ^= 1;
            var body = new AsnWriter(AsnEncodingRules.DER); body.PushSequence(); body.WriteEncodedValue(data);
            Algorithm(body, oid); body.WriteBitString(signature);
            if (certificates.Count != 0)
            {
                body.PushSequence(Explicit(0)); body.PushSequence();
                foreach (var certificate in certificates)
                {
                    token.ThrowIfCancellationRequested(); byte[] raw = certificate.RawData;
                    try { body.WriteEncodedValue(raw); } finally { Array.Clear(raw); }
                }
                body.PopSequence(); body.PopSequence(Explicit(0));
            }
            body.PopSequence(); basic = body.Encode();
            var envelope = new AsnWriter(AsnEncodingRules.DER); envelope.PushSequence(); envelope.WriteEnumeratedValue(ProtocolStatus.Successful);
            envelope.PushSequence(Explicit(0)); envelope.PushSequence(); envelope.WriteObjectIdentifier("1.3.6.1.5.5.7.48.1.1");
            envelope.WriteOctetString(basic); envelope.PopSequence(); envelope.PopSequence(Explicit(0)); envelope.PopSequence();
            token.ThrowIfCancellationRequested(); byte[] result = envelope.Encode();
            if (result.Length <= 16384) return result;
            Array.Clear(result); throw new InvalidOperationException("The fixed OCSP input exceeded its cap.");
        }
        finally { if (data is not null) Array.Clear(data); if (signature is not null) Array.Clear(signature); if (basic is not null) Array.Clear(basic); }
    }

    private static byte[] Crl(X509Certificate2 issuer, RSA key, byte[]? revokedSerial, CancellationToken token, bool stale = false)
    {
        token.ThrowIfCancellationRequested(); byte[] ski = Convert.FromHexString(issuer.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single().SubjectKeyIdentifier!);
        byte[]? tbs = null, signature = null;
        try
        {
            var body = new AsnWriter(AsnEncodingRules.DER); body.PushSequence(); body.WriteInteger(1); Algorithm(body, "1.2.840.113549.1.1.11");
            body.WriteEncodedValue(issuer.SubjectName.RawData); body.WriteUtcTime(stale ? Instant.AddDays(-3) : Instant.AddHours(-1));
            body.WriteUtcTime(stale ? Instant.AddDays(-2) : Instant.AddDays(1));
            if (revokedSerial is not null)
            {
                body.PushSequence(); body.PushSequence(); body.WriteIntegerUnsigned(revokedSerial);
                body.WriteUtcTime(Instant.AddHours(-2)); body.PopSequence(); body.PopSequence();
            }
            body.PushSequence(Explicit(0)); body.PushSequence();
            var aki = new AsnWriter(AsnEncodingRules.DER); aki.PushSequence(); aki.WriteOctetString(ski, new Asn1Tag(TagClass.ContextSpecific, 0)); aki.PopSequence();
            Extension(body, "2.5.29.35", false, aki.Encode());
            var number = new AsnWriter(AsnEncodingRules.DER); number.WriteInteger(1); Extension(body, "2.5.29.20", false, number.Encode());
            body.PopSequence(); body.PopSequence(Explicit(0)); body.PopSequence(); tbs = body.Encode();
            token.ThrowIfCancellationRequested(); signature = key.SignData(tbs, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var envelope = new AsnWriter(AsnEncodingRules.DER); envelope.PushSequence(); envelope.WriteEncodedValue(tbs);
            Algorithm(envelope, "1.2.840.113549.1.1.11"); envelope.WriteBitString(signature); envelope.PopSequence();
            token.ThrowIfCancellationRequested(); return envelope.Encode();
        }
        finally { Array.Clear(ski); if (tbs is not null) Array.Clear(tbs); if (signature is not null) Array.Clear(signature); }
    }
}
