namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfFormDataExportResult ExportFormData(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options = null, CancellationToken cancellationToken = default)
        => ExportFormDataCore(destination, format, options, cancellationToken, false).GetAwaiter().GetResult();

    public Task<PdfFormDataExportResult> ExportFormDataAsync(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options = null, CancellationToken cancellationToken = default)
        => ExportFormDataCore(destination, format, options, cancellationToken, true).AsTask();

    private async ValueTask<PdfFormDataExportResult> ExportFormDataCore(Stream destination, PdfFormDataFormat format,
        PdfFormDataExportOptions? options, CancellationToken token, bool asynchronous)
    {
        var name = asynchronous ? nameof(ExportFormDataAsync) : nameof(ExportFormData);
        using var operation = PatternOperation.Begin(this, name, token, AuthorizationAccess.Extract);
        Exception? primary = null; bool acquired = false, leave = true; FormDataExportBudget? local = null;
        try
        {
            ArgumentNullException.ThrowIfNull(destination);
            if (!Enum.IsDefined(format)) throw new ArgumentOutOfRangeException(nameof(format));
            var limits = FormDataExportBudget.Snapshot(options); options = null; leave = limits.LeaveOpen;
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            acquired = true;
            local = new(limits, name, token, amount => operation.Charge(amount), amount => operation.Reserve(amount), operation.Check, false);
            local.Reserve(4096);
            var selectors = FormDataExportPlan.Selectors(limits.FieldNames, local);
            for (var batch = copiedBatches; batch is not null; batch = batch.Next) local.Node(2);
            var snapshot = FormSnapshotForOperation();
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
                if (acquired && !leave)
                    try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                if (primary is null) local?.Check();
            }
            finally { destination = null!; local = null; }
        }
    }
}
