namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureTimestampSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["native", "authored", "nonseekable", "leave-open", "sha384", "sha512",
        "accuracy", "ess-null", "granted-mods", "requested-policy"];
    internal static readonly string[] Controls = ["nonce-wrong", "nonce-missing", "nonce-replay", "imprint-wrong", "policy-wrong",
        "rejected", "malformed-response", "ess-missing", "ess-wrong", "ess-duplicate", "ess-explicit-default", "eku-missing",
        "eku-noncritical", "eku-extra", "unsupported-digest", "signature-wrong", "request-cap", "response-cap", "missing-mode", "provider-throw",
        "provider-cancel", "pre-cancel", "reservation", "destination-prefix", "destination-dispose"];

    private static PdfSignatureTimestampOptions Options(TeachingTsa tsa, string variant, bool asynchronous,
        CancellationTokenSource? cancellation = null) => new() {
        Provider = (!asynchronous && variant != "missing-mode") || (asynchronous && variant == "missing-mode")
            ? (request, token) => tsa.Respond(request, token, variant, cancellation) : null,
        AsyncProvider = asynchronous && variant != "missing-mode" ? (request, token) => tsa.RespondAsync(request, token, variant, cancellation)
            : !asynchronous && variant == "missing-mode" ? (request, token) => tsa.RespondAsync(request, token, variant, cancellation) : null,
        RequestedPolicyOid = variant is "requested-policy" or "policy-wrong" ? Policy : null,
        MaxRequestBytes = variant == "request-cap" ? 1 : 4096,
        MaxResponseBytes = variant == "response-cap" ? 1 : 32768
    };

    internal static async Task<SignatureMultipleSample.Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string transport = recipe is "authored" or "nonseekable" or "leave-open" ? recipe : "native";
        byte[] source = await SignatureSigningSample.Source(transport, asynchronous, token).ConfigureAwait(false);
        SignatureSigningSample.TeachingProvider? signer = null; TeachingTsa? tsa = null;
        SignatureSigningSample.Signed? first = null, second = null; bool returned = false;
        try
        {
            signer = new(); tsa = new(recipe);
            var options = Options(tsa, recipe, asynchronous);
            first = await SignatureSigningSample.Sign(source, transport, asynchronous, signer, null, new(), token, timestamp: options).ConfigureAwait(false);
            second = await SignatureSigningSample.Sign(source, transport, asynchronous, signer, null, new(), token, timestamp: options).ConfigureAwait(false);
            var disabled = await SignatureSigningSample.Verify(first.Bytes, asynchronous, token).ConfigureAwait(false);
            var enabled = await SignatureSigningSample.Verify(first.Bytes, asynchronous, token, timestamps: new()).ConfigureAwait(false);
            var repeated = await SignatureSigningSample.Verify(second.Bytes, asynchronous, token, timestamps: new()).ConfigureAwait(false);
            tsa.Dispose(); signer.Dispose();
            var description = new { status = Status, recipe, asynchronous,
                first = new { first.Report, first.Ownership, bytes = first.Bytes.Length, disabled, enabled },
                second = new { second.Report, second.Ownership, bytes = second.Bytes.Length, verification = repeated },
                keyProvider = new { signer.Calls, signer.AsyncCalls, signer.Disposed },
                timestampProvider = new { tsa.Calls, tsa.AsyncCalls, tsa.DistinctNonces, tsa.Disposed },
                interpretation = "Two independent new approvals carry actual request-bound unsigned timestamp tokens. Library signing checks original request binding; later public verification has no original request and reports token integrity/imprint separately. Omitted timestamp verification stays NotEvaluated. Claimed generation time, self-signed teaching identity and nonce freshness establish no trusted clock/path, revocation, permitted changes, PAdES or LTV." };
            var result = new SignatureMultipleSample.Result(first.Bytes, description); returned = true; return result;
        }
        finally
        {
            try { tsa?.Dispose(); }
            finally { try { signer?.Dispose(); } finally {
                Array.Clear(source); if (second is not null) Array.Clear(second.Bytes);
                if (!returned && first is not null) Array.Clear(first.Bytes);
            } }
        }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        byte[] source = await SignatureSigningSample.Source("native", asynchronous, token).ConfigureAwait(false);
        SignatureSigningSample.TeachingProvider? signer = null; TeachingTsa? tsa = null;
        SignatureSigningSample.Signed? priming = null, signed = null;
        var attempt = new SignatureSigningSample.Attempt();
        try
        {
            signer = new(); tsa = new(control);
            if (control == "nonce-replay")
                priming = await SignatureSigningSample.Sign(source, "native", asynchronous, signer, null, new(), token,
                    timestamp: Options(tsa, "native", asynchronous)).ConfigureAwait(false);
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (control == "pre-cancel") cancelled.Cancel();
            object observation;
            try
            {
                signed = await SignatureSigningSample.Sign(source, "native", asynchronous, signer,
                    control is "reservation" or "destination-prefix" or "destination-dispose" ? control : null,
                    attempt, cancelled.Token, timestamp: Options(tsa, control, asynchronous, cancelled)).ConfigureAwait(false);
                if (control != "destination-dispose" || !signed.Report.CleanupFailed)
                    throw new InvalidOperationException("The fixed timestamp control unexpectedly completed.");
                observation = new { signed.Report, explanation = "Completed output with actual destination-only cleanup failure." };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "SignAsync" : "Sign")
                && IsExpectedRefusal(control, error))
            { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName,
                signingReason = error.Data["PdfLibrary.SignatureSigningReason"]?.ToString(),
                timestampStatus = error.Data["PdfLibrary.TimestampStatus"]?.ToString() }; }
            catch (ArgumentException error) when (control == "missing-mode" && error.ParamName == "signingOptions")
            { observation = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when ((control is "pre-cancel" or "provider-cancel")
                && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
            { observation = new { code = "OperationCanceledException", originalToken = true }; }
            catch (SignatureSigningSample.TeachingDestinationFailure) when (control == "destination-prefix")
            { observation = new { code = "TeachingDestinationFailure" }; }
            tsa.Dispose(); signer.Dispose();
            return new { status = Status, control, asynchronous, observation, attempt.Ownership, attempt.ProviderCalls,
                keyProvider = new { signer.Calls, signer.AsyncCalls, signer.Disposed },
                timestampProvider = new { tsa.Calls, tsa.AsyncCalls, tsa.DistinctNonces, tsa.Disposed },
                interpretation = "Actual product refusal or caller transport observation, with setup outside narrow catches. No refusal result substitutes for verification or grants trusted time." };
        }
        finally
        {
            try { tsa?.Dispose(); }
            finally { try { signer?.Dispose(); } finally {
                Array.Clear(source); if (priming is not null) Array.Clear(priming.Bytes); if (signed is not null) Array.Clear(signed.Bytes);
            } }
        }
    }

    // Match the actual selected product failure; unrelated failures propagate.
    private static bool IsExpectedRefusal(string control, PdfException error) => control switch {
        "request-cap" => error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxRequestBytes",
        "response-cap" => error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxResponseBytes",
        _ => ExpectedReason(control) is { } reason && error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-051"
            && Equals(error.Data["PdfLibrary.SignatureSigningReason"], reason)
    };
    private static string? ExpectedReason(string control) => control switch {
        "nonce-wrong" or "nonce-missing" or "nonce-replay" or "imprint-wrong" or "policy-wrong" or "ess-wrong" => "TimestampBindingMismatch",
        "rejected" => "TimestampProviderRejected",
        "malformed-response" or "ess-missing" or "ess-duplicate" or "ess-explicit-default" => "TimestampMalformed",
        "eku-missing" or "eku-noncritical" or "eku-extra" or "unsupported-digest" => "TimestampUnsupportedProfile",
        "signature-wrong" => "TimestampSignatureMismatch", "provider-throw" => "TimestampProviderFailure",
        "reservation" => "ContentsReservationTooSmall", _ => null
    };
}
