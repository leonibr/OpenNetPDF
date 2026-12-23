using System.Runtime.ExceptionServices;

namespace PdfLibrary;

public delegate PdfRevocationProviderResult PdfRevocationEvidenceProvider(PdfRevocationProviderRequest request, CancellationToken cancellationToken);
public delegate ValueTask<PdfRevocationProviderResult> PdfRevocationEvidenceAsyncProvider(PdfRevocationProviderRequest request, CancellationToken cancellationToken);
public enum PdfRevocationProviderStatus { Available, Unavailable }
public enum PdfRevocationProviderCallStatus { NotRequested, NotNeeded, Unavailable, EvidenceReturned }

/// <summary>Host-owned opaque evidence bytes; the library copies them without erasing their backing.</summary>
public sealed record PdfRevocationProviderResult(PdfRevocationProviderStatus Status, IReadOnlyList<PdfSignatureRevocationEvidence> Evidence)
{
    public static PdfRevocationProviderResult Unavailable { get; } = new(PdfRevocationProviderStatus.Unavailable, Array.Empty<PdfSignatureRevocationEvidence>());
}

/// <summary>
/// Borrowed callback-only public certificate/request buffers. Copy before retaining; all getters expire on return.
/// No destination is authorized by certificate locators. Hosts own URL/DNS/redirect, credential, size and time policy.
/// </summary>
public sealed class PdfRevocationProviderRequest
{
    private bool active = true;
    private ReadOnlyMemory<byte> target, issuer, request, nonce;
    private readonly PdfSignatureRevocationEvidenceKind kind;
    private readonly DateTimeOffset time;
    private readonly string purpose;
    internal PdfRevocationProviderRequest(PdfSignatureRevocationEvidenceKind kind, DateTimeOffset time,
        ReadOnlyMemory<byte> target, ReadOnlyMemory<byte> issuer, ReadOnlyMemory<byte> request, ReadOnlyMemory<byte> nonce,
        string purpose = "DocumentSignerPath")
    { this.kind = kind; this.time = time; this.target = target; this.issuer = issuer; this.request = request; this.nonce = nonce; this.purpose = purpose; }
    private void Check() { if (!active) throw new ObjectDisposedException(nameof(PdfRevocationProviderRequest)); }
    public PdfSignatureRevocationEvidenceKind Kind { get { Check(); return kind; } }
    public string Purpose { get { Check(); return purpose; } }
    public DateTimeOffset EvaluationTime { get { Check(); return time; } }
    public ReadOnlyMemory<byte> TargetCertificateDer { get { Check(); return target; } }
    public ReadOnlyMemory<byte> IssuerCertificateDer { get { Check(); return issuer; } }
    public ReadOnlyMemory<byte> OcspRequestDer { get { Check(); return request; } }
    public ReadOnlyMemory<byte> Nonce { get { Check(); return nonce; } }
    internal void Invalidate() { active = false; target = issuer = request = nonce = default; }
}

// Isolate host exceptions from the surrounding CMS/ASN finding handlers, then
// rethrow the original after the existing guard has retired callback resources.
internal sealed class SignatureRevocationProviderException(Exception error) : Exception
{
    private readonly ExceptionDispatchInfo original = ExceptionDispatchInfo.Capture(error);
    internal void Rethrow() => original.Throw();
}
