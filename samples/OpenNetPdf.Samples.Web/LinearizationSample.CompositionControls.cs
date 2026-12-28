namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    private static async Task<object> CompositionControl(string name, bool asynchronous, CancellationToken token)
    {
        string control = name[12..];
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(90)); token = deadline.Token;
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(token);
        char[] password = TeachingUser.ToCharArray();
        var scratch = control == "scratch-cleanup" ? new ScratchFactory("scratch-dispose-failure") : null;
        var output = new Destination(asynchronous, failingDispose: control == "destination-cleanup");
        var retry = new Destination(asynchronous);
        using var builder = Builder();
        try {
            var setup = await CompositionWitness(builder, asynchronous, token).ConfigureAwait(false);
            bool restricted = control is "restricted-widen" or "restricted-known-owner";
            object? origin = restricted ? await ImportProtectedOrigin(builder, false, asynchronous, token).ConfigureAwait(false) : null;
            int pages = setup.Pages + (restricted ? 1 : 0);
            var before = new { content = Snapshot(builder, pages, token), catalog = BuilderCatalog(builder, pages, token), authorization = builder.GetAuthorizationInfo(token) };
            if (control == "pre-cancel") cancelled.Cancel();
            var attemptToken = control == "pre-cancel" ? cancelled.Token : token;
            var permissions = control == "restricted-widen" ? new PdfSecurityPermissions(true, true, true, true, true, true, true, true) : null;
            var options = Options(true, asynchronous, scratch, control, password.AsMemory(),
                transforms: control == "lossy-decoded-cap" ? 8 : 15, knownOwner: control == "restricted-known-owner", permissions: permissions);
            PdfSaveReport? report = null; object? observation = null;
            if (control is "missing-password" or "wrong-password") {
                // Valid selected-profile production save precedes the narrow Open catch.
                report = await Save(builder, output, options, asynchronous, token).ConfigureAwait(false);
                var input = new Input(output.Buffer.AsMemory(0, output.Count), asynchronous); PdfDocument? document = null; Exception? primary = null;
                try {
                    try {
                        ReadOnlyMemory<char>? supplied = control == "missing-password" ? null : "incorrect-teaching-value".AsMemory();
                        document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(supplied), token).ConfigureAwait(false)
                            : PdfDocument.Open(input, OpenOptions(supplied), token);
                    }
                    catch (PdfException error) when (error.Operation == (asynchronous ? "OpenAsync" : "Open") && error.FeatureId == "PDF-050"
                        && error.Code == (control == "missing-password" ? "PasswordRequired" : "InvalidPassword")) {
                        observation = new { error.Code, error.Operation, error.FeatureId };
                    }
                }
                catch (Exception error) { primary = error; throw; }
                finally {
                    try { if (document is not null) {
                        try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                        catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
                    } }
                    finally { await input.Close().ConfigureAwait(false); }
                }
            }
            else {
                try {
                    report = await Save(builder, output, options, asynchronous, attemptToken).ConfigureAwait(false);
                    if (control is "destination-open" or "destination-close" || control == "destination-cleanup" && report.CleanupFailed)
                        observation = new { completed = true, report,
                            reopened = await Reopen(output.Buffer, output.Count, asynchronous, token, password.AsMemory()).ConfigureAwait(false) };
                }
                catch (PdfException error) when (CompositionLimit(error, control, asynchronous)) {
                    observation = new { error.Code, error.Operation, error.FeatureId, error.LimitName };
                }
                catch (PdfException error) when (restricted && error.Code == "PermissionDenied" && error.FeatureId == "PDF-050"
                    && error.Operation == (asynchronous ? "SaveAsync" : "Save") && Equals(error.Data["PdfLibrary.Permission"], "PreservedEncryptedOutput")
                    && (control != "restricted-known-owner" || Equals(error.Data["PdfLibrary.SecurityReason"], "RestrictedOriginOwnerCredentialUnavailable"))) {
                    observation = new { error.Code, error.Operation, error.FeatureId, permission = error.Data["PdfLibrary.Permission"], reason = error.Data["PdfLibrary.SecurityReason"] };
                }
                catch (OperationCanceledException error) when (control == "pre-cancel" && error.CancellationToken == attemptToken) {
                    observation = new { code = "OperationCanceledException", originalToken = true };
                }
                catch (IOException error) when (control == "scratch-cleanup" && ReferenceEquals(error, scratch!.Failure)) {
                    observation = new { code = "IOException", originalScratchFailure = true, cleanupFailure = error.Data["PdfLibrary.CleanupFailed"] };
                }
            }
            if (observation is null) throw new InvalidOperationException("The fixed composition control was not observed.");
            var ownership = new { output.Closed, output.AsyncWrites, output.AsyncDisposed, output.SeekCalls, output.Count, options.LeaveOpen };
            setup.Reuse?.Invoke();
            var after = new { content = Snapshot(builder, pages, token), catalog = BuilderCatalog(builder, pages, token), authorization = builder.GetAuthorizationInfo(token) };
            // Ordinary restoration remains protected even after a failed selected Save.
            var restored = await Save(builder, retry, Options(false, asynchronous, password: password.AsMemory()), asynchronous, token).ConfigureAwait(false);
            var reopenedRetry = await Reopen(retry.Buffer, retry.Count, asynchronous, token, password.AsMemory()).ConfigureAwait(false);
            return new { status = CompositionStatus, control = name, asynchronous, setup.Sources, origin, before, after, observation, report, ownership,
                originalHandleReused = setup.Reuse is not null, scratch = scratch?.Facts(),
                ordinary = new { report = restored, bytes = retry.Count, reopened = reopenedRetry },
                qualification = "Actual independent03 consumers; integration is pending. No clear fallback, credential disclosure, fabricated success or ciphertext equality assertion. Planning/probe failures precede output; later I/O/cancel may leave a prefix. No verification ran." };
        }
        finally {
            Array.Clear(password);
            try { try { await output.Close().ConfigureAwait(false); } finally { output.Clear(); } }
            finally {
                try { try { await retry.Close().ConfigureAwait(false); } finally { retry.Clear(); } }
                finally { if (scratch is not null) await scratch.Close(asynchronous).ConfigureAwait(false); }
            }
        }
    }

    private static bool CompositionLimit(PdfException error, string control, bool asynchronous)
    {
        string? limit = control switch {
            "encrypted-bytes-cap" => "MaxEncryptedBytes", "optimization-work-cap" => "MaxOptimizationWork",
            "lossy-decoded-cap" => "MaxOptimizationDecodedBytes", _ => null
        };
        return limit is not null && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
            && error.Operation == (asynchronous ? "SaveAsync" : "Save") && error.LimitName == limit;
    }
}
