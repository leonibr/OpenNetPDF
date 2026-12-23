namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private SourceStructureData? sourceStructure;
    private bool retainStructureInspection;
    private bool structureAcquisitionRefused;
    private int? structureWitnessPage;

    internal void SelectStructureInventory() { retainStructureInspection = true; SelectNavigationInventory(); }
    internal ValueTask<PdfStructure?> InspectStructure(bool asynchronous)
    { budget.Check(); if (structureAcquisitionRefused) throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-055"); if (sourceStructure is { Completed: false }) throw new InvalidOperationException("Structure acquisition is incomplete."); return ValueTask.FromResult(sourceStructure?.Snapshot); }
    internal void ClearStructureInventory()
    { sourceStructure?.Dispose(); sourceStructure = null; structureWitnessPage = null; structureAppearanceAdmissionOwner=null; structureNonordinaryResourceDepth=0; retainStructureInspection = false; structureAcquisitionRefused = false; }

    private sealed class SourceStructureAcquisition(BlankPageParser owner) : IDisposable
    {
        public void Dispose()
        { try { if (!owner.retainStructureInspection || owner.sourceStructure is { Completed: false }) owner.ClearStructureInventory(); } finally { owner.budget.ReleaseStorage(64); } }
    }

    private async ValueTask<SourceStructureAcquisition> BeginStructureAcquisition(Dictionary catalog, long origin, bool asynchronous)
    {
        sourceStructure?.Dispose(); sourceStructure = null; structureWitnessPage = null;
        structureAcquisitionRefused = false;
        var limits = StructureResourceLimits.From(budget.Limits);
        if (budget.ImportStructureLimits is { } destination) limits = limits.Min(destination);
        try
        {
            sourceStructure = await ReadSourceStructure(catalog, origin, asynchronous, limits).ConfigureAwait(false);
        }
        catch (PdfException error) when (!retainStructureInspection
            && importCopier is null
            && (error.FeatureId == "PDF-055" && error.Code is "MalformedInput" or "UnsupportedFeature"
                || IsStructureResourceLimit(error)))
        {
            // General document opening remains available; explicit structure
            // inspection reparses with retention enabled and reports the refusal.
            sourceStructure = null;
            structureAcquisitionRefused = true;
        }
        try { budget.Storage(64, origin); return new(this); }
        catch { ClearStructureInventory(); throw; }
    }

    private void FinishStructureAcquisition()
    {
        structureWitnessPage = null;
        if (sourceStructure is not { } data) return;
        try { _ = CompleteSourceStructure(data); }
        catch (PdfException error) when (DeferStructureRefusalOnOpen(error)) { return; }
        importCopier?.CaptureStructure(data);
    }

    private bool DeferStructureRefusalOnOpen(PdfException error)
    {
        if (retainStructureInspection || importCopier is not null
            || !(error.FeatureId == "PDF-055" && error.Code is "MalformedInput" or "UnsupportedFeature"
                || IsStructureResourceLimit(error))) return false;
        sourceStructure?.Dispose(); sourceStructure = null;
        structureWitnessPage = null; structureAcquisitionRefused = true;
        return true;
    }

    private bool CanDeferStructureAdmissionOnOpen
        => structureAcquisitionRefused && !retainStructureInspection && importCopier is null;

    private static bool IsStructureResourceLimit(PdfException error)
        => error.FeatureId == "PDF-080" && error.Code == "ResourceLimitExceeded"
            && error.LimitName is "MaxStructureElements" or "MaxStructureNodes" or "MaxStructureDepth"
                or "MaxStructureContentItems" or "MaxStructureTextBytes" or "MaxStructureParentTreeEntries";

    private void RequireNoRootStructureParent(Dictionary page)
    { if (structureAcquisitionRefused) return; foreach (string key in new[] { "StructParents", "StructParent" }) { budget.Work(1); if (TryGet(page, key, out var value) && PatternResolve(value) is not Null) throw MissingStructureParent(); } }
    private async ValueTask RequireNoRootStructureParentAsync(Dictionary page)
    { if (structureAcquisitionRefused) return; foreach (string key in new[] { "StructParents", "StructParent" }) { budget.Work(1); if (TryGet(page, key, out var value) && await PatternResolveAsync(value).ConfigureAwait(false) is not Null) throw MissingStructureParent(); } }
    private PdfException MissingStructureParent()
    { var error = new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-055"); error.Data["PdfLibrary.UnsupportedBoundary"] = "I46-structure-parent-without-root"; return error; }

    private sealed partial class ImportCopier
    {
        private StructureImportData? structureProjection;
        internal bool HasStructureProjection => structureProjection is not null;
        internal void CaptureStructure(SourceStructureData data)
        { structureProjection = owner.CaptureSourceStructureImport(data, retain); }
    }
}
