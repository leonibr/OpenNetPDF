namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    /// <summary>Inspects admitted source structure without changing fail-closed acquisition.</summary>
    public PdfStructureInspectionResult ValidateStructure(CancellationToken cancellationToken = default)
    {
        var diagnostics = new PdfStructureInspectionAccumulator(budget.Limits.MaxStructureInspectionIssues);
        Enter(); ValueTask<PdfStructure?> pending;
        try { pending = ReadStructureCore(false, cancellationToken, diagnostics); }
        catch { Exit(); throw; }
        try
        {
            if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous structure inspection suspended.");
            var structure = pending.GetAwaiter().GetResult();
            return diagnostics.HasIssues
                ? new PdfStructureInspectionResult(null, diagnostics.FrozenIssues!, diagnostics.TotalIssueCount, diagnostics.IsTruncated)
                : new PdfStructureInspectionResult(structure, Array.Empty<PdfStructureInspectionIssue>());
        }
        catch (PdfException error) when (IsStructureRefusal(error))
        {
            return Refusal(error);
        }
        finally { Exit(); }
    }

    /// <summary>Asynchronously inspects admitted source structure without changing fail-closed acquisition.</summary>
    public async Task<PdfStructureInspectionResult> ValidateStructureAsync(CancellationToken cancellationToken = default)
    {
        var diagnostics = new PdfStructureInspectionAccumulator(budget.Limits.MaxStructureInspectionIssues);
        Enter();
        try
        {
            var structure = await ReadStructureCore(true, cancellationToken, diagnostics).ConfigureAwait(false);
            return diagnostics.HasIssues
                ? new PdfStructureInspectionResult(null, diagnostics.FrozenIssues!, diagnostics.TotalIssueCount, diagnostics.IsTruncated)
                : new PdfStructureInspectionResult(structure, Array.Empty<PdfStructureInspectionIssue>());
        }
        catch (PdfException error) when (IsStructureRefusal(error))
        {
            return Refusal(error);
        }
        finally { Exit(); }
    }

    private static bool IsStructureRefusal(PdfException error)
        => error.FeatureId == "PDF-055" && (error.Code is "MalformedInput" or "UnsupportedFeature");

    private static PdfStructureInspectionResult Refusal(PdfException error)
    {
        if (error.StructureInspectionFinding is { } finding)
        {
            string findingCode = finding.Code switch
            {
                PdfStructureInspectionFindingCode.UnassociatedPageMarkedContent => "UnassociatedPageMarkedContent",
                PdfStructureInspectionFindingCode.UnobservedPageMcr => "UnobservedPageMcr",
                PdfStructureInspectionFindingCode.PageParentTreeElementMismatch => "PageParentTreeElementMismatch",
                PdfStructureInspectionFindingCode.IdTreeElementMismatch => "IdTreeElementMismatch",
                PdfStructureInspectionFindingCode.MissingPageParentTreeEntry => "MissingPageParentTreeEntry",
                PdfStructureInspectionFindingCode.IdTreeKeyWithoutElementId => "IdTreeKeyWithoutElementId",
                PdfStructureInspectionFindingCode.OrphanPageParentTreeEntry => "OrphanPageParentTreeEntry",
                PdfStructureInspectionFindingCode.ObjrParentTreeElementMismatch => "ObjrParentTreeElementMismatch",
                PdfStructureInspectionFindingCode.MissingObjrParentTreeEntry => "MissingObjrParentTreeEntry",
                PdfStructureInspectionFindingCode.MissingIdTreeEntry => "MissingIdTreeEntry",
                PdfStructureInspectionFindingCode.IdTreeValueNotElement => "IdTreeValueNotElement",
                PdfStructureInspectionFindingCode.MissingStreamParentTreeEntry => "MissingStreamParentTreeEntry",
                PdfStructureInspectionFindingCode.OrphanStreamParentTreeEntry => "OrphanStreamParentTreeEntry",
                PdfStructureInspectionFindingCode.StreamParentTreeElementMismatch => "StreamParentTreeElementMismatch",
                PdfStructureInspectionFindingCode.MissingStreamParentTreeArray => "MissingStreamParentTreeArray",
                PdfStructureInspectionFindingCode.UnobservedStreamMcr => "UnobservedStreamMcr",
                PdfStructureInspectionFindingCode.UnassociatedStreamMarkedContent => "UnassociatedStreamMarkedContent",
                PdfStructureInspectionFindingCode.UnsupportedStructureRole => "UnsupportedStructureRole",
                PdfStructureInspectionFindingCode.ElementParentMismatch => "ElementParentMismatch",
                PdfStructureInspectionFindingCode.BrokenStructureChildReference => "BrokenStructureChildReference",
                PdfStructureInspectionFindingCode.RootStructureContentChild => "RootStructureContentChild",
                PdfStructureInspectionFindingCode.BrokenStructureParentBacklink => "BrokenStructureParentBacklink",
                PdfStructureInspectionFindingCode.RepeatedStructureElementReference => "RepeatedStructureElementReference",
                PdfStructureInspectionFindingCode.DuplicateStructureIdentifier => "DuplicateStructureIdentifier",
                PdfStructureInspectionFindingCode.ParentTreeNextKeyNotGreaterThanExistingKey => "ParentTreeNextKeyNotGreaterThanExistingKey",
                PdfStructureInspectionFindingCode.DuplicateObservedMarkedContentId => "DuplicateObservedMarkedContentId",
                PdfStructureInspectionFindingCode.DuplicateSameOwnerMcrAssociation => "DuplicateSameOwnerMcrAssociation",
                PdfStructureInspectionFindingCode.DuplicateMcrAssociationAcrossOwners => "DuplicateMcrAssociationAcrossOwners",
                PdfStructureInspectionFindingCode.InvalidStructureChildValue => "InvalidStructureChildValue",
                PdfStructureInspectionFindingCode.NullStructureChild => "NullStructureChild",
                PdfStructureInspectionFindingCode.UnsupportedStructureChildProfile => "UnsupportedStructureChildProfile",
                PdfStructureInspectionFindingCode.InvalidMarkedContentReference => "InvalidMarkedContentReference",
                PdfStructureInspectionFindingCode.InvalidParentTreeValue => "InvalidParentTreeValue",
                _ => throw new InvalidOperationException("Unknown internal structure-inspection finding.")
            };
            return SingleIssue(new PdfStructureInspectionIssue(
                findingCode, error.SourceOffset, finding.PageIndex, finding.MarkedContentId,
                finding.ExpectedElementIndex, finding.ActualElementIndex,
                finding.StructureParentElementIndex, finding.StructureChildIndex, finding.StreamIndex));
        }
        string code = error.Code == "MalformedInput" ? "MalformedStructure" : "UnsupportedStructureProfile";
        return SingleIssue(new PdfStructureInspectionIssue(code, error.SourceOffset));
    }

    private static PdfStructureInspectionResult SingleIssue(PdfStructureInspectionIssue issue)
        => new(null, Array.AsReadOnly(new[] { issue }), 1);
}
