namespace PdfLibrary;

internal readonly record struct RecoveryReadResult(PdfPageGeometry[] Pages, PdfDocumentInfo? Info,
    long InfoStorage, RecoveryInterpretation Interpretation);

internal static class RecoveryReader
{
    internal static RecoveryReadResult Read(ReaderBudget budget, PdfRecoveryOptions options)
    {
        var pending = ReadCore(budget, options, asynchronous: false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous recovery cannot suspend.");
        return pending.GetAwaiter().GetResult();
    }

    internal static ValueTask<RecoveryReadResult> ReadAsync(ReaderBudget budget, PdfRecoveryOptions options)
        => ReadCore(budget, options, asynchronous: true);

    private static async ValueTask<RecoveryReadResult> ReadCore(ReaderBudget budget, PdfRecoveryOptions options, bool asynchronous)
    {
        budget.SetRecoveryDeadline(options.Deadline);
        budget.Storage(2048); // Coordinator, scan counters, detached-result slots and continuations.
        var baseline = budget.StorageCheckpoint;
        var scan = new RecoveryScan(options);
        BlankPageParser? parser = null;
        var seam = false;
        Exception? primary = null;
        try
        {
            parser = new(budget, asynchronous, budget.OperationName) { RecoveryProbeCase = options.Case };
            try
            {
                var strict = asynchronous ? await parser.ParseAsync().ConfigureAwait(false) : parser.Parse();
                await Clear().ConfigureAwait(false);
                budget.RestoreStorage(baseline + 768L * strict.Pages.Length + strict.InfoStorage);
                budget.Storage(576);
                var unchanged = new RecoveryInterpretation(options);
                unchanged.Freeze(budget, scan);
                return new(strict.Pages, strict.Info, strict.InfoStorage, unchanged);
            }
            catch (RecoverySeamException) { seam = true; }
            catch (Exception error) { primary = error; throw; }
            finally { await Clear().ConfigureAwait(false); }
            if (!seam) throw new InvalidOperationException("Recovery must begin at its selected syntax seam.");
            budget.RestoreStorage(baseline);

            parser = new(budget, asynchronous, budget.OperationName);
            budget.ActiveRecoveryScan = scan;
            var pointer = await parser.RecoveryPointer(asynchronous).ConfigureAwait(false);
            long first, last;
            if (options.Case == PdfRecoveryCase.StartXrefWithin64Bytes)
            {
                first = Math.Max(0, pointer.Declared - 64);
                last = Math.Min(Math.Min(budget.Length - 4, pointer.Tail - 1), pointer.Declared > long.MaxValue - 64 ? long.MaxValue : pointer.Declared + 64);
            }
            else first = last = pointer.Declared;
            // At most 129 offsets; the sparse candidate array has fixed bounded capacity.
            budget.Storage(1104);
            var offsets = new long[129]; var count = 0;
            for (var candidate = first; candidate <= last; candidate++)
            {
                budget.Work(1, candidate);
                if (options.Case == PdfRecoveryCase.StartXrefWithin64Bytes && candidate == pointer.Declared) continue;
                if (await parser.RecoveryKeyword(candidate, asynchronous).ConfigureAwait(false)) offsets[count++] = candidate;
                if (candidate == long.MaxValue) break;
            }
            budget.ActiveRecoveryScan = null;
            await Clear().ConfigureAwait(false);
            budget.RestoreStorage(baseline + 1104);

            RecoveryReadResult chosen = default;
            var valid = 0; long chosenStorage = 0;
            PdfRecoveryFailureReason lastFailure = PdfRecoveryFailureReason.NoCandidate;
            for (var i = 0; i < count; i++)
            {
                var candidate = offsets[i]; scan.Candidate(budget, candidate);
                var checkpoint = budget.StorageCheckpoint;
                RecoveryInterpretation? interpretation = null;
                var keep = false;
                try
                {
                    budget.Storage(576);
                    interpretation = new(options) { Xref = candidate, DeclaredXref = pointer.Declared,
                        OperandOffset = pointer.Operand, OperandLength = pointer.Length };
                    if (options.Case == PdfRecoveryCase.StartXrefWithin64Bytes)
                        interpretation.Add(options.Case, pointer.Operand, pointer.Length, null, null, pointer.Declared, candidate, budget);
                    parser = new(budget, asynchronous, budget.OperationName) { Recovery = interpretation };
                    if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
                    else parser.Parse(revisionEnvelope: true);
                    await parser.AnchorRecovery(asynchronous, scan).ConfigureAwait(false);
                    await parser.RefuseRevisionExtensions(asynchronous).ConfigureAwait(false);
                    PdfRevisionSignatureImpactReport impact;
                    try { impact = await parser.InspectRevisionSignatures(asynchronous).ConfigureAwait(false); }
                    catch (PdfException error) when (error.Code is "UnsupportedFeature" or "MalformedInput")
                    { throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, candidate); }
                    if (impact.Impact != PdfRevisionSignatureImpact.NoSignatureDetected)
                        throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.SignaturePolicy, candidate);
                    await Clear().ConfigureAwait(false);
                    // Drop envelope and visited graphs; repair descriptors remain admitted.
                    budget.RestoreStorage(checkpoint + interpretation.Storage - 512);
                    // Freeze before the second parse: it may only replay the same physical descriptors.
                    interpretation.Freeze(budget, scan);
                    parser = new(budget, asynchronous, budget.OperationName) { Recovery = interpretation };
                    var parsed = asynchronous ? await parser.ParseAsync().ConfigureAwait(false) : parser.Parse();
                    await Clear().ConfigureAwait(false);
                    if (interpretation.Records.Length == 0) throw budget.Malformed(candidate);
                    valid++;
                    if (valid > 1) throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.Ambiguous, candidate);
                    chosen = new(parsed.Pages, parsed.Info, parsed.InfoStorage, interpretation);
                    chosenStorage = checked(768L * parsed.Pages.Length + parsed.InfoStorage + interpretation.Storage);
                    keep = true;
                }
                catch (PdfException error) when (error.RecoveryFailureReason is PdfRecoveryFailureReason.SignaturePolicy or PdfRecoveryFailureReason.Ambiguous)
                { primary = error; throw; }
                catch (PdfException error) when (error.FeatureId == "PDF-006")
                { primary = error; throw; }
                catch (PdfException error) when (error.Code is "MalformedInput" or "UnsupportedFeature")
                {
                    primary = error;
                    lastFailure = error.RecoveryFailureReason == PdfRecoveryFailureReason.UnsupportedSourceVariant || error.Code == "UnsupportedFeature"
                        ? PdfRecoveryFailureReason.UnsupportedSourceVariant : PdfRecoveryFailureReason.UnapprovedDamage;
                }
                catch (Exception error) { primary = error; throw; }
                finally
                {
                    await Clear().ConfigureAwait(false);
                    budget.RestoreStorage(keep ? checked(checkpoint + chosenStorage) : checkpoint);
                    if (primary?.Data.Contains("PdfLibrary.CleanupFailed") == true) throw primary;
                }
                primary = null;
            }
            if (valid == 0) throw RecoveryInterpretation.Failure(budget, lastFailure, pointer.Operand);
            // Counts include rejected candidates after the chosen one. Publish only the final total.
            chosen.Interpretation.RefreshCounts(budget, scan);
            budget.Check();
            budget.ReleaseStorage(1104);
            return chosen;
        }
        catch (PdfException error) when ((error.Code is "MalformedInput" or "UnsupportedFeature")
            && error.RecoveryFailureReason is null && error.FeatureId != "PDF-006")
        {
            primary = error;
            var replacement = RecoveryInterpretation.Failure(budget,
                error.Code == "UnsupportedFeature" ? PdfRecoveryFailureReason.UnsupportedSourceVariant : PdfRecoveryFailureReason.UnapprovedDamage, error.SourceOffset);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) replacement.Data["PdfLibrary.CleanupFailed"] = true;
            primary = replacement; throw replacement;
        }
        catch (PdfException error) when (error.Operation != budget.OperationName)
        { primary = error.InRecoveryOperation(budget.OperationName); throw primary; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            budget.ActiveRecoveryScan = null;
            try { await Clear().ConfigureAwait(false); }
            finally { budget.ReleaseStorage(2048); }
        }

        async ValueTask Clear()
        {
            if (parser is not { } current) return;
            parser = null;
            if (asynchronous)
            {
                try { await current.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                catch (Exception) when (primary is not null)
                { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
            }
            else current.ClearAsyncParsing();
        }
    }
}
