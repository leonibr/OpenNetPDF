namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureSigningSample
{
    private static string? Reason(string control) => control switch {
        "provider-key" => "ProviderSignatureMismatch", "provider-size" => "ProviderSignatureSize",
        "provider-throw" => "ProviderFailure", "reservation" => "ContentsReservationTooSmall",
        "seed" => "SeedValueUnsupported", "lock" => "FieldLockUnsupported", "read-only" => "FieldReadOnly",
        "already-signed" => "ExistingSignature", "field-missing" => "FieldNotFound", _ => null
    };
    private static string? Limit(string control) => control switch {
        "source-cap" => "MaxSigningSourceBytes", "output-cap" => "MaxSigningOutputBytes",
        "scratch-cap" => "MaxSigningScratchBytes", "certificates-cap" => "MaxSigningCertificates",
        "certificate-bytes-cap" => "MaxSigningCertificateBytes", "cms-cap" => "MaxSigningCmsBytes",
        "objects-cap" => "MaxSigningRevisionObjects", "references-cap" => "MaxSigningReferences",
        "depth-cap" => "MaxSigningDepth", "storage-cap" => "MaxSigningAccountedStorageBytes", "work-cap" => "MaxSigningWork", _ => null
    };

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] source = await Source(control is "seed" or "lock" or "read-only" or "already-signed" ? control : "native", asynchronous, token).ConfigureAwait(false);
        TeachingProvider? provider = null; Signed? signed = null;
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        var attempt = new Attempt();
        try
        {
            provider = new TeachingProvider();
            if (control == "pre-cancel") cancelled.Cancel();
            object observation;
            try
            {
                signed = await Sign(source, "native", asynchronous, provider, control, attempt, cancelled.Token, cancelled).ConfigureAwait(false);
                bool syncFactoryValid = control == "async-factory-required" && !asynchronous;
                bool outputCleanupReported = control == "destination-dispose" && signed.Report.CleanupFailed;
                if (!syncFactoryValid && !outputCleanupReported)
                    throw new InvalidOperationException("The fixed signing control did not produce its selected observation.");
                observation = new { signed.Report, explanation = outputCleanupReported
                    ? "Completed output carries the actual destination-only CleanupFailed report; source/scratch failures do not become success."
                    : "A sync scratch factory remains valid on the synchronous signing operation." };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "SignAsync" : "Sign")
                && error.FeatureId == "PDF-080" && error.Code == "ResourceLimitExceeded" && Limit(control) is { } limit && error.LimitName == limit)
            { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            catch (PdfException error) when (error.Operation == (asynchronous ? "SignAsync" : "Sign") && error.FeatureId == "PDF-051"
                && error.Code == (control == "read-only" ? "PermissionDenied" : "UnsupportedFeature")
                && Reason(control) is { } reason && error.Data["PdfLibrary.SignatureSigningReason"] as string == reason)
            { observation = new { error.Code, error.FeatureId, error.Operation, reason = error.Data["PdfLibrary.SignatureSigningReason"] }; }
            catch (ArgumentException error) when ((control is "invalid-limit" or "missing-factory" or "async-factory-required") && error.ParamName == "signingOptions"
                || control == "nonempty-scratch" && error.ParamName == "ScratchFactory"
                || (control is "destination-readonly" or "destination-nonempty") && error.ParamName == "destination")
            { observation = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when ((control is "pre-cancel" or "provider-cancel")
                && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
            { observation = new { code = "OperationCanceledException", originalToken = true }; }
            catch (TeachingDestinationFailure) when (control == "destination-prefix")
            { observation = new { code = "TeachingDestinationFailure", explanation = "The bounded caller-owned output failed; its actual written-prefix/closure facts follow." }; }
            provider.Dispose();
            return new { status = Status, control, asynchronous, observation, attempt.Ownership,
                provider = new { provider.Calls, provider.AsyncCalls, provider.Disposed },
                interpretation = "Fixed setup precedes narrow library/provider/destination catches. Output failure may leave a prefix; preflight/provider/candidate failures must not be relabeled as valid signatures. No test result, trust or performance claim." };
        }
        finally
        {
            try { provider?.Dispose(); }
            finally { Array.Clear(source); if (signed is not null) Array.Clear(signed.Bytes); }
        }
    }
}
