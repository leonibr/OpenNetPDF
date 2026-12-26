using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureTrustSample
{
    internal static readonly string[] Recipes = ["explicit-root", "supplied-intermediate", "embedded-intermediate",
        "missing-intermediate", "wrong-root", "expired-leaf", "future-leaf", "invalid-leaf-usage",
        "invalid-ca-constraints", "default-no-trust", "partial-coverage", "invalid-integrity",
        "duplicate-anchors", "duplicate-intermediates", "two-signers", "unsupported-certificate-algorithm"];
    private static readonly DateTimeOffset EvaluationInstant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RootStart = new(2020, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset RootEnd = new(2040, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LeafStart = new(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LeafEnd = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private sealed class TeachingSource(byte[] bytes, byte[][] anchors, byte[][] intermediates, DateTimeOffset instant) : IDisposable
    {
        internal byte[] Bytes { get; } = bytes;
        internal byte[][] Anchors { get; } = anchors;
        internal byte[][] Intermediates { get; } = intermediates;
        internal DateTimeOffset Instant { get; } = instant;
        public void Dispose()
        {
            Array.Clear(Bytes);
            foreach (var der in Anchors) Array.Clear(der);
            foreach (var der in Intermediates) Array.Clear(der);
        }
    }

    // Original request-time teaching certificates, not a certificate service.
    // Every key/handle is disposed before the owned PDF/DER buffers return.
    private static TeachingSource Create(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested();
        bool ec = recipe == "unsupported-certificate-algorithm";
        bool middle = recipe is "supplied-intermediate" or "embedded-intermediate" or "missing-intermediate"
            or "invalid-ca-constraints" or "duplicate-intermediates";
        using RSA? rootKey = ec ? null : RSA.Create(2048);
        using ECDsa? ecRootKey = ec ? ECDsa.Create(ECCurve.NamedCurves.nistP256) : null;
        token.ThrowIfCancellationRequested();
        var rootRequest = ec
            ? new CertificateRequest("CN=AM unsupported-algorithm teaching root", ecRootKey!, HashAlgorithmName.SHA256)
            : new CertificateRequest("CN=AM explicit teaching root", rootKey!, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        CaExtensions(rootRequest, true);
        using var root = rootRequest.CreateSelfSigned(RootStart, RootEnd);
        token.ThrowIfCancellationRequested();
        using RSA? middleKey = middle ? RSA.Create(2048) : null;
        using var issuer = middle ? Intermediate(root, rootKey!, middleKey!, recipe == "invalid-ca-constraints", token) : null;
        using RSA leafKey = RSA.Create(2048);
        token.ThrowIfCancellationRequested();
        var leafRequest = new CertificateRequest("CN=AM request-owned document signer", leafKey,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(recipe == "invalid-leaf-usage"
            ? X509KeyUsageFlags.KeyEncipherment : X509KeyUsageFlags.DigitalSignature, true));
        leafRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(leafRequest.PublicKey, false));
        var generator = middle ? X509SignatureGenerator.CreateForRSA(middleKey!, RSASignaturePadding.Pkcs1)
            : ec ? X509SignatureGenerator.CreateForECDsa(ecRootKey!)
            : X509SignatureGenerator.CreateForRSA(rootKey!, RSASignaturePadding.Pkcs1);
        using var leaf = leafRequest.Create((issuer ?? root).SubjectName, generator, LeafStart, LeafEnd, new byte[] { 0x23, 0x41 });
        token.ThrowIfCancellationRequested();
        byte[]? bytes = null; var anchors = new List<byte[]>(); var intermediates = new List<byte[]>();
        try
        {
            string nativeRecipe = recipe switch { "partial-coverage" => "partial-coverage",
                "invalid-integrity" => "pdf-tamper", "two-signers" => "two-signers", _ => "signed-attributes" };
            X509Certificate2[] embedded = recipe == "embedded-intermediate" ? [issuer!] : [];
            bytes = SignatureIntegritySample.CreateSourceWithCertificate(nativeRecipe, leafKey, leaf, embedded, token);
            if (recipe == "wrong-root")
            {
                using RSA wrongKey = RSA.Create(2048);
                token.ThrowIfCancellationRequested();
                var wrong = new CertificateRequest("CN=AM different teaching root", wrongKey,
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                CaExtensions(wrong, true);
                using var certificate = wrong.CreateSelfSigned(RootStart, RootEnd);
                token.ThrowIfCancellationRequested(); anchors.Add(certificate.RawData);
            }
            else anchors.Add(root.RawData);
            if (recipe == "duplicate-anchors") anchors.Add(root.RawData);
            if (recipe is "supplied-intermediate" or "invalid-ca-constraints" or "duplicate-intermediates")
                intermediates.Add(issuer!.RawData);
            if (recipe == "duplicate-intermediates") intermediates.Add(issuer!.RawData);
            var instant = recipe switch { "expired-leaf" => new DateTimeOffset(2031, 1, 1, 0, 0, 0, TimeSpan.Zero),
                "future-leaf" => new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero), _ => EvaluationInstant };
            token.ThrowIfCancellationRequested();
            var result = new TeachingSource(bytes, anchors.ToArray(), intermediates.ToArray(), instant);
            bytes = null; anchors.Clear(); intermediates.Clear(); return result;
        }
        finally
        {
            if (bytes is not null) Array.Clear(bytes);
            foreach (var der in anchors) Array.Clear(der);
            foreach (var der in intermediates) Array.Clear(der);
        }
    }

    private static X509Certificate2 Intermediate(X509Certificate2 root, RSA rootKey, RSA key, bool invalid, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var request = new CertificateRequest("CN=AM teaching intermediate", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        CaExtensions(request, !invalid);
        var certificate = request.Create(root.SubjectName, X509SignatureGenerator.CreateForRSA(rootKey, RSASignaturePadding.Pkcs1),
            new DateTimeOffset(2021, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2038, 1, 1, 0, 0, 0, TimeSpan.Zero), new byte[] { 0x12, 0x31 });
        try { token.ThrowIfCancellationRequested(); return certificate; }
        catch { certificate.Dispose(); throw; }
    }
    private static void CaExtensions(CertificateRequest request, bool ca)
    {
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(ca, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
    }
}
