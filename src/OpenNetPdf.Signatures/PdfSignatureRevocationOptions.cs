namespace OpenNetPdf;

public enum PdfSignatureRevocationEvidenceKind { Crl, Ocsp }

/// <summary>Opaque public evidence bytes, copied during the guarded operation; never a trusted conclusion.</summary>
public sealed record PdfSignatureRevocationEvidence(PdfSignatureRevocationEvidenceKind Kind, ReadOnlyMemory<byte> Der);

/// <summary>Explicit CRL/BasicOCSP evidence and optional host callbacks; no library URL dispatch or persistent cache.</summary>
public sealed class PdfSignatureRevocationOptions
{
    public IReadOnlyList<PdfSignatureRevocationEvidence> Evidence { get; init; } = Array.Empty<PdfSignatureRevocationEvidence>();
    public TimeSpan MaxCrlAge { get; init; } = TimeSpan.FromDays(7);
    public TimeSpan MaxOcspAge { get; init; } = TimeSpan.FromHours(24);
    public TimeSpan ClockSkew { get; init; } = TimeSpan.Zero;
    public PdfSignatureRevocationLimits Limits { get; init; } = new();
    /// <summary>Required with callbacks. A missing matching-mode callback is an options error; no mode fallback occurs.</summary>
    public PdfSignatureRevocationEvidenceKind? ProviderKind { get; init; }
    public PdfRevocationEvidenceProvider? Provider { get; init; }
    public PdfRevocationEvidenceAsyncProvider? AsyncProvider { get; init; }
}

public sealed class PdfSignatureRevocationLimits
{
    public int MaxRevocationArtifacts { get; init; } = 64;
    public int MaxRevocationTargets { get; init; } = 256;
    public int MaxCrlBytes { get; init; } = 4194304;
    public int MaxOcspBytes { get; init; } = 1048576;
    public long MaxAggregateRevocationBytes { get; init; } = 16777216;
    public int MaxCrlEntries { get; init; } = 10000;
    public int MaxOcspResponses { get; init; } = 256;
    public int MaxRevocationExtensions { get; init; } = 4096;
    public int MaxRevocationPublicKeyChecks { get; init; } = 128;
    public int MaxRevocationProviderCalls { get; init; } = 16;
    /// <summary>Positive per-response ceiling, at most four artifacts in the selected provider profile.</summary>
    public int MaxProviderArtifacts { get; init; } = 4;
    public int MaxRevocationRequestBytes { get; init; } = 4096;
}

internal sealed record SignatureRevocationSettings(IReadOnlyList<PdfSignatureRevocationEvidence> Evidence,
    TimeSpan Age, TimeSpan Skew, int Artifacts, int Targets, int CrlBytes, long Bytes,
    int Entries, int Extensions, int PublicKeyChecks, TimeSpan OcspAge, int OcspBytes, int Responses,
    PdfSignatureRevocationEvidenceKind? ProviderKind, PdfRevocationEvidenceProvider? Provider,
    PdfRevocationEvidenceAsyncProvider? AsyncProvider, int ProviderCalls, int ProviderArtifacts, int RequestBytes)
{
    internal void RequireMode(bool asynchronous)
    {
        if (ProviderKind is not null && (asynchronous ? AsyncProvider is null : Provider is null))
            throw new ArgumentException("The configured revocation provider must match the operation mode.", "options");
    }
    internal static SignatureRevocationSettings? Snapshot(PdfSignatureRevocationOptions? options)
    {
        if (options is not { } o) return null;
        if (o.Evidence is null || o.Limits is null || o.MaxCrlAge <= TimeSpan.Zero || o.MaxOcspAge <= TimeSpan.Zero
            || o.ClockSkew < TimeSpan.Zero || o.ClockSkew > TimeSpan.FromMinutes(5))
            throw new ArgumentException("Explicit evidence, positive maximum age, and zero to five minutes skew are required.", "options");
        var l = o.Limits;
        if (l.MaxRevocationArtifacts <= 0 || l.MaxRevocationTargets <= 0 || l.MaxCrlBytes <= 0
            || l.MaxAggregateRevocationBytes <= 0 || l.MaxCrlEntries <= 0 || l.MaxRevocationExtensions <= 0
            || l.MaxRevocationPublicKeyChecks <= 0 || l.MaxOcspBytes <= 0 || l.MaxOcspResponses <= 0
            || l.MaxRevocationProviderCalls <= 0 || l.MaxProviderArtifacts <= 0 || l.MaxProviderArtifacts > 4 || l.MaxRevocationRequestBytes <= 0)
            throw new ArgumentOutOfRangeException("options", "Positive revocation limits are required.");
        bool provider = o.Provider is not null || o.AsyncProvider is not null;
        if (provider != o.ProviderKind.HasValue || (o.ProviderKind.HasValue
            && o.ProviderKind is not PdfSignatureRevocationEvidenceKind.Crl and not PdfSignatureRevocationEvidenceKind.Ocsp))
            throw new ArgumentException("A provider requires one explicit supported evidence kind and matching callbacks.", "options");
        return new(o.Evidence, o.MaxCrlAge, o.ClockSkew, l.MaxRevocationArtifacts, l.MaxRevocationTargets,
            l.MaxCrlBytes, l.MaxAggregateRevocationBytes, l.MaxCrlEntries, l.MaxRevocationExtensions,
            l.MaxRevocationPublicKeyChecks, o.MaxOcspAge, l.MaxOcspBytes, l.MaxOcspResponses,
            o.ProviderKind, o.Provider, o.AsyncProvider, l.MaxRevocationProviderCalls, l.MaxProviderArtifacts, l.MaxRevocationRequestBytes);
    }
}
