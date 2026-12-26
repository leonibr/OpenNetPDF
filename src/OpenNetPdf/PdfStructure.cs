namespace OpenNetPdf;

/// <summary>Detached logical structure metadata; its presence is not a conformance result.</summary>
public sealed partial class PdfStructure
{
    public string? DocumentLanguage { get; }
    public PdfStructureMarkInfo? MarkInfo { get; }
    public IReadOnlyList<PdfStructureElementInfo> RootElements { get; }
    public IReadOnlyList<PdfStructureRoleMapping> RoleMap { get; }
    public IReadOnlyList<PdfStructureAttributeClassInfo>? ClassMap { get; }

    // Callers are internal planners that fund and transfer private owned arrays.
    // No array is shared with caller input or a mutable planning collection.
    internal PdfStructure(string? language, PdfStructureMarkInfo? markInfo,
        PdfStructureElementInfo[] roots, PdfStructureRoleMapping[] roles, PdfStructureAttributeClassInfo[]? classMap = null)
    {
        DocumentLanguage = language; MarkInfo = markInfo;
        RootElements = Array.AsReadOnly(roots); RoleMap = Array.AsReadOnly(roles); ClassMap = classMap is null ? null : Array.AsReadOnly(classMap);
    }
}

/// <summary>Stored flags; null records an absent entry rather than an inferred claim.</summary>
public sealed class PdfStructureMarkInfo
{
    public bool? Marked { get; }
    public bool? Suspects { get; }
    public bool? UserProperties { get; }
    internal PdfStructureMarkInfo(bool? marked, bool? suspects, bool? userProperties)
    { Marked = marked; Suspects = suspects; UserProperties = userProperties; }
}

public sealed class PdfStructureRoleMapping
{
    public string Role { get; }
    public string MappedRole { get; }
    internal PdfStructureRoleMapping(string role, string mappedRole)
    { Role = role; MappedRole = mappedRole; }
}

/// <summary>One ordered K item: an element, marked sequence or whole-object association.</summary>
public abstract class PdfStructureItem
{
    private protected PdfStructureItem() { }
}

public sealed class PdfStructureElementInfo : PdfStructureItem
{
    /// <summary>Identity within this snapshot, not a persistent PDF object number.</summary>
    public int Index { get; }
    public string Role { get; }
    public string ResolvedStandardRole { get; }
    /// <summary>Stored Pg page index, or null when absent; not an inherited default.</summary>
    public int? PageIndex { get; }
    public string? Title { get; }
    public string? Language { get; }
    public string? AlternateDescription { get; }
    public string? ActualText { get; }
    public string? ExpandedText { get; }
    public IReadOnlyList<byte>? ElementId { get; }
    public IReadOnlyList<PdfStructureItem> Children { get; }
    public long? Revision { get; }
    public long EffectiveRevision => Revision ?? 0;
    public PdfStructureAttributeAttachmentsInfo? Attributes { get; }
    public PdfStructureAttributeClassAttachmentsInfo? AttributeClasses { get; }
    public PdfStructureLayoutAttributesInfo EffectiveLayout { get; }
    public PdfStructureListAttributesInfo EffectiveList { get; }
    public PdfStructureTableAttributesInfo EffectiveTable { get; }
    public IReadOnlyList<PdfStructureAttributeResolutionInfo> AttributeResolutions { get; }
    public IReadOnlyList<int?>? HeaderElementIndices { get; }

    internal PdfStructureElementInfo(int index, string role, string resolvedRole,
        string? title, string? language, string? alternate, string? actualText,
        string? expandedText, byte[]? elementId, PdfStructureItem[] children, int? pageIndex = null,
        long? revision = null, PdfStructureAttributeAttachmentsInfo? attributes = null,
        PdfStructureAttributeClassAttachmentsInfo? attributeClasses = null, StructureAttributeResolvedInfo? effective = null,
        IReadOnlyList<int?>? headerElementIndices = null)
    {
        Index = index; Role = role; ResolvedStandardRole = resolvedRole;
        PageIndex = pageIndex;
        Title = title; Language = language; AlternateDescription = alternate;
        ActualText = actualText; ExpandedText = expandedText;
        ElementId = elementId is null ? null : Array.AsReadOnly(elementId);
        Children = Array.AsReadOnly(children);
        Revision = revision; Attributes = attributes; AttributeClasses = attributeClasses;
        // All production projection paths supply a funded effective view.
        if (effective is null) throw new InvalidOperationException("A structure snapshot requires a funded attribute view.");
        EffectiveLayout = effective.Layout; EffectiveList = effective.List; EffectiveTable = effective.Table;
        AttributeResolutions = Array.AsReadOnly(effective.Resolutions); HeaderElementIndices = headerElementIndices;
    }
}

public enum PdfStructureStreamScope { Page, FormXObject, AnnotationAppearance }
public enum PdfStructureAppearanceKind { Normal, Rollover, Down }

public sealed class PdfStructureMarkedContentInfo : PdfStructureItem
{
    public int PageIndex { get; }
    public int MarkedContentId { get; }
    public PdfStructureStreamScope Scope { get; }
    /// <summary>Snapshot-local non-page stream identity, or null for page contents.</summary>
    public int? StreamIndex { get; }
    public int? AnnotationIndex { get; }
    public PdfStructureAppearanceKind? AppearanceKind { get; }
    public IReadOnlyList<byte>? AppearanceStateName { get; }
    internal bool HasNativeStreamOwner { get; }
    internal PdfStructureMarkedContentInfo(int pageIndex, int markedContentId,
        PdfStructureStreamScope scope, int? streamIndex,int? annotationIndex=null,
        PdfStructureAppearanceKind? appearanceKind=null,byte[]? appearanceStateName=null,bool hasNativeStreamOwner=false)
    {
        PageIndex = pageIndex; MarkedContentId = markedContentId; Scope = scope; StreamIndex = streamIndex;
        AnnotationIndex=annotationIndex;AppearanceKind=appearanceKind;
        AppearanceStateName=appearanceStateName is null?null:System.Array.AsReadOnly(appearanceStateName);
        HasNativeStreamOwner=hasNativeStreamOwner;
    }
}

public enum PdfStructureObjectKind { Annotation, FormXObject, ImageXObject }

public sealed class PdfStructureObjectReferenceInfo : PdfStructureItem
{
    public int PageIndex { get; }
    public PdfStructureObjectKind Kind { get; }
    /// <summary>Index in the actual page Annots sequence when the object is an annotation.</summary>
    public int? AnnotationIndex { get; }
    /// <summary>Snapshot-local object identity; not an editing handle or PDF object number.</summary>
    public int ObjectIndex { get; }
    internal PdfStructureObjectReferenceInfo(int pageIndex, PdfStructureObjectKind kind,
        int? annotationIndex, int objectIndex)
    { PageIndex = pageIndex; Kind = kind; AnnotationIndex = annotationIndex; ObjectIndex = objectIndex; }
}
