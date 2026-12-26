namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    internal AttachmentResourceLimits EffectiveImportAttachmentLimits(AttachmentResourceLimits destination)
        => AttachmentResourceLimits.From(budget.Limits, destination);

    internal void SetImportAttachmentLimits(AttachmentResourceLimits limits) => budget.ImportAttachmentLimits = limits;

    internal async ValueTask<CopiedAttachmentImport> ProjectAttachmentImport(IReadOnlyList<string> names,
        bool includePortfolio, bool asynchronous, Action<long> retain, Action<long> releaseRetention,
        Action<long> work, Action checkpoint, Action<long, bool, long> production, Action<long> text,
        Func<AttachmentPayloadValidation, long> validate)
    {
        long retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; Exception? primary = null;
        try
        {
            budget.Storage(18_432);
            parser = new BlankPageParser(budget, asynchronous, budget.OperationName, fixedHeadersReserved: true)
            { Recovery = recovery is { Records.Length: > 0 } ? recovery : null };
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            return await parser.CaptureAttachmentImport(names, includePortfolio, asynchronous,
                retain, releaseRetention, work, checkpoint, production, text, validate).ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                {
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                }
            }
            finally { parser = null; budget.RestoreStorage(retained); }
        }
    }
}
