using System.Formats.Asn1;
using System.Globalization;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class SignatureDocumentTimestampSession : IDisposable
{
    private readonly SignatureDocumentTimestampSettings settings;
    private readonly SignatureBudget budget;
    private readonly PdfSignatureIntegrityContext context;
    private readonly CancellationToken cancellationToken;
    internal SignatureDocumentTimestampSession(SignatureDocumentTimestampSettings settings,
        SignatureBudget budget, PdfSignatureIntegrityContext context, CancellationToken cancellationToken)
    { this.settings = settings; this.budget = budget; this.context = context; this.cancellationToken = cancellationToken; }
    private SignatureEmbeddedDocumentMaterial? embedded;
    private readonly List<(DateTimeOffset Time, PdfSignatureDefinition Context, SignatureTrustSession Session)> sessions = new();
    internal void SetEmbedded(SignatureEmbeddedDocumentMaterial material) => embedded = material;
    private void Step() => budget.Admit("MaxChronologyReferences", 1, settings.References);

    internal async ValueTask<PdfDocumentTimestampReport> VerifyAsync(PdfSignatureIntegrityCandidate candidate)
    {
        budget.TimestampToken(document: true); var info = candidate.Info;
        var token = PdfSignatureTimestampReport.Disabled; PdfSignatureTrustReport? path = null;
        int[] embeddedPathMaterial = [];
        DateTimeOffset? generation = null, effective = null, lower = null, upper = null;
        var seals = Seals(info);
        if (info.Role != "FieldValue" || info.DictionaryType != "DocTimeStamp" || info.SubFilter != "ETSI.RFC3161"
            || info.HasReferences || !info.ContentsIsDirectHex || info.Definition.ObjectStreamMember is not null)
            return Result(PdfDocumentTimestampStatus.Unsupported);
        if (info.Coverage is PdfSignatureCoverage.InvalidByteRange or PdfSignatureCoverage.UnsignedPlaceholder)
            return Result(PdfDocumentTimestampStatus.IncompleteCoverage);
        CmsCertificate? leaf = null; List<CmsCertificate>? certificates = null; CmsSigner? tsaSigner = null;
        ReadOnlyMemory<byte> encoded;
        try { encoded = SignatureDer.Container(candidate.Contents, budget); }
        catch (CmsFault failure)
        {
            budget.Reserve(256); token = new(failure.Status == PdfCmsIntegrityStatus.UnsupportedProfile
                ? PdfTimestampIntegrityStatus.UnsupportedProfile : PdfTimestampIntegrityStatus.Malformed);
            return Result(failure.Status == PdfCmsIntegrityStatus.UnsupportedProfile
                ? PdfDocumentTimestampStatus.Unsupported : PdfDocumentTimestampStatus.Malformed);
        }
        catch (AsnContentException)
        { budget.Reserve(256); token = new(PdfTimestampIntegrityStatus.Malformed); return Result(PdfDocumentTimestampStatus.Malformed); }
        byte[]? digest = await RangeDigest(candidate.Index).ConfigureAwait(false);
        if (digest is null)
        {
            budget.Reserve(256); token = new(PdfTimestampIntegrityStatus.CryptoProviderUnavailable);
            return Result(PdfDocumentTimestampStatus.Unsupported);
        }
        try
        {
            // Container admits exactly one DER value followed only by reserved zero bytes.
            // The existing I60 verifier receives the completed original-range SHA256,
            // so it compares the imprint directly and never hashes that digest again.
            token = SignatureTimestamp.Verify(encoded, ReadOnlyMemory<byte>.Empty, budget, null,
                completedImprint: digest.AsMemory(), verifiedMaterial: (certificate, material, signer) =>
                { leaf = certificate; certificates = material; tsaSigner = signer; }, maxClaimTimeBytes: settings.TimeBytes);
        }
        catch (CmsFault failure)
        {
            budget.Reserve(256); token = new(failure.Status == PdfCmsIntegrityStatus.UnsupportedProfile
                ? PdfTimestampIntegrityStatus.UnsupportedProfile : PdfTimestampIntegrityStatus.Malformed);
        }
        catch (AsnContentException) { budget.Reserve(256); token = new(PdfTimestampIntegrityStatus.Malformed); }
        finally { budget.Clear(digest); }
        if (token.Status != PdfTimestampIntegrityStatus.Verified)
            return Result(token.ImprintMatches == false ? PdfDocumentTimestampStatus.ImprintMismatch
                : token.Status == PdfTimestampIntegrityStatus.Malformed ? PdfDocumentTimestampStatus.Malformed
                : token.Status == PdfTimestampIntegrityStatus.BindingMismatch ? PdfDocumentTimestampStatus.Malformed
                : PdfDocumentTimestampStatus.Unsupported);
        if (!TryTime(token.GenerationTime, out var instant)) return Result(PdfDocumentTimestampStatus.Unsupported);
        generation = instant;
        bool intervalSupported = Interval(token.Accuracy, instant, out lower, out upper);
        if (!intervalSupported) return Result(PdfDocumentTimestampStatus.Unsupported);
        if (capturedTrust is { } policy)
        {
            effective = settings.Mode == PdfDocumentTimestampTrustTimeMode.ClaimedGenerationTime ? instant : policy.Time;
            // Different covered contexts cannot share provider attempts or an embedded
            // eligibility set, even when their claimed times happen to be equal.
            SignatureTrustSession? trust = null;
            foreach (var saved in sessions)
            {
                budget.Work(1);
                if (saved.Time == effective && saved.Context == info.Definition) { trust = saved.Session; break; }
            }
            if (trust is null)
            {
                trust = SignatureTrustSession.Create(policy with { Time = effective.Value }, budget,
                    context.Asynchronous, cancellationToken, timestampPurpose: true)!;
                try
                {
                    IngestSealed(trust, seals);
                    budget.Add(sessions, (effective.Value, info.Definition, trust));
                }
                catch { trust.Dispose(); throw; }
            }
            budget.Reserve(224); var cms = new CmsDocument(new() { tsaSigner! }, certificates!);
            // Counts the admitted token material under the same trust/certificate pool.
            trust.AdmitEmbedded(cms);
            path = await trust.EvaluateAsync(leaf!, certificates!, actual => embeddedPathMaterial = PathEmbeddedMaterial(actual, seals)).ConfigureAwait(false);
        }
        if (info.Coverage != PdfSignatureCoverage.WholeRevisionExceptContents)
            return Result(PdfDocumentTimestampStatus.IncompleteCoverage);
        if (settings.Mode == PdfDocumentTimestampTrustTimeMode.CallerEvaluationTime)
            return Result(PdfDocumentTimestampStatus.NotEvaluated);
        bool accepted = false;
        foreach (var acceptedPolicy in settings.Policies) { budget.Work(acceptedPolicy.Length + 1L); if (acceptedPolicy == token.PolicyOid) accepted = true; }
        if (!accepted) return Result(PdfDocumentTimestampStatus.PolicyNotAccepted);
        if (path?.PathStatus != PdfSignaturePathStatus.TrustedPathAtSuppliedTime)
            return Result(PdfDocumentTimestampStatus.UntrustedTsa);
        if (path.RevocationDetails.Status != PdfSignatureRevocationStatus.NoRevocationReportedForSelectedPathAtSuppliedTime
            || path.RevocationDetails.Targets.Count == 0)
            return Result(PdfDocumentTimestampStatus.RevocationNotEstablished);
        foreach (var target in path.RevocationDetails.Targets)
        {
            budget.Work(1);
            if (target.Status != PdfSignatureRevocationStatus.NoRevocationReported)
                return Result(PdfDocumentTimestampStatus.RevocationNotEstablished);
        }
        if (lower is null || upper is null || settings.Accuracy is null || settings.Earliest is null || settings.Latest is null
            || lower < settings.Earliest || upper > settings.Latest || upper > settings.Trust!.Time)
            return Result(PdfDocumentTimestampStatus.PolicyNotAccepted);
        if (!DependenciesSealed(path, embeddedPathMaterial, seals))
            return Result(PdfDocumentTimestampStatus.ChronologyNotEstablished);
        return Result(PdfDocumentTimestampStatus.EstablishedAtUpperBound);

        PdfDocumentTimestampReport Result(PdfDocumentTimestampStatus status)
        {
            budget.Reserve(384);
            return new(info, status, token, path, settings.Trust?.Time, effective, generation, lower, upper, seals,
                embeddedPathMaterial, settings.Mode);
        }
    }

    private static bool TryTime(string? text, out DateTimeOffset value)
    {
        value = default;
        if (text is null || text.Length != 15 && (text.Length is < 17 or > 23 || text[14] != '.') || text[^1] != 'Z') return false;
        return DateTimeOffset.TryParseExact(text, text.Length == 15 ? "yyyyMMddHHmmss'Z'" : "yyyyMMddHHmmss.FFFFFFF'Z'",
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);
    }

    private bool Interval(PdfTimestampAccuracy? accuracy, DateTimeOffset time,
        out DateTimeOffset? lower, out DateTimeOffset? upper)
    {
        lower = upper = null;
        if (accuracy is null) return true;
        try
        {
            long ticks = checked((accuracy.Seconds ?? 0) * TimeSpan.TicksPerSecond
                + (accuracy.Milliseconds ?? 0) * TimeSpan.TicksPerMillisecond + (accuracy.Microseconds ?? 0) * 10L);
            if (settings.Accuracy is { } maximum && ticks > maximum.Ticks) return false;
            lower = time.AddTicks(-ticks); upper = time.AddTicks(ticks); return true;
        }
        catch (Exception error) when (error is OverflowException or ArgumentOutOfRangeException) { return false; }
    }

    private sealed class HashUnavailable : Exception { }
    private async ValueTask<byte[]?> RangeDigest(int signatureIndex)
    {
        IncrementalHash? hash = null; byte[]? digest = null, returned = null; Exception? primary = null;
        budget.Reserve(131072);
        try
        {
            budget.Work(4096);
            try { hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); }
            catch (Exception error) when (error is CryptographicException or NotSupportedException) { return null; }
            await context.VisitRangesAsync(signatureIndex, bytes =>
            {
                budget.HashBytes(bytes.Length);
                try { hash.AppendData(bytes.Span); }
                catch (Exception error) when (error is CryptographicException or NotSupportedException) { throw new HashUnavailable(); }
                budget.Check(); return ValueTask.CompletedTask;
            }).ConfigureAwait(false);
            digest = budget.Bytes(32); budget.Work(4096);
            try { if (!hash.TryGetHashAndReset(digest, out int length) || length != 32) throw new HashUnavailable(); }
            catch (Exception error) when (error is CryptographicException or NotSupportedException) { throw new HashUnavailable(); }
            budget.Check(); returned = digest; digest = null; return returned;
        }
        catch (HashUnavailable) { return null; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { hash?.Dispose(); }
            catch { if (primary is null) { budget.Clear(returned); throw; } }
            finally { budget.Clear(digest); budget.Release(131072); }
        }
    }

    internal void CompareIntervals(PdfSignatureVerificationInfo[] results)
    {
        foreach (var current in results)
        {
            if (current.DocumentTimestamp is not { Status: PdfDocumentTimestampStatus.EstablishedAtUpperBound } report) continue;
            PdfDocumentTimestampReport? previous = null;
            foreach (var other in results)
            {
                budget.Work(1);
                if (other.DocumentTimestamp is not { Status: PdfDocumentTimestampStatus.EstablishedAtUpperBound } candidate
                    || candidate.CoveredEnd >= report.CoveredEnd || candidate.Definition == report.Definition) continue;
                if (previous is null || candidate.CoveredEnd > previous.CoveredEnd) previous = candidate;
            }
            if (previous is null) continue;
            report.RelationToPrevious = report.IntervalUpper < previous.IntervalLower
                ? PdfDocumentTimestampIntervalRelation.Contradictory : report.IntervalLower > previous.IntervalUpper
                ? PdfDocumentTimestampIntervalRelation.DisjointIncreasing : PdfDocumentTimestampIntervalRelation.Overlapping;
        }
    }

    public void Dispose()
    {
        Exception? cleanup = null;
        foreach (var saved in sessions)
            try { saved.Session.Dispose(); } catch (Exception error) { cleanup ??= error; }
        foreach (var bytes in policyBuffers)
            try { budget.Clear(bytes); } catch (Exception error) { cleanup ??= error; }
        sessions.Clear(); policyBuffers.Clear(); embedded = null; capturedTrust = null;
        if (cleanup is not null && !preservePrimaryFailure)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
    }
    private bool preservePrimaryFailure;
    internal void PreservePrimaryFailure() => preservePrimaryFailure = true;
}
