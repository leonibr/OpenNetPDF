namespace PdfLibrary;

public enum PdfRecoveryCase
{
    StartXrefWithin64Bytes = 1,
    ClassicInUseOffsetMissingLeadingZero = 2
}

public sealed class PdfRecoveryOptions(PdfRecoveryCase repairCase)
{
    public PdfRecoveryCase Case { get; } = repairCase;
    public long MaxScanBytes { get; init; } = 1_048_576;
    public int MaxCandidates { get; init; } = 16;
    public int MaxRepairs { get; init; } = 32;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);

    internal static PdfRecoveryOptions Copy(PdfRecoveryOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Case is not PdfRecoveryCase.StartXrefWithin64Bytes and not PdfRecoveryCase.ClassicInUseOffsetMissingLeadingZero)
            throw new ArgumentOutOfRangeException(nameof(options.Case));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxScanBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCandidates);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxRepairs);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        return new(options.Case) { MaxScanBytes = options.MaxScanBytes, MaxCandidates = options.MaxCandidates,
            MaxRepairs = options.MaxRepairs, Deadline = options.Deadline };
    }
}

public enum PdfRecoveryFailureReason { NoCandidate, Ambiguous, UnapprovedDamage, UnsupportedSourceVariant, SignaturePolicy }

public sealed record PdfRecoveryRecord(PdfRecoveryCase Case, long SourceOffset, int SourceLength,
    long? ObjectNumber, int? Generation, long? DeclaredValue, long? InterpretedValue);

/// <summary>A heuristic interpretation does not establish original conformance, intended meaning,
/// authenticity or signature validation. Counts describe logical accounting, not measured performance.</summary>
public sealed class PdfRecoveryReport
{
    public PdfRecoveryCase RequestedCase { get; }
    public IReadOnlyList<PdfRecoveryRecord> AppliedRepairs { get; }
    public long ScannedBytes { get; }
    public int CandidateCount { get; }
    internal PdfRecoveryReport(PdfRecoveryCase requestedCase, PdfRecoveryRecord[] repairs, long scannedBytes, int candidates)
        => (RequestedCase, AppliedRepairs, ScannedBytes, CandidateCount)
            = (requestedCase, System.Array.AsReadOnly(repairs), scannedBytes, candidates);
}
