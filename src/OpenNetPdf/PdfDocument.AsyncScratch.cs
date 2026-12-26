namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    private static async Task<PdfDocument> OpenWithScratchAsync(Stream input, PdfOpenOptions limits,
        CancellationToken token, long started, PdfRecoveryOptions? recoveryOptions = null, PdfSecurityOpening? securityOpening = null)
    {
        var operation = recoveryOptions is null ? "OpenAsync" : "OpenRecoveredAsync";
        RecoveryInterpretation? interpretation = null;
        ReaderBudget? budget = null;
        BlankPageParser? parser = null;
        ScratchOwnership? ownership = null;
        IPdfScratchLease? lease = null;
        Stream? scratch = null;
        byte[]? buffer = null;
        Exception? primary = null;
        (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
        var published = false;
        try
        {
            token.ThrowIfCancellationRequested();
            if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= limits.Deadline)
                throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
            if (limits.MaxAccountedStorageBytes < 9280)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            budget = new ReaderBudget(limits, input, 0, token, started, preparingScratch: true, operationName: operation);
            if (securityOpening is not null) budget.AttachSecurityOpening(securityOpening);
            budget.Storage(2048); // Held through all preparation and parser continuations.
            ownership = new ScratchOwnership(Math.Min(limits.MaxInputBytes, limits.MaxScratchBytes))
                { Original = limits.LeaveOpen ? null : input };
            budget.Work(2); // Factory/request and stable Stream getter visits before acquisition.
            lease = await limits.AsyncScratchFactory!.CreateAsync(new PdfScratchRequest(ownership.MaximumBytes), token).ConfigureAwait(false);
            if (lease is null) throw AsyncScratchContract();
            // Do not discard a returned distinct lease at a post-await cancellation check.
            scratch = lease.Stream;
            if (scratch is null || ReferenceEquals(scratch, input)) throw AsyncScratchContract();
            ownership.Lease = lease; lease = null;
            budget.Work(1); // Await continuation, after ownership transfer.
            budget.Work(6);
            if (ownership.Lease.MaximumBytes != ownership.MaximumBytes || !scratch.CanRead || !scratch.CanWrite || !scratch.CanSeek
                || scratch.Position != 0 || scratch.Length != 0) throw AsyncScratchContract();
            budget.Check(); budget.Work(1025); buffer = new byte[1024];
            long copied = 0;
            while (true)
            {
                var demand = (int)Math.Min(1024, ownership.MaximumBytes - copied);
                var probe = demand == 0;
                if (probe) demand = 1;
                budget.Work(demand + 1L);
                var read = await input.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false);
                budget.Check(); budget.Work(1);
                if (read < 0 || read > demand) throw new IOException("Source returned an invalid read count.");
                if (read == 0) break;
                budget.Work(read);
                if (probe) throw budget.Limit(limits.MaxInputBytes <= limits.MaxScratchBytes ? "MaxInputBytes" : "MaxScratchBytes");
                budget.Work(read + 1L);
                await scratch.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                budget.Check(); budget.Work(1);
                copied = checked(copied + read);
                budget.Work(2);
                if (scratch.Position != copied || scratch.Length != copied || copied > ownership.MaximumBytes) throw AsyncScratchContract();
                budget.Check();
            }
            budget.Work(1); await scratch.FlushAsync(token).ConfigureAwait(false); budget.Check(); budget.Work(1);
            budget.Work(1); scratch.Position = 0; budget.Check();
            budget.Work(2);
            if (scratch.Position != 0 || scratch.Length != copied) throw AsyncScratchContract();
            budget.Check(); buffer = null; budget.ReleaseStorage(5184);
            budget.StartScratchParsing(scratch, copied);
            budget.Storage(4096);
            if (recoveryOptions is null)
            {
                parser = new BlankPageParser(budget, asynchronous: true,structuralSourceAdmission:true);
                parsed = await parser.ParseAsync().ConfigureAwait(false);
                await parser.ClearAsyncParsingAsync().ConfigureAwait(false);
                if (limits.SanitizationSource || limits.SanitizationActions) parser.ClearSanitizationState();
                parser = null;
            }
            else
            {
                var recovered = await RecoveryReader.ReadAsync(budget, recoveryOptions).ConfigureAwait(false);
                parsed = (recovered.Pages, recovered.Info, recovered.InfoStorage); interpretation = recovered.Interpretation;
            }
            budget.ReleaseStorage(4096);
            // ReleaseParsingStorage resets the inventory: explicitly retain preparation2048.
            budget.ReleaseParsingStorage(checked(768L * parsed.Pages.Length + parsed.InfoStorage + (interpretation?.Storage ?? 0)), continuationStorage: 2048);
            budget.Check();
            var document = new PdfDocument(scratch, true, budget, parsed.Pages, parsed.Info) { scratchOwnership = ownership, recovery = interpretation };
            parsed = default;
            ownership = null; lease = null; scratch = null; input = null!; limits = null!;
            budget.ReleaseStorage(2048); budget = null;
            published = true;
            return document;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (!published)
            {
                try
                {
                    if (parser is not null)
                    {
                        try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                        catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        finally { parser = null; }
                    }
                }
                finally
                {
                    parsed = default; // Clear result borrows on every failed publication, including parser-clear/final-check faults.
                    buffer = null; scratch = null; lease = null; // No terminal unpublished lease acquisition.
                    budget?.ClearSecurity();
                    try
                    {
                        if (ownership is not null)
                        {
                            try { await ownership.DisposeAsync().ConfigureAwait(false); }
                            catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        }
                        else if (!limits.LeaveOpen)
                        {
                            try { await input.DisposeAsync().ConfigureAwait(false); }
                            catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        }
                    }
                    finally
                    {
                        ownership = null; input = null!; limits = null!; parser = null;
                        budget?.ReleaseAllStorage(); budget = null; primary = null;
                    }
                }
            }
        }
    }
    private static ArgumentException AsyncScratchContract()
        => new("Async scratch factory returned an invalid exclusive lease.", "AsyncScratchFactory");
}
