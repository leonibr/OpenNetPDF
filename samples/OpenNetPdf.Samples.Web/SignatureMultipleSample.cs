namespace OpenNetPdf.Samples.Web;

internal static class SignatureMultipleSample
{
    internal const string Status = "Implemented — verification deferred";
    internal static readonly string[] Recipes = ["native-two", "native-three", "authored-two", "hierarchy-two",
        "nonseekable-two", "leave-open-two", "distinct-providers", "reversed-fields"];
    internal static readonly string[] Controls = ["default-policy", "prior-cap", "invalid-policy", "already-signed-target",
        "prior-partial", "prior-unsupported", "prior-tampered", "provider-key", "provider-size", "provider-throw",
        "provider-cancel", "pre-cancel", "destination-prefix", "destination-dispose", "output-cap", "work-cap"];

    internal sealed class Result(byte[] bytes, object description) : IDisposable
    {
        private byte[]? owned = bytes;
        internal object Description { get; } = description;
        internal ReadOnlyMemory<byte> Bytes => owned ?? throw new ObjectDisposedException(nameof(Result));
        public void Dispose() { if (owned is { } value) { owned = null; Array.Clear(value); } }
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        string transport = recipe switch { "authored-two" => "authored", "hierarchy-two" => "hierarchy",
            "nonseekable-two" => "nonseekable", "leave-open-two" => "leave-open", _ => "native" };
        int count = recipe == "native-three" ? 3 : 2;
        byte[] source = await SignatureSigningSample.Source(transport, asynchronous, token, count - 1).ConfigureAwait(false);
        var providers = new List<SignatureSigningSample.TeachingProvider>();
        var stages = new List<SignatureSigningSample.Signed>();
        var observations = new List<object>(); bool returned = false;
        try
        {
            providers.Add(new()); byte[] current = source;
            for (int at = 0; at < count; at++)
            {
                if (recipe == "distinct-providers" && at != 0) providers.Add(new());
                string field = recipe == "reversed-fields" ? at == 0 ? "Approval2" : "Approval"
                    : at == 0 ? transport == "hierarchy" ? "Review.Approval" : "Approval"
                    : "Approval" + (at + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                var signed = await SignatureSigningSample.Sign(current, transport, asynchronous, providers[^1], null,
                    new(), token, fieldName: field, preserveApprovals: at != 0).ConfigureAwait(false);
                stages.Add(signed); current = signed.Bytes;
                var verification = await SignatureSigningSample.Verify(current, asynchronous, token, multipleSignatures: true).ConfigureAwait(false);
                observations.Add(new { stage = at + 1, field, bytes = current.Length, signed.Report, signed.Ownership, verification,
                    prior = signed.Report.PriorSignatures.Select(prior => new { prior.FieldName, prior.SourceDefinition,
                        prior.FinalDefinition, prior.SourceFieldDefinition, prior.FinalFieldDefinition,
                        prior.SourceCoveredRevision, prior.SourceCurrentWholeCoverage, sourceCoverage = prior.SourceCoverage.ToString(),
                        coverage = prior.Coverage.ToString(), integrity = prior.Integrity.ToString(), prior.CoveredEnd,
                        prior.CoveredRevision, prior.CurrentWholeCoverage, prior.HasLaterBytes, prior.ByteRanges,
                        prior.Trust, prior.Revocation, prior.TrustedTime, prior.PermittedChanges }).ToArray() });
            }
            foreach (var provider in providers) provider.Dispose();
            var description = new { status = Status, recipe, asynchronous, unsignedSourceBytes = source.Length,
                stages = observations.ToArray(), providers = providers.Select(provider => new { provider.Calls, provider.AsyncCalls, provider.Disposed }).ToArray(),
                interpretation = "Successive actual approval appends through different existing fields, followed by separate public verification after transport closure. Prior whole-own-revision coverage does not cover later bytes. Prefix/integrity findings do not accept modifications or establish trust, revocation, trusted time or PAdES. Original native AP is retained; no new visible identity is authored." };
            var result = new Result(current, description); returned = true; return result;
        }
        finally
        {
            try { foreach (var provider in providers) provider.Dispose(); }
            finally
            {
                Array.Clear(source);
                for (int at = 0; at < stages.Count; at++)
                    if (!returned || at != stages.Count - 1) Array.Clear(stages[at].Bytes);
            }
        }
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        bool suppliedPrior = control is "prior-partial" or "prior-unsupported" or "prior-tampered";
        byte[] source = suppliedPrior ? SignatureIntegritySample.CreateSource(control switch {
            "prior-partial" => "partial-coverage", "prior-unsupported" => "unsupported-subfilter", _ => "pdf-tamper"
        }, token, includeUnsignedField: true)
            : await SignatureSigningSample.Source("native", asynchronous, token, control == "prior-cap" ? 2 : 1).ConfigureAwait(false);
        var stages = new List<SignatureSigningSample.Signed>();
        SignatureSigningSample.TeachingProvider? provider = null;
        var attempt = new SignatureSigningSample.Attempt();
        try
        {
            provider = new(); byte[] current = source; string target = "Approval2";
            if (!suppliedPrior)
            {
                var first = await SignatureSigningSample.Sign(current, "native", asynchronous, provider, null, new(), token,
                    fieldName: "Approval").ConfigureAwait(false);
                stages.Add(first); current = first.Bytes;
                if (control == "prior-cap")
                {
                    var second = await SignatureSigningSample.Sign(current, "native", asynchronous, provider, null, new(), token,
                        fieldName: "Approval2", preserveApprovals: true).ConfigureAwait(false);
                    stages.Add(second); current = second.Bytes; target = "Approval3";
                }
            }
            if (control == "already-signed-target") target = "Approval";
            using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
            if (control == "pre-cancel") cancelled.Cancel();
            string? operationControl = control is "default-policy" or "already-signed-target" or "prior-partial"
                or "prior-unsupported" or "prior-tampered" ? null : control;
            object observation;
            try
            {
                var signed = await SignatureSigningSample.Sign(current, "native", asynchronous, provider, operationControl,
                    attempt, cancelled.Token, cancelled, target, preserveApprovals: control != "default-policy").ConfigureAwait(false);
                stages.Add(signed);
                if (control != "destination-dispose" || !signed.Report.CleanupFailed)
                    throw new InvalidOperationException("The fixed successive-signing control did not produce its observation.");
                observation = new { signed.Report, explanation = "The completed candidate carries the actual destination-only cleanup failure." };
            }
            catch (PdfException error) when (error.Operation == (asynchronous ? "SignAsync" : "Sign")
                && error.FeatureId == "PDF-080" && error.Code == "ResourceLimitExceeded" && error.LimitName == Limit(control))
            { observation = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            catch (PdfException error) when (error.Operation == (asynchronous ? "SignAsync" : "Sign")
                && error.FeatureId == "PDF-051" && error.Code == "UnsupportedFeature"
                && Reason(control) is { } reason && Equals(error.Data["PdfLibrary.SignatureSigningReason"], reason))
            { observation = new { error.Code, error.FeatureId, error.Operation, reason,
                priorIntegrity = error.Data["PdfLibrary.PriorSignatureIntegrity"]?.ToString() }; }
            catch (ArgumentException error) when (control == "invalid-policy" && error.ParamName == "signingOptions")
            { observation = new { code = error.GetType().Name, error.ParamName }; }
            catch (OperationCanceledException error) when ((control is "pre-cancel" or "provider-cancel")
                && cancelled.IsCancellationRequested && error.CancellationToken == cancelled.Token)
            { observation = new { code = "OperationCanceledException", originalToken = true }; }
            catch (SignatureSigningSample.TeachingDestinationFailure) when (control == "destination-prefix")
            { observation = new { code = "TeachingDestinationFailure", explanation = "Actual bounded destination failure; prefix facts follow." }; }
            var retainedSource = await SignatureSigningSample.Verify(current, asynchronous, token, multipleSignatures: true).ConfigureAwait(false);
            provider.Dispose();
            return new { status = Status, control, asynchronous, observation, attempt.Ownership, attempt.ProviderCalls,
                retainedSource, provider = new { provider.Calls, provider.AsyncCalls, provider.Disposed },
                interpretation = "Valid setup precedes the selected append and narrow catches. Independent verification observes the retained input afterward, including actual invalid-prior findings; it does not fabricate success or accept later changes. No consumer or check ran during implementation." };
        }
        finally
        {
            try { provider?.Dispose(); }
            finally { Array.Clear(source); foreach (var stage in stages) Array.Clear(stage.Bytes); }
        }
    }

    private static string? Reason(string control) => control switch {
        "default-policy" or "already-signed-target" => "ExistingSignature", "prior-partial" => "PriorCoverageUnsupported",
        "prior-unsupported" or "prior-tampered" => "PriorSignatureIntegrity", "provider-key" => "ProviderSignatureMismatch",
        "provider-size" => "ProviderSignatureSize", "provider-throw" => "ProviderFailure", _ => null
    };
    private static string? Limit(string control) => control switch {
        "prior-cap" => "MaxSigningPriorSignatures", "output-cap" => "MaxSigningOutputBytes", "work-cap" => "MaxSigningWork", _ => null
    };
}
