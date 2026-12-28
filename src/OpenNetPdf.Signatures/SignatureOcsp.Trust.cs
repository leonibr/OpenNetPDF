using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace OpenNetPdf;

internal delegate PdfSignatureRevocationReason SignatureOcspPathAuthorization(CmsCertificate responder,
    CmsCertificate[] path, int issuerIndex, DateTimeOffset producedAt);

internal sealed partial class SignatureTrustSession
{
    // Shared explicit native engine policy for document and delegated responder paths.
    private static void ConfigureChainPolicy(X509ChainPolicy policy, DateTimeOffset time)
    {
        policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        policy.RevocationMode = X509RevocationMode.NoCheck;
        policy.VerificationFlags = X509VerificationFlags.NoFlag;
        policy.DisableCertificateDownloads = true;
        policy.VerificationTime = time.UtcDateTime;
        policy.VerificationTimeIgnored = false;
    }

    private PdfSignatureRevocationReason AuthorizeOcspResponder(CmsCertificate responder, CmsCertificate[] path,
        int issuerIndex, DateTimeOffset producedAt)
    {
        var budget = TrustBudget; var settings = TrustSettings;
        if (responder.KeyFailure is not null || !SignatureCms.TrustCertificateProfile(responder, budget))
            return PdfSignatureRevocationReason.UnsupportedProfile;
        if (!budget.Equal(responder.Issuer.Span, path[issuerIndex].Subject.Span))
            return PdfSignatureRevocationReason.UnauthorizedResponder;
        int count = 1 + path.Length - issuerIndex;
        if (count > settings.Depth) throw budget.Limit("MaxPathDepth");
        // Both policy instants must be fundable before native certificate loading.
        budget.Admit("MaxChainBuilds", 2, settings.Builds);
        long allowance = checked(1048576L + 262144L * settings.Depth + 1048576L + 8L * responder.Der.Length);
        for (int index = issuerIndex; index < path.Length; index++)
            allowance = checked(allowance + 1048576L + 8L * path[index].Der.Length);
        budget.Reserve(allowance); budget.Reserve(64L + 8L * count);
        budget.Reserve(80); var chains = new X509Chain?[2];
        var loaded = new X509Certificate2?[count]; Exception? primary = null;
        try
        {
            for (int index = 0; index < count; index++)
            {
                var certificate = index == 0 ? responder : path[issuerIndex + index - 1];
                budget.Work(4096L + certificate.Der.Length + 16L * certificate.KeyBits); budget.Check();
                loaded[index] = X509CertificateLoader.LoadCertificate(certificate.Der.Span); budget.Check();
            }
            for (int pass = 0; pass < 2; pass++)
            {
                budget.Reserve(128); budget.Work(4096); budget.Check();
                var chain = chains[pass] = new X509Chain();
                ConfigureChainPolicy(chain.ChainPolicy, pass == 0 ? settings.Time : producedAt);
                chain.ChainPolicy.ApplicationPolicy.Add(new Oid("1.3.6.1.5.5.7.3.9"));
                // The sole root and all remaining issuer elements come from the selected
                // document path, never a second trust store or a responder-provided path.
                chain.ChainPolicy.CustomTrustStore.Add(loaded[^1]!);
                for (int index = 1; index < count; index++) chain.ChainPolicy.ExtraStore.Add(loaded[index]!);
                budget.Check(); bool accepted = chain.Build(loaded[0]!); budget.Check();
                if (chain.ChainElements.Count > settings.Depth) throw budget.Limit("MaxPathDepth");
                if (chain.ChainElements.Count != count) return PdfSignatureRevocationReason.UnauthorizedResponder;
                for (int index = 0; index < count; index++)
                {
                    budget.Work(1);
                    var expected = index == 0 ? responder : path[issuerIndex + index - 1];
                    if (!budget.Equal(chain.ChainElements[index].Certificate.RawDataMemory.Span, expected.Der.Span))
                        return PdfSignatureRevocationReason.IssuerBindingUnavailable;
                    foreach (var status in chain.ChainElements[index].ChainElementStatus)
                    { budget.Work(1); if (status.Status != X509ChainStatusFlags.NoError) accepted = false; }
                }
                foreach (var status in chain.ChainStatus)
                { budget.Work(1); if (status.Status != X509ChainStatusFlags.NoError) accepted = false; }
                if (!accepted) return PdfSignatureRevocationReason.UnauthorizedResponder;
            }
            return PdfSignatureRevocationReason.None;
        }
        catch (Exception error) when (error is CryptographicException or NotSupportedException)
        { return PdfSignatureRevocationReason.ProviderUnavailable; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            foreach (var chain in chains)
                try { chain?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            foreach (var certificate in loaded)
                try { certificate?.Dispose(); } catch (Exception error) { cleanup ??= error; }
            Array.Clear(chains); Array.Clear(loaded); budget.Release(allowance);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }
}
