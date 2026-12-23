namespace PdfLibrary;

public sealed partial class PdfDocument
{
    public PdfFormDataExportResult ExportFormData(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options = null, CancellationToken cancellationToken = default)
    { Enter(); return ExportFormDataCore(destination, format, options, cancellationToken, false).GetAwaiter().GetResult(); }

    public Task<PdfFormDataExportResult> ExportFormDataAsync(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options = null, CancellationToken cancellationToken = default)
    { Enter(); return ExportFormDataCore(destination, format, options, cancellationToken, true).AsTask(); }

    private async ValueTask<PdfFormDataExportResult> ExportFormDataCore(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options, CancellationToken token, bool asynchronous)
    {
        var name = asynchronous ? nameof(ExportFormDataAsync) : nameof(ExportFormData);
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; FormDataExportBudget? local = null; Exception? primary = null;
        bool acquired = false, leave = true, attached = false;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this); ArgumentNullException.ThrowIfNull(destination);
            if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format));
            var limits = FormDataExportBudget.Snapshot(options); options = null; leave = limits.LeaveOpen;
            if (ReferenceEquals(destination, source) || ReferenceEquals(destination, budget.Source) || !destination.CanWrite)
                throw new ArgumentException("Destination must be writable and distinct from the reader source.", nameof(destination));
            acquired = true; budget.Begin(token, name, limits.Deadline);
            local = new(limits, name, token, amount => budget.Work(amount), amount => budget.Storage(amount), () => budget.Check(), true);
            budget.AttachOwnedBudget(local.ObserveWork, local.ObserveStorage, static _ => { }); attached = true;
            local.Reserve(4096);
            var selectors = FormDataExportPlan.Selectors(limits.FieldNames, local);
            budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, name, fixedHeadersReserved: true)
                { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            parser.SelectFormInventory();
            if (asynchronous) await parser.ParseAsync().ConfigureAwait(false); else parser.Parse();
            var snapshotStorage = budget.TotalStorage;
            var snapshot = parser.DetachFormInventory();
            // Detach transfers the inventory to us and refunds its parser-held
            // storage. Keep that exact retained allocation funded through the
            // simultaneous source snapshot / frozen-plan overlap.
            local.Reserve(snapshotStorage - budget.TotalStorage);
            if (asynchronous) await parser.ClearAsyncParsingAsync(null).ConfigureAwait(false);
            parser.ClearOptionalContentInventory(); parser = null;
            var plan = FormDataExportPlan.Create(snapshot, selectors, format, local);
            snapshot = null; selectors = null;
            var writer = new FormDataExportWriter(local);
            var written = await writer.Write(plan, format, destination, asynchronous).ConfigureAwait(false);
            local.Check(); return new(plan.Written, plan.NameOnly, plan.Omitted, written);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; throw; }
            }
            finally
            {
                try
                {
                    try { parser?.ClearOptionalContentInventory(); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; throw; }
                }
                finally
                {
                    parser = null;
                    try
                    {
                        if (attached) budget.DetachOwnedBudget();
                        try { budget.RestoreStorage(retained); }
                        catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        catch (Exception error) { primary = error; throw; }
                    }
                    finally
                    {
                        try
                        {
                            if (acquired && !leave)
                                try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                                catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                            if (primary is null) local?.Check();
                        }
                        finally { local = null; destination = null!; Exit(); }
                    }
                }
            }
        }
    }
}
