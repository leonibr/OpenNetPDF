using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed record SignatureRevocationProviderBinding(ReadOnlyMemory<byte> Target, ReadOnlyMemory<byte> Issuer,
    ReadOnlyMemory<byte> ExpectedNonce);
internal sealed record SignatureRevocationProviderAttempt(SignatureRevocationProviderBinding Binding,
    PdfRevocationProviderCallStatus Status, int[] Evidence);

internal sealed partial class SignatureRevocationSession
{
    private readonly List<SignatureRevocationProviderAttempt> providerAttempts = new();
    private int providerCalls;

    private bool BindingMatches(SignatureRevocationProviderBinding binding, CmsCertificate target, CmsCertificate issuer)
        => Budget.Equal(binding.Target.Span, target.Der.Span) && Budget.Equal(binding.Issuer.Span, issuer.Der.Span);

    private bool ShouldProvide(PdfSignatureRevocationStatus status, IReadOnlyList<PdfRevocationArtifactReport> findings)
    {
        if (status != PdfSignatureRevocationStatus.Unknown) return false;
        foreach (var finding in findings)
        {
            Budget.Work(1);
            if (finding.Authentication == PdfRevocationEvidenceAuthentication.Authenticated
                && finding.Applicability == PdfRevocationEvidenceApplicability.Applicable
                && finding.Freshness == PdfRevocationEvidenceFreshness.Fresh) return false;
        }
        return true;
    }

    private async ValueTask<(PdfRevocationProviderCallStatus, int, int[])> ProvideAsync(CmsCertificate target, CmsCertificate issuer)
    {
        var budget = Budget;
        foreach (var attempt in providerAttempts)
        {
            budget.Work(1);
            // T, purpose, freshness policy and provider kind are immutable for this session.
            // OCSP artifacts keep this exact request's private expected nonce as well.
            if (BindingMatches(attempt.Binding, target, issuer)) return (attempt.Status, 0, attempt.Evidence);
        }
        if (providerCalls == Settings.ProviderCalls) throw budget.Limit("MaxRevocationProviderCalls");
        budget.Admit("MaxRevocationProviderCalls", 1, Settings.ProviderCalls);
        providerCalls++; budget.Reserve(192); budget.Work(1);
        byte[]? targetCopy = null, issuerCopy = null, requestDer = null, nonceView = null;
        byte[]? expectedNonce = null; PdfRevocationProviderRequest? request = null;
        try
        {
            var kind = Settings.ProviderKind!.Value;
            if (kind == PdfSignatureRevocationEvidenceKind.Ocsp)
            {
                expectedNonce = budget.Bytes(32);
                try { budget.Add(owned, expectedNonce); } catch { budget.Clear(expectedNonce); throw; }
                budget.Reserve(131072);
                try { budget.Work(4096); budget.Check(); RandomNumberGenerator.Fill(expectedNonce); budget.Check(); }
                finally { budget.Release(131072); }
                // No callback view shares the expected-challenge backing. A host that
                // mutates borrowed memory cannot rewrite our nonce validation input.
                nonceView = CopyProviderBuffer(expectedNonce);
                requestDer = SignatureOcspRequest.Build(target, issuer, expectedNonce, Settings.RequestBytes, budget);
            }
            targetCopy = CopyProviderBuffer(target.Der); issuerCopy = CopyProviderBuffer(issuer.Der);
            budget.Reserve(192);
            request = new(kind, Time, targetCopy, issuerCopy, requestDer is null ? ReadOnlyMemory<byte>.Empty : requestDer,
                nonceView is null ? ReadOnlyMemory<byte>.Empty : nonceView, purpose);
            budget.Check(); token.ThrowIfCancellationRequested();
            PdfRevocationProviderResult result;
            try
            {
                result = asynchronous
                    ? await Settings.AsyncProvider!(request, token).ConfigureAwait(false)
                    : Settings.Provider!(request, token);
            }
            catch (Exception error) { throw new SignatureRevocationProviderException(error); }
            budget.Check(); token.ThrowIfCancellationRequested();
            if (result is null || result.Evidence is null || result.Status is not PdfRevocationProviderStatus.Available and not PdfRevocationProviderStatus.Unavailable)
                throw new ArgumentException("A provider must return an explicit bounded result.", "providerResult");
            int count = result.Evidence.Count;
            if ((result.Status == PdfRevocationProviderStatus.Unavailable && count != 0)
                || (result.Status == PdfRevocationProviderStatus.Available && count == 0))
                throw new ArgumentException("Unavailable has no artifacts; Available requires artifacts.", "providerResult");
            if (count > Settings.ProviderArtifacts) throw budget.Limit("MaxProviderArtifacts");
            budget.Reserve(128L + 4L * count); budget.Work(count);
            var indices = new int[count];
            var binding = new SignatureRevocationProviderBinding(target.Der, issuer.Der,
                expectedNonce is null ? ReadOnlyMemory<byte>.Empty : expectedNonce);
            for (int index = 0; index < count; index++)
            {
                budget.Work(1); var evidence = result.Evidence[index];
                if (evidence is null || evidence.Kind != kind)
                    throw new ArgumentException("Provider artifacts must match the explicitly selected kind.", "providerResult");
                indices[index] = artifacts.Count;
                // Copy immediately, while callback request backing is still valid;
                // all host-owned evidence backing remains untouched.
                CaptureArtifact(evidence, binding);
            }
            if (result.Evidence.Count != count) throw new ArgumentException("Provider evidence changed during capture.", "providerResult");
            var status = result.Status == PdfRevocationProviderStatus.Unavailable
                ? PdfRevocationProviderCallStatus.Unavailable : PdfRevocationProviderCallStatus.EvidenceReturned;
            budget.Reserve(96); budget.Add(providerAttempts, new(binding, status, indices));
            return (status, 1, indices);
        }
        finally
        {
            request?.Invalidate();
            budget.Clear(nonceView); budget.Clear(requestDer); budget.Clear(issuerCopy); budget.Clear(targetCopy);
        }
    }

    private byte[] CopyProviderBuffer(ReadOnlyMemory<byte> input)
    {
        var budget = Budget; var result = budget.Bytes(input.Length);
        try
        {
            for (int at = 0; at < result.Length;)
            {
                int take = Math.Min(1024, result.Length - at); budget.Work(take);
                input.Span.Slice(at, take).CopyTo(result.AsSpan(at, take)); at += take;
            }
            return result;
        }
        catch { budget.Clear(result); throw; }
    }
}
