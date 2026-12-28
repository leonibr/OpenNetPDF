namespace OpenNetPdf;

internal enum ShapingTrialFailure { None, MissingGlyph, RequiredFontSemantics }

internal enum PdfStructureInspectionFindingCode { UnassociatedPageMarkedContent, UnobservedPageMcr, PageParentTreeElementMismatch, IdTreeElementMismatch, MissingPageParentTreeEntry, IdTreeKeyWithoutElementId, OrphanPageParentTreeEntry, ObjrParentTreeElementMismatch, MissingObjrParentTreeEntry, MissingIdTreeEntry, IdTreeValueNotElement, MissingStreamParentTreeEntry, OrphanStreamParentTreeEntry, StreamParentTreeElementMismatch, MissingStreamParentTreeArray, UnobservedStreamMcr, UnassociatedStreamMarkedContent, UnsupportedStructureRole, ElementParentMismatch, BrokenStructureChildReference, RootStructureContentChild, BrokenStructureParentBacklink, RepeatedStructureElementReference, DuplicateStructureIdentifier, ParentTreeNextKeyNotGreaterThanExistingKey, DuplicateObservedMarkedContentId, DuplicateSameOwnerMcrAssociation, DuplicateMcrAssociationAcrossOwners, InvalidStructureChildValue, NullStructureChild, UnsupportedStructureChildProfile, InvalidMarkedContentReference, InvalidParentTreeValue }

internal readonly record struct PdfStructureInspectionFinding(
    PdfStructureInspectionFindingCode Code, int? PageIndex = null, int? MarkedContentId = null,
    int? ExpectedElementIndex = null, int? ActualElementIndex = null,
    int? StructureParentElementIndex = null, int? StructureChildIndex = null, int? StreamIndex = null);

public sealed class PdfException : Exception
{
    internal ShapingTrialFailure ShapingFailure { get; init; }
    internal PdfStructureInspectionFinding? StructureInspectionFinding { get; set; }
    /// <summary>Creates a resource-limit failure for an optional package operation.</summary>
    public static PdfException ResourceLimit(string operation, string limitName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(limitName);
        return new PdfException("ResourceLimitExceeded", operation, limitName, "PDF-080", includeContext: false);
    }
    /// <summary>Creates an unsupported-feature failure for an optional package operation.</summary>
    public static PdfException UnsupportedFeature(string operation, string featureId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(featureId);
        return new PdfException("UnsupportedFeature", operation, featureId: featureId, includeContext: false);
    }
    public string Code { get; }
    public string FeatureId { get; }
    public long? SourceOffset { get; }
    public string Operation { get; }
    public string? LimitName { get; }
    public PdfRecoveryFailureReason? RecoveryFailureReason { get; }

    internal PdfException InRecoveryOperation(string operation)
    {
        if (Operation == operation) return this;
        var replacement = new PdfException(Code, operation, LimitName, FeatureId, SourceOffset, RecoveryFailureReason)
        { ShapingFailure = ShapingFailure, StructureInspectionFinding = StructureInspectionFinding };
        if (Data.Contains("PdfLibrary.CleanupFailed")) replacement.Data["PdfLibrary.CleanupFailed"] = true;
        return replacement;
    }

    internal PdfException(string code, string operation, string? limitName = null,
        string featureId = "PDF-003", long? sourceOffset = null, PdfRecoveryFailureReason? recoveryFailureReason = null,
        bool includeContext = true)
        // Public factories accept caller-supplied labels. Keep those out of diagnostic text.
        : base(!includeContext ? $"PDF operation failed: {code}."
            : limitName is null ? $"{operation} failed ({featureId}): {code}."
            : $"{operation} failed ({featureId}): {code} ({limitName}).")
    {
        Code = code;
        Operation = operation;
        LimitName = limitName;
        FeatureId = featureId;
        SourceOffset = sourceOffset;
        RecoveryFailureReason = recoveryFailureReason;
    }
}
