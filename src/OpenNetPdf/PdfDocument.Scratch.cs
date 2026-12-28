using System.Runtime.ExceptionServices;

namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    private static PdfDocument OpenWithScratch(Stream input, PdfOpenOptions limits,
        CancellationToken token, long started, PdfRecoveryOptions? recoveryOptions = null, PdfSecurityOpening? securityOpening = null)
    {
        var operation = recoveryOptions is null ? "Open" : "OpenRecovered";
        const long copyStorage = 5184;
        token.ThrowIfCancellationRequested();
        if (System.Diagnostics.Stopwatch.GetElapsedTime(started) >= limits.Deadline)
            throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
        if (limits.MaxAccountedStorageBytes < copyStorage + 2048)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
        var budget = new ReaderBudget(limits, input, 0, token, started, preparingScratch: true, operationName: operation);
        if (securityOpening is not null) budget.AttachSecurityOpening(securityOpening);
        // The fixed grant is reserved before entering the caller's factory boundary.
        var ownership = new ScratchOwnership(Math.Min(limits.MaxInputBytes, limits.MaxScratchBytes));
        byte[]? buffer = null;
        var copyReleased = false;
        try
        {
            budget.Work(2); // Factory and stable identity-getter visits, before acquisition.
            var lease = limits.ScratchFactory!.Create(new PdfScratchRequest(ownership.MaximumBytes), token);
            if (lease is null) { budget.Check(); throw ScratchContract(); }
            // A throwing identity getter or an alias never transfers lease ownership.
            var scratch = lease.Stream;
            if (scratch is null || ReferenceEquals(scratch, input)) { budget.Check(); throw ScratchContract(); }
            ownership.Lease = lease;
            budget.Check();
            budget.Work(6); // Grant, three capabilities, position and extent.
            if (lease.MaximumBytes != ownership.MaximumBytes || !scratch.CanRead || !scratch.CanWrite || !scratch.CanSeek ||
                scratch.Position != 0 || scratch.Length != 0) throw ScratchContract();
            budget.Check();
            budget.Work(1025); // Array creation plus initialization.
            buffer = new byte[1024];
            long copied = 0;
            while (true)
            {
                var demand = (int)Math.Min(buffer.Length, ownership.MaximumBytes - copied);
                var probe = demand == 0;
                if (probe) demand = 1;
                budget.Work(demand + 1L);
                var read = input.Read(buffer, 0, demand);
                budget.Check();
                if (read < 0 || read > demand) throw new IOException("Source returned an invalid read count.");
                if (read == 0) break;
                budget.Work(read);
                if (probe) throw budget.Limit(limits.MaxInputBytes <= limits.MaxScratchBytes ? "MaxInputBytes" : "MaxScratchBytes");
                budget.Work(read + 1L);
                scratch.Write(buffer, 0, read);
                budget.Check();
                copied = checked(copied + read);
                budget.Work(2);
                if (scratch.Position != copied || scratch.Length != copied) throw ScratchContract();
                budget.Check();
            }
            budget.Work(1);
            scratch.Flush(); budget.Check();
            budget.Work(1);
            scratch.Position = 0; budget.Check();
            budget.Work(2);
            if (scratch.Position != 0 || scratch.Length != copied) throw ScratchContract();
            budget.Check();
            buffer = null;
            budget.ReleaseStorage(copyStorage); copyReleased = true;
            budget.StartScratchParsing(scratch, copied);
            RecoveryInterpretation? interpretation = null;
            (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed;
            if (recoveryOptions is null)
            {
                var parser = new BlankPageParser(budget, structuralSourceAdmission: true);
                parsed = parser.Parse();
                if (limits.SanitizationSource || limits.SanitizationActions) parser.ClearSanitizationState();
            }
            else
            {
                var recovered = RecoveryReader.Read(budget, recoveryOptions);
                parsed = (recovered.Pages, recovered.Info, recovered.InfoStorage); interpretation = recovered.Interpretation;
            }
            budget.ReleaseParsingStorage(768L * parsed.Pages.Length + parsed.InfoStorage + (interpretation?.Storage ?? 0));
            var document = new PdfDocument(scratch, true, budget, parsed.Pages, parsed.Info) { recovery = interpretation };
            ownership.Original = limits.LeaveOpen ? null : input;
            document.scratchOwnership = ownership;
            return document;
        }
        catch (Exception primary)
        {
            buffer = null;
            if (!copyReleased) budget.ReleaseStorage(copyStorage);
            budget.ClearSecurity();
            // Original input cleanup remains in Open's existing catch; do not attempt it twice.
            try { ownership.Dispose(); }
            catch (Exception) { MarkCleanupFailed(primary); }
            budget.ReleaseAllStorage();
            throw;
        }
    }

    private static ArgumentException ScratchContract()
        => new("Scratch factory returned an invalid exclusive lease.", "ScratchFactory");

    private static void MarkCleanupFailed(Exception primary)
    {
        try { primary.Data["PdfLibrary.CleanupFailed"] = true; }
        catch (Exception) { /* Optional diagnostics cannot replace the primary exception. */ }
    }

    private sealed class ScratchOwnership(long maximumBytes)
    {
        internal long MaximumBytes = maximumBytes;
        internal IPdfScratchLease? Lease;
        internal Stream? Original;

        internal void Dispose()
        {
            Exception? primary = null;
            var lease = Lease; Lease = null;
            try { lease?.Dispose(); }
            catch (Exception failure) { primary = failure; }
            finally { lease = null; MaximumBytes = 0; }
            var original = Original; Original = null;
            try { original?.Dispose(); }
            catch (Exception failure)
            {
                if (primary is null) primary = failure;
                else MarkCleanupFailed(primary);
            }
            finally { original = null; }
            if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
        }

        internal async ValueTask DisposeAsync()
        {
            Exception? primary = null;
            var lease = Lease; Lease = null;
            try { if (lease is not null) await lease.DisposeAsync().ConfigureAwait(false); }
            catch (Exception failure) { primary = failure; }
            finally { lease = null; MaximumBytes = 0; }
            var original = Original; Original = null;
            try { if (original is not null) await original.DisposeAsync().ConfigureAwait(false); }
            catch (Exception failure)
            {
                if (primary is null) primary = failure;
                else MarkCleanupFailed(primary);
            }
            finally { original = null; }
            if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
        }
    }
}
