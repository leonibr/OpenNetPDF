using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureRevocationSample
{
    internal static readonly string[] Recipes = ["complete-empty", "complete-unrelated", "leaf-revoked", "certificate-hold",
        "future-revocation", "stale", "future", "missing", "wrong-issuer", "wrong-aki", "issuer-no-crlsign",
        "tampered-signature", "delta", "indirect", "scoped", "remove-from-crl", "duplicate-serial", "duplicate-artifacts",
        "conflicting-evidence", "stale-revoked-conflict", "missing-next-update", "missing-crl-number", "unknown-critical",
        "malformed-der", "chain-complete", "chain-missing-intermediate-crl", "intermediate-revoked", "default-not-evaluated"];
    private static readonly DateTimeOffset EvaluationInstant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RootStart = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RootEnd = new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LeafStart = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LeafEnd = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class TeachingSource(byte[] bytes, byte[][] anchors, byte[][] intermediates, byte[][] evidence) : IDisposable
    {
        internal byte[] Bytes { get; } = bytes;
        internal byte[][] Anchors { get; } = anchors;
        internal byte[][] Intermediates { get; } = intermediates;
        internal byte[][] Evidence { get; } = evidence;
        internal bool Closed;
        public void Dispose()
        {
            if (Closed) return; Closed = true;
            Array.Clear(Bytes);
            foreach (var array in Anchors.Concat(Intermediates).Concat(Evidence)) Array.Clear(array);
        }
    }

    private static TeachingSource Create(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        bool chain = recipe is "chain-complete" or "chain-missing-intermediate-crl" or "intermediate-revoked";
        using RSA rootKey = RSA.Create(2048);
        var rootRequest = new CertificateRequest("CN=AM direct CRL teaching root", rootKey,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        CaExtensions(rootRequest, recipe != "issuer-no-crlsign");
        using var root = rootRequest.CreateSelfSigned(RootStart, RootEnd);
        token.ThrowIfCancellationRequested();
        using RSA? middleKey = chain ? RSA.Create(2048) : null;
        using var middle = chain ? Intermediate(root, rootKey, middleKey!, token) : null;
        using RSA leafKey = RSA.Create(2048);
        var leafRequest = new CertificateRequest("CN=AM offline revocation document signer", leafKey,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        leafRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(leafRequest.PublicKey, false));
        using var leaf = leafRequest.Create((middle ?? root).SubjectName,
            X509SignatureGenerator.CreateForRSA(middleKey ?? rootKey, RSASignaturePadding.Pkcs1), LeafStart, LeafEnd, new byte[] { 0x23, 0x41 });
        token.ThrowIfCancellationRequested();
        byte[]? bytes = null; var anchors = new List<byte[]>(); var intermediates = new List<byte[]>(); var evidence = new List<byte[]>();
        try
        {
            bytes = SignatureIntegritySample.CreateSourceWithCertificate("signed-attributes", leafKey, leaf, [], token);
            anchors.Add(root.RawData);
            if (chain) intermediates.Add(middle!.RawData);
            var issuer = middle ?? root; var issuerKey = middleKey ?? rootKey;
            if (recipe == "malformed-der") evidence.Add([0x30, 0x01, 0x00]);
            else if (recipe != "missing")
            {
                evidence.Add(Crl(issuer, issuerKey, recipe, 1, token));
                if (recipe == "duplicate-artifacts") evidence.Add(evidence[0].ToArray());
                if (recipe is "conflicting-evidence" or "stale-revoked-conflict")
                    evidence.Add(Crl(issuer, issuerKey, "complete-empty", 2, token));
            }
            if (chain && recipe != "chain-missing-intermediate-crl")
                evidence.Add(Crl(root, rootKey, recipe == "intermediate-revoked" ? "revoke-intermediate" : "complete-empty", 2, token));
            token.ThrowIfCancellationRequested();
            var result = new TeachingSource(bytes, anchors.ToArray(), intermediates.ToArray(), evidence.ToArray());
            bytes = null; anchors.Clear(); intermediates.Clear(); evidence.Clear(); return result;
        }
        finally
        {
            if (bytes is not null) Array.Clear(bytes);
            foreach (var array in anchors.Concat(intermediates).Concat(evidence)) Array.Clear(array);
        }
    }

    private static void CaExtensions(CertificateRequest request, bool crlSign)
    {
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign
            | (crlSign ? X509KeyUsageFlags.CrlSign : 0), true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
    }
    private static X509Certificate2 Intermediate(X509Certificate2 root, RSA rootKey, RSA key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var request = new CertificateRequest("CN=AM offline revocation intermediate", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        CaExtensions(request, true);
        var certificate = request.Create(root.SubjectName, X509SignatureGenerator.CreateForRSA(rootKey, RSASignaturePadding.Pkcs1),
            new(2021, 1, 1, 0, 0, 0, TimeSpan.Zero), new(2038, 1, 1, 0, 0, 0, TimeSpan.Zero), new byte[] { 0x12, 0x31 });
        try { token.ThrowIfCancellationRequested(); return certificate; }
        catch { certificate.Dispose(); throw; }
    }
}
