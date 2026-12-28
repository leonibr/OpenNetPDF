using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureOcspSample
{
    internal static readonly string[] Recipes = ["issuer-name", "issuer-key", "certid-sha1", "signature-sha384", "signature-sha512",
        "revoked", "unknown", "future-revocation", "no-next-update", "stale", "future", "produced-future", "produced-before-this",
        "wrong-name-hash", "wrong-key-hash", "wrong-serial", "wrong-responder", "tampered", "duplicate-matching", "two-responses",
        "duplicate-certs", "ambiguous-responder", "unsupported-signature", "unknown-critical", "malformed-der", "try-later",
        "delegated-nocheck", "delegated-crl", "delegated-missing-crl", "delegated-revoked", "delegated-wrong-eku",
        "delegated-wrong-usage", "delegated-expired", "delegated-wrong-issuer", "conflicting-ocsp", "mixed-crl-conflict",
        "chain-complete", "chain-missing", "default-not-evaluated"];
    private static readonly DateTimeOffset Instant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset End = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private sealed record EvidenceInput(PdfSignatureRevocationEvidenceKind Kind, byte[] Bytes);
    private sealed class TeachingSource(byte[] pdf, byte[][] anchors, byte[][] intermediates, EvidenceInput[] evidence) : IDisposable
    {
        internal byte[] Pdf { get; } = pdf;
        internal byte[][] Anchors { get; } = anchors;
        internal byte[][] Intermediates { get; } = intermediates;
        internal EvidenceInput[] Evidence { get; } = evidence;
        internal bool Closed;
        public void Dispose()
        {
            if (Closed) return; Closed = true; Array.Clear(Pdf);
            foreach (var value in Anchors) Array.Clear(value);
            foreach (var value in Intermediates) Array.Clear(value);
            foreach (var value in Evidence) Array.Clear(value.Bytes);
        }
    }

    private static TeachingSource Create(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        bool chain = recipe is "chain-complete" or "chain-missing";
        bool delegated = recipe.StartsWith("delegated-", StringComparison.Ordinal) || recipe is "duplicate-certs" or "ambiguous-responder";
        using RSA rootKey = RSA.Create(2048);
        var rootRequest = Request("CN=AM offline OCSP root", rootKey, ca: true);
        using var root = rootRequest.CreateSelfSigned(new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using RSA? middleKey = chain ? RSA.Create(2048) : null;
        using var middle = chain ? Issue(Request("CN=AM offline OCSP intermediate", middleKey!, true), root, rootKey, [0x12, 0x31], token) : null;
        var issuer = middle ?? root; var issuerKey = middleKey ?? rootKey;
        using RSA leafKey = RSA.Create(2048);
        using var leaf = Issue(Request("CN=AM offline OCSP document signer", leafKey, false), issuer, issuerKey, [0x23, 0x41], token);
        using RSA? responderKey = delegated ? RSA.Create(2048) : null;
        using RSA? wrongKey = recipe == "delegated-wrong-issuer" ? RSA.Create(2048) : null;
        using var wrongIssuer = wrongKey is null ? null : Request("CN=AM unrelated responder issuer", wrongKey, true)
            .CreateSelfSigned(new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var responder = delegated ? Responder(responderKey!, wrongIssuer ?? issuer, wrongKey ?? issuerKey, recipe, [0x42, 0x01], token) : null;
        using var ambiguous = recipe == "ambiguous-responder"
            ? Responder(responderKey!, issuer, issuerKey, recipe, [0x42, 0x02], token) : null;
        byte[]? pdf = null; var anchors = new List<byte[]>(); var intermediates = new List<byte[]>(); var evidence = new List<EvidenceInput>();
        try
        {
            pdf = SignatureIntegritySample.CreateSourceWithCertificate("signed-attributes", leafKey, leaf, [], token);
            anchors.Add(root.RawData); if (chain) intermediates.Add(middle!.RawData);
            X509Certificate2[] certificates = !delegated ? [] : recipe == "duplicate-certs" ? [responder!, responder!]
                : ambiguous is not null ? [responder!, ambiguous] : [responder!];
            byte[] ocsp = recipe == "malformed-der" ? [0x30, 0x01, 0x00]
                : Ocsp(issuer, responder ?? issuer, responderKey ?? issuerKey, certificates, [0x23, 0x41], recipe, token);
            evidence.Add(new(PdfSignatureRevocationEvidenceKind.Ocsp, ocsp));
            if (recipe == "conflicting-ocsp") evidence.Add(new(PdfSignatureRevocationEvidenceKind.Ocsp,
                Ocsp(issuer, issuer, issuerKey, [], [0x23, 0x41], "issuer-name", token)));
            if (recipe is "delegated-crl" or "delegated-revoked") evidence.Add(new(PdfSignatureRevocationEvidenceKind.Crl,
                Crl(issuer, issuerKey, recipe == "delegated-revoked" ? new byte[] { 0x42, 0x01 } : null, token)));
            if (recipe == "mixed-crl-conflict") evidence.Add(new(PdfSignatureRevocationEvidenceKind.Crl,
                Crl(issuer, issuerKey, [0x23, 0x41], token)));
            if (chain && recipe != "chain-missing") evidence.Add(new(PdfSignatureRevocationEvidenceKind.Ocsp,
                Ocsp(root, root, rootKey, [], [0x12, 0x31], "issuer-name", token)));
            token.ThrowIfCancellationRequested();
            var result = new TeachingSource(pdf, anchors.ToArray(), intermediates.ToArray(), evidence.ToArray());
            pdf = null; anchors.Clear(); intermediates.Clear(); evidence.Clear(); return result;
        }
        finally
        {
            if (pdf is not null) Array.Clear(pdf);
            foreach (var value in anchors) Array.Clear(value);
            foreach (var value in intermediates) Array.Clear(value);
            foreach (var value in evidence) Array.Clear(value.Bytes);
        }
    }
    private static CertificateRequest Request(string name, RSA key, bool ca)
    {
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(ca, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(ca ? X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign : X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false)); return request;
    }
    private static X509Certificate2 Issue(CertificateRequest request, X509Certificate2 issuer, RSA key, byte[] serial, CancellationToken token,
        DateTimeOffset? begin = null, DateTimeOffset? end = null)
    {
        token.ThrowIfCancellationRequested();
        var certificate = request.Create(issuer.SubjectName, X509SignatureGenerator.CreateForRSA(key, RSASignaturePadding.Pkcs1), begin ?? Start, end ?? End, serial);
        try { token.ThrowIfCancellationRequested(); return certificate; }
        catch { certificate.Dispose(); throw; }
    }
    private static X509Certificate2 Responder(RSA key, X509Certificate2 issuer, RSA issuerKey, string recipe, byte[] serial, CancellationToken token)
    {
        var request = new CertificateRequest("CN=AM delegated OCSP responder", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(recipe == "delegated-wrong-usage"
            ? X509KeyUsageFlags.KeyEncipherment : X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection {
            new(recipe == "delegated-wrong-eku" ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.9") }, false));
        if (recipe is not ("delegated-crl" or "delegated-missing-crl" or "delegated-revoked"))
            request.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.48.1.5", new byte[] { 0x05, 0x00 }, false));
        return Issue(request, issuer, issuerKey, serial, token,
            recipe == "delegated-expired" ? new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero) : null,
            recipe == "delegated-expired" ? new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero) : null);
    }

    // Provider demos retain only these request-owned issuer keys until callbacks
    // finish. Offline Create and its 39 recipe defaults remain unchanged.
    internal sealed class ProviderTeachingSource : IDisposable
    {
        private RSA? rootKey, middleKey;
        private X509Certificate2? root, middle;
        internal byte[] Pdf { get; private set; } = [];
        internal byte[] Anchor { get; private set; } = [];
        internal byte[] IntermediateDer { get; private set; } = [];
        internal byte[] Target { get; private set; } = [];
        internal bool Closed { get; private set; }
        internal ProviderTeachingSource(bool chain, CancellationToken token,
            Action<SignatureIntegritySample.ProducerFacts>? producerFacts = null, string? catalogExtensionEntries = null)
        {
            try
            {
                token.ThrowIfCancellationRequested(); rootKey = RSA.Create(2048);
                root = Request("CN=AM in-memory provider root", rootKey, true).CreateSelfSigned(
                    new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero));
                if (chain)
                {
                    middleKey = RSA.Create(2048);
                    middle = Issue(Request("CN=AM in-memory provider intermediate", middleKey, true), root, rootKey, [0x12, 0x31], token);
                    IntermediateDer = middle.RawData;
                }
                using RSA leafKey = RSA.Create(2048);
                using var leaf = Issue(Request("CN=AM in-memory provider signer", leafKey, false), middle ?? root, middleKey ?? rootKey, [0x23, 0x41], token);
                Pdf = SignatureIntegritySample.CreateSourceWithCertificate("signed-attributes", leafKey, leaf, [], token,
                    producerFacts: producerFacts, catalogExtensionEntries: catalogExtensionEntries);
                Anchor = root.RawData; Target = leaf.RawData; token.ThrowIfCancellationRequested();
            }
            catch { Dispose(); throw; }
        }
        internal byte[] Response(ReadOnlyMemory<byte> target, ReadOnlyMemory<byte> issuer, bool crl,
            ReadOnlyMemory<byte> nonce, string profile, CancellationToken token)
        {
            if (Closed) throw new ObjectDisposedException(nameof(ProviderTeachingSource));
            bool intermediateTarget = IntermediateDer.Length != 0 && target.Span.SequenceEqual(IntermediateDer);
            if (!intermediateTarget && !target.Span.SequenceEqual(Target))
                throw new InvalidOperationException("The fixed provider received an unknown target.");
            var actualIssuer = intermediateTarget ? root! : middle ?? root!;
            byte[] expected = actualIssuer.RawData;
            try
            {
                if (!issuer.Span.SequenceEqual(expected)) throw new InvalidOperationException("The fixed provider received an unknown issuer.");
            }
            finally { Array.Clear(expected); }
            var key = intermediateTarget ? rootKey! : middleKey ?? rootKey!;
            byte[] serial = intermediateTarget ? [0x12, 0x31] : [0x23, 0x41];
            return crl ? Crl(actualIssuer, key, profile == "revoked" ? serial : null, token, stale: profile == "stale")
                : Ocsp(actualIssuer, actualIssuer, key, [], serial, profile, token, nonce);
        }
        internal byte[] Initial(bool crl, string profile, CancellationToken token)
        {
            if (Closed) throw new ObjectDisposedException(nameof(ProviderTeachingSource));
            byte[] issuer = (middle ?? root!).RawData;
            try { return Response(Target, issuer, crl, default, profile, token); }
            finally { Array.Clear(issuer); }
        }
        public void Dispose()
        {
            if (Closed) return; Closed = true;
            try { middle?.Dispose(); }
            finally
            {
                try { root?.Dispose(); }
                finally
                {
                    try { middleKey?.Dispose(); }
                    finally
                    {
                        rootKey?.Dispose(); middle = root = null; middleKey = rootKey = null;
                        Array.Clear(Pdf); Array.Clear(Anchor); Array.Clear(IntermediateDer); Array.Clear(Target);
                    }
                }
            }
        }
    }
}
