namespace PdfLibrary;

public enum PdfDocumentTimestampTrustTimeMode { CallerEvaluationTime, ClaimedGenerationTime }

/// <summary>Explicit document-token policy. No clock, roots, time policy or revocation policy is inferred.</summary>
public sealed class PdfDocumentTimestampVerificationOptions
{
    public PdfSignatureTrustOptions? Trust { get; init; }
    public PdfDocumentTimestampTrustTimeMode TrustTimeMode { get; init; }
    public IReadOnlyList<string> AcceptedPolicyOids { get; init; } = Array.Empty<string>();
    public DateTimeOffset? EarliestGenerationTime { get; init; }
    public DateTimeOffset? LatestGenerationTime { get; init; }
    public TimeSpan? MaxAccuracy { get; init; }
    public int MaxDocumentTimestamps { get; init; } = 16;
    public int MaxChronologyReferences { get; init; } = 4096;
    public int MaxClaimTimeBytes { get; init; } = 64;
}

internal sealed record SignatureDocumentTimestampSettings(SignatureTrustSettings? Trust,
    PdfDocumentTimestampTrustTimeMode Mode, string[] Policies, DateTimeOffset? Earliest,
    DateTimeOffset? Latest, TimeSpan? Accuracy, int Tokens, int References, int TimeBytes)
{
    internal static SignatureDocumentTimestampSettings? Snapshot(PdfDocumentTimestampVerificationOptions? o)
    {
        if (o is null) return null;
        if (o.TrustTimeMode is not PdfDocumentTimestampTrustTimeMode.CallerEvaluationTime
            and not PdfDocumentTimestampTrustTimeMode.ClaimedGenerationTime || o.AcceptedPolicyOids is null
            || o.AcceptedPolicyOids.Count > 32 || o.MaxDocumentTimestamps <= 0
            || o.MaxChronologyReferences <= 0 || o.MaxClaimTimeBytes <= 0
            || o.EarliestGenerationTime > o.LatestGenerationTime
            || o.MaxAccuracy is { } accuracy && (accuracy <= TimeSpan.Zero || accuracy > TimeSpan.FromHours(24)))
            throw new ArgumentException("Invalid explicit document timestamp policy.", "options");
        var policies = new string[o.AcceptedPolicyOids.Count];
        for (int i = 0; i < policies.Length; i++)
        {
            string? oid = o.AcceptedPolicyOids[i];
            if (!Canonical(oid)) throw new ArgumentException("Canonical bounded policy OIDs are required.", "options");
            for (int j = 0; j < i; j++) if (policies[j] == oid)
                throw new ArgumentException("Policy OIDs must be distinct.", "options");
            policies[i] = oid!;
        }
        if (o.AcceptedPolicyOids.Count != policies.Length) throw new ArgumentException("Policy collection changed.", "options");
        return new(SignatureTrustSettings.Snapshot(o.Trust), o.TrustTimeMode, policies,
            o.EarliestGenerationTime?.ToUniversalTime(), o.LatestGenerationTime?.ToUniversalTime(),
            o.MaxAccuracy, o.MaxDocumentTimestamps, o.MaxChronologyReferences, o.MaxClaimTimeBytes);
    }

    private static bool Canonical(string? oid)
    {
        if (oid is null || oid.Length is < 3 or > 256) return false;
        int components = 0, start = 0, first = -1;
        for (int i = 0; i <= oid.Length; i++)
        {
            if (i != oid.Length && oid[i] != '.') { if (oid[i] is < '0' or > '9') return false; continue; }
            int length = i - start; if (length == 0 || length > 1 && oid[start] == '0' || ++components > 32) return false;
            if (components == 1) { if (length != 1 || oid[start] > '2') return false; first = oid[start] - '0'; }
            if (components == 2 && first < 2 && (length > 2 || length == 2
                && (oid[start] > '3' || oid[start] == '3' && oid[start + 1] > '9'))) return false;
            start = i + 1;
        }
        return components >= 2;
    }
}
