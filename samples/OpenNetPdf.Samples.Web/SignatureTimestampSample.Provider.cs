using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureTimestampSample
{
    private const string Sha256 = "2.16.840.1.101.3.4.2.1";
    private const string TstInfo = "1.2.840.113549.1.9.16.1.4";
    private const string Policy = "1.3.6.1.4.1.55555.1";
    private const string Ess = "1.2.840.113549.1.9.16.2.47";

    // This is a closed, bounded, request-owned teaching TSA, never a transport or
    // general CMS encoder. No caller request memory or private key is exported.
    internal sealed class TeachingTsa : IDisposable
    {
        private readonly RSA key;
        private readonly X509Certificate2 certificate;
        private readonly bool ownsIdentity;
        private readonly DateTimeOffset generationTime = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        private readonly int? accuracySeconds;
        private readonly List<byte[]> owned = [];
        private byte[]? previousNonce;
        internal int Calls, AsyncCalls;
        internal bool Disposed, DistinctNonces = true;
        internal TeachingTsa(string variant)
        {
            key = RSA.Create(2048); ownsIdentity = true;
            try
            {
                var request = new CertificateRequest("CN=AM request-owned timestamp teaching identity", key,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
                if (variant != "eku-missing")
                {
                    var purposes = new OidCollection { new("1.3.6.1.5.5.7.3.8") };
                    if (variant == "eku-extra") purposes.Add(new("1.3.6.1.5.5.7.3.3"));
                    request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(purposes, variant != "eku-noncritical"));
                }
                certificate = request.CreateSelfSigned(new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero),
                    new(2035, 1, 1, 0, 0, 0, TimeSpan.Zero));
            }
            catch { key.Dispose(); throw; }
        }

        // Explicit request-owned identity: remains borrowed for this instance's
        // lifetime; this instance never disposes the caller's key/certificate.
        internal TeachingTsa(RSA key, X509Certificate2 certificate, DateTimeOffset generationTime, int? accuracySeconds)
        {
            if (accuracySeconds is < 0 or > 86400) throw new ArgumentOutOfRangeException(nameof(accuracySeconds));
            this.key = key; this.certificate = certificate;
            this.generationTime = generationTime; this.accuracySeconds = accuracySeconds;
        }

        internal ReadOnlyMemory<byte> Respond(ReadOnlySpan<byte> borrowed, CancellationToken token, string variant,
            CancellationTokenSource? cancellation = null)
        {
            Calls++; token.ThrowIfCancellationRequested();
            if (variant == "provider-throw") throw new TeachingTsaFailure();
            if (variant == "provider-cancel") { cancellation!.Cancel(); token.ThrowIfCancellationRequested(); }
            if (borrowed.Length > 4096) throw new InvalidOperationException("Teaching request cap exceeded.");
            byte[] requestBytes = Own(borrowed.ToArray());
            var reader = new AsnReader(requestBytes, AsnEncodingRules.DER);
            var request = reader.ReadSequence();
            if (request.ReadInteger() != 1) throw new InvalidOperationException("Unexpected teaching request version.");
            var imprint = request.ReadSequence(); var algorithm = imprint.ReadSequence();
            if (algorithm.ReadObjectIdentifier() != Sha256) throw new InvalidOperationException("Unexpected imprint algorithm.");
            if (algorithm.HasData) algorithm.ReadNull(); algorithm.ThrowIfNotEmpty();
            byte[] hash = Own(imprint.ReadOctetString()); imprint.ThrowIfNotEmpty();
            string policy = request.HasData && request.PeekTag().HasSameClassAndValue(Asn1Tag.ObjectIdentifier)
                ? request.ReadObjectIdentifier() : Policy;
            byte[] nonce = Own(request.ReadIntegerBytes().ToArray());
            if (request.HasData && !request.ReadBoolean()) throw new InvalidOperationException("Teaching TSA requires certReq.");
            request.ThrowIfNotEmpty(); reader.ThrowIfNotEmpty();
            if (hash.Length != 32 || nonce.Length > 33) throw new InvalidOperationException("Unexpected teaching request bounds.");
            if (previousNonce is not null) DistinctNonces &= !nonce.AsSpan().SequenceEqual(previousNonce);
            byte[] selectedNonce = variant == "nonce-replay" && previousNonce is not null ? previousNonce : nonce;
            previousNonce = nonce;
            if (variant == "nonce-wrong") selectedNonce = Own(new byte[] { 1 });
            if (variant == "imprint-wrong") hash[0] ^= 1;
            if (variant == "policy-wrong") policy = "1.3.6.1.4.1.55555.2";
            if (variant == "malformed-response") return Own(new byte[] { 0x30, 0x03, 0x02 });
            byte[] tokenBytes = Token(hash, selectedNonce, policy, variant);
            byte[] response = Own(Der(w => {
                w.PushSequence(); w.PushSequence(); w.WriteInteger(variant == "rejected" ? 2 : variant == "granted-mods" ? 1 : 0);
                w.PopSequence(); if (variant != "rejected") w.WriteEncodedValue(tokenBytes); w.PopSequence();
            }));
            if (response.Length > 32768) throw new InvalidOperationException("Teaching response cap exceeded.");
            return response;
        }

        internal ValueTask<ReadOnlyMemory<byte>> RespondAsync(ReadOnlyMemory<byte> request, CancellationToken token,
            string variant, CancellationTokenSource? cancellation = null)
        { AsyncCalls++; return ValueTask.FromResult(Respond(request.Span, token, variant, cancellation)); }

        private byte[] Token(byte[] imprint, byte[] nonce, string policy, string variant)
        {
            byte[] content = Own(Der(w => {
                w.PushSequence(); w.WriteInteger(1); w.WriteObjectIdentifier(policy);
                w.PushSequence(); Algorithm(w, Sha256); w.WriteOctetString(imprint); w.PopSequence();
                w.WriteInteger(Calls); w.WriteGeneralizedTime(generationTime, omitFractionalSeconds: true);
                if (accuracySeconds is { } seconds) { w.PushSequence(); w.WriteInteger(seconds); w.PopSequence(); }
                else if (variant == "accuracy") {
                    w.PushSequence(); w.WriteInteger(1); w.WriteInteger(1, new Asn1Tag(TagClass.ContextSpecific, 0)); w.PopSequence();
                    w.WriteBoolean(true);
                }
                if (variant != "nonce-missing") w.WriteInteger(nonce);
                w.PopSequence();
            }));
            HashAlgorithmName digest = variant == "unsupported-digest" ? HashAlgorithmName.SHA1
                : variant == "sha384" ? HashAlgorithmName.SHA384
                : variant == "sha512" ? HashAlgorithmName.SHA512 : HashAlgorithmName.SHA256;
            string digestOid = variant == "unsupported-digest" ? "1.3.14.3.2.26"
                : variant == "sha384" ? "2.16.840.1.101.3.4.2.2"
                : variant == "sha512" ? "2.16.840.1.101.3.4.2.3" : Sha256;
            // SHA1 is authored only as a deliberately unsupported token control.
            byte[] contentHash = Own(digest == HashAlgorithmName.SHA1 ? SHA1.HashData(content)
                : digest == HashAlgorithmName.SHA384 ? SHA384.HashData(content)
                : digest == HashAlgorithmName.SHA512 ? SHA512.HashData(content) : SHA256.HashData(content));
            byte[] cert = Own(certificate.Export(X509ContentType.Cert));
            byte[] certHash = Own(SHA256.HashData(cert)); if (variant == "ess-wrong") certHash[0] ^= 1;
            byte[] ess = Own(Der(w => {
                w.PushSequence(); w.PushSequence(); w.PushSequence();
                if (variant is "ess-explicit-default" or "ess-null") Algorithm(w, Sha256, variant == "ess-null");
                w.WriteOctetString(certHash); w.PopSequence(); w.PopSequence(); w.PopSequence();
            }));
            byte[] attributes = Own(Der(w => {
                w.PushSetOf(); Attribute(w, "1.2.840.113549.1.9.3", value => value.WriteObjectIdentifier(TstInfo));
                Attribute(w, "1.2.840.113549.1.9.4", value => value.WriteOctetString(contentHash));
                if (variant != "ess-missing") Attribute(w, Ess, value => value.WriteEncodedValue(ess));
                if (variant == "ess-duplicate") Attribute(w, Ess, value => value.WriteEncodedValue(ess));
                w.PopSetOf();
            }));
            byte[] signature = Own(key.SignData(attributes, digest, RSASignaturePadding.Pkcs1));
            if (variant == "signature-wrong") signature[0] ^= 1;
            byte[] implicitAttributes = Own(attributes.ToArray()); implicitAttributes[0] = 0xa0;
            byte[] serial = Own(certificate.GetSerialNumber()); Array.Reverse(serial);
            return Own(Der(w => {
                w.PushSequence(); w.WriteObjectIdentifier("1.2.840.113549.1.7.2");
                w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)); w.PushSequence(); w.WriteInteger(3);
                w.PushSetOf(); Algorithm(w, digestOid); w.PopSetOf();
                w.PushSequence(); w.WriteObjectIdentifier(TstInfo);
                w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)); w.WriteOctetString(content);
                w.PopSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)); w.PopSequence();
                w.PushSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, true)); w.WriteEncodedValue(cert);
                w.PopSetOf(new Asn1Tag(TagClass.ContextSpecific, 0, true));
                w.PushSetOf(); w.PushSequence(); w.WriteInteger(1); w.PushSequence();
                w.WriteEncodedValue(certificate.IssuerName.RawData); w.WriteIntegerUnsigned(serial); w.PopSequence();
                Algorithm(w, digestOid); w.WriteEncodedValue(implicitAttributes);
                Algorithm(w, "1.2.840.113549.1.1.1", true); w.WriteOctetString(signature);
                w.PopSequence(); w.PopSetOf(); w.PopSequence();
                w.PopSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true)); w.PopSequence();
            }));
        }
        private byte[] Own(byte[] bytes) { owned.Add(bytes); return bytes; }
        public void Dispose()
        {
            if (Disposed) return; Disposed = true;
            try { if (ownsIdentity) certificate.Dispose(); }
            finally { try { if (ownsIdentity) key.Dispose(); } finally { foreach (var bytes in owned) Array.Clear(bytes); } }
        }
    }
    private sealed class TeachingTsaFailure : Exception { }
    private static byte[] Der(Action<AsnWriter> write) { var writer = new AsnWriter(AsnEncodingRules.DER); write(writer); return writer.Encode(); }
    private static void Algorithm(AsnWriter writer, string oid, bool withNull = false)
    { writer.PushSequence(); writer.WriteObjectIdentifier(oid); if (withNull) writer.WriteNull(); writer.PopSequence(); }
    private static void Attribute(AsnWriter writer, string oid, Action<AsnWriter> value)
    { writer.PushSequence(); writer.WriteObjectIdentifier(oid); writer.PushSetOf(); value(writer); writer.PopSetOf(); writer.PopSequence(); }
}
