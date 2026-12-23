using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocument
{
    internal void EnterImport() => Enter();
    internal void ExitImport() => Exit();
    internal TimeSpan ImportDeadline => budget.Limits.Deadline;
    internal void PreflightImportEntry(CancellationToken token, long started, TimeSpan deadline,
        string operation, long builderStorage, Action<long> preflightDestinationStorage, bool inspectPageContent = true)
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline)
            throw new PdfException("ResourceLimitExceeded", operation, "Deadline", "PDF-080");
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Security?.RequireImport(operation, operation is "ImportAttachments" or "ImportAttachmentsAsync");
        if (RecoveryReport is { AppliedRepairs.Count: > 0 })
            throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-005");
        if (inspectPageContent) foreach (var page in pages)
        {
            token.ThrowIfCancellationRequested();
            if (page.CompatibilityReport is { IgnoredOperatorCount: > 0 })
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-006");
        }
        if (budget.Source.Length != budget.Length)
            throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
        preflightDestinationStorage(512);
        ImportOperationBudget.PreflightEntry(budget.TotalStorage, checked(builderStorage + 512),
            scratchOwnership?.MaximumBytes ?? 0, operation);
    }
    internal void AttachImportBudget(ImportOperationBudget context, long builderStorage, Action<long, bool> observer)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        context.Check();
        context.AdmitEntry(budget.TotalStorage, builderStorage, scratchOwnership?.MaximumBytes ?? 0);
        budget.AttachImport(context, observer);
    }
    internal void SetImportImageLimits(ImageCodecLimits limits) => budget.ImportImageLimits = limits;
    internal void SetImportColorLimits(ColorResourceLimits limits) => budget.ImportColorLimits = limits;
    internal void SetImportNavigationLimits(NavigationResourceLimits limits) => budget.ImportNavigationLimits = limits;
    internal void SetImportStructureLimits(StructureResourceLimits limits) => budget.ImportStructureLimits = limits;
    internal void SetImportOptionalContentLimits(OptionalContentResourceLimits limits) => budget.ImportOptionalContentLimits = limits;
    internal OptionalContentResourceLimits EffectiveImportOptionalContentLimits(OptionalContentResourceLimits destination)
        => OptionalContentResourceLimits.From(budget.Limits, destination);
    internal NavigationResourceLimits EffectiveImportNavigationLimits(NavigationResourceLimits destination)
        => NavigationResourceLimits.From(budget.Limits, destination);
    internal void DetachImportBudget() => budget.DetachImport();

    internal void CheckImportSource(CancellationToken token, TimeSpan deadline, string operation)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Begin(token, operation, deadline);
        budget.Work(1);
    }

    internal CopiedPdfBatch ProjectPageImport(int[] selection, PdfImportOptions limits, TimeSpan deadline,
        CancellationToken token, Action<int, PdfPageGeometry, CopiedPdfValue, CopiedPdfValue> stage,
        Action<long, int, int> identity, Action checkpoint, Action<long> observe,
        Action<long> retain, Action<long> releaseRetention, Action<long> workspace,
        Action<long> releaseWorkspace, Action<long> payload, Action<long> decoded,
        Action imageAdded, Action<int, int, int, int, PdfCompatibilityReport?> pageDepth, Action<int, int> transparencyBounds)
    {
        foreach (var index in selection)
        {
            checkpoint(); budget.Work(1);
            if (index < 0 || index >= pages.Length)
                throw new ArgumentOutOfRangeException("pageIndexes");
        }
        if (selection.Length == 0) throw new InvalidOperationException("Empty import must not reparse.");
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null;
        Exception? primary = null;
        try
        {
            budget.Storage(16_384);
            parser = new BlankPageParser(budget, asyncOperation: "ImportPages") { ReuseUnicodeFontMetadata = true };
            parser.SelectBlankImport(selection, limits, stage, identity, checkpoint, pageDepth, transparencyBounds);
            parser.StartImportCopy(limits, retain, releaseRetention, workspace, releaseWorkspace, payload, observe, identity, decoded, imageAdded);
            var parsed = parser.Parse();
            if (parsed.Pages.Length != pages.Length) throw budget.Malformed();
            for (var i = 0; i < pages.Length; i++)
            {
                checkpoint(); budget.Work(1);
                if (!SamePageGeometry(parsed.Pages[i], pages[i])) throw budget.Malformed();
            }
            return parser.FinishImportCopy();
        }
        catch (PdfException error) when (error.Operation != "ImportPages")
        {
            var mapped = new PdfException(error.Code, "ImportPages", error.LimitName,
                error.FeatureId, error.SourceOffset);
            primary = mapped;
            try
            { if (error.Data.Contains("PdfLibrary.CleanupFailed")) mapped.Data["PdfLibrary.CleanupFailed"] = true; }
            catch (Exception) { /* Optional diagnostics do not replace the import failure. */ }
            throw mapped;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                try { parser?.ClearAsyncParsing(); }
                catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
            }
            finally { parser = null; primary = null; budget.RestoreStorage(retained); }
        }
    }
}
