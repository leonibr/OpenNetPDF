namespace PdfLibrary;

public sealed class PdfStructureAttributeBindingInfo
{
    public PdfStructureAttributeObjectInfo AttributeObject { get; }
    public long? Revision { get; }
    public long EffectiveRevision => Revision ?? 0;
    internal PdfStructureAttributeBindingInfo(PdfStructureAttributeObjectInfo attributeObject, long? revision)
    { AttributeObject = attributeObject; Revision = revision; }
}
public sealed class PdfStructureAttributeAttachmentsInfo
{
    public bool IsArray { get; }
    public IReadOnlyList<PdfStructureAttributeBindingInfo> Entries { get; }
    internal PdfStructureAttributeAttachmentsInfo(bool isArray, PdfStructureAttributeBindingInfo[] entries)
    { IsArray = isArray; Entries = Array.AsReadOnly(entries); }
}
public sealed class PdfStructureAttributeClassInfo
{
    public string ClassName { get; }
    public bool IsArray { get; }
    public IReadOnlyList<PdfStructureAttributeObjectInfo> AttributeObjects { get; }
    internal PdfStructureAttributeClassInfo(string name, bool isArray, PdfStructureAttributeObjectInfo[] objects)
    { ClassName = name; IsArray = isArray; AttributeObjects = Array.AsReadOnly(objects); }
}
public sealed class PdfStructureAttributeClassBindingInfo
{
    public string ClassName => Class.ClassName;
    public PdfStructureAttributeClassInfo Class { get; }
    public long? Revision { get; }
    public long EffectiveRevision => Revision ?? 0;
    internal PdfStructureAttributeClassBindingInfo(PdfStructureAttributeClassInfo definition, long? revision)
    { Class = definition; Revision = revision; }
}
public sealed class PdfStructureAttributeClassAttachmentsInfo
{
    public bool IsArray { get; }
    public IReadOnlyList<PdfStructureAttributeClassBindingInfo> Entries { get; }
    internal PdfStructureAttributeClassAttachmentsInfo(bool isArray, PdfStructureAttributeClassBindingInfo[] entries)
    { IsArray = isArray; Entries = Array.AsReadOnly(entries); }
}

public enum PdfStructureAttributeOrigin { Direct, Class, Inherited, SpecificationDefault, ContentDependent, Unspecified }
public enum PdfStructureAttributeProperty
{
    Placement, WritingMode, BackgroundColor, BorderColor, BorderStyle, BorderThickness, Padding, Color,
    SpaceBefore, SpaceAfter, StartIndent, EndIndent, TextIndent, TextAlign, BBox, Width, Height,
    BlockAlign, InlineAlign, TBorderStyle, TPadding, BaselineShift, LineHeight, TextDecorationColor,
    TextDecorationThickness, TextDecorationType, RubyAlign, RubyPosition, GlyphOrientationVertical,
    ColumnCount, ColumnGap, ColumnWidths, ListNumbering, RowSpan, ColSpan, Headers, Scope, Summary
}
public sealed class PdfStructureAttributeOriginInfo
{
    public PdfStructureAttributeOrigin Kind { get; }
    public int? ElementIndex { get; }
    public int? AttributeObjectIndex { get; }
    public string? ClassName { get; }
    public bool? RevisionIsCurrent { get; }
    internal PdfStructureAttributeOriginInfo(PdfStructureAttributeOrigin kind, int? element, int? attributeObject, string? className, bool? current)
    { Kind = kind; ElementIndex = element; AttributeObjectIndex = attributeObject; ClassName = className; RevisionIsCurrent = current; }
}
public sealed class PdfStructureAttributeResolutionInfo
{
    public PdfStructureAttributeProperty Property { get; }
    public PdfStructureAttributeOwner Owner { get; }
    public IReadOnlyList<PdfStructureAttributeOriginInfo> Origins { get; }
    /// <summary>Null when existing admission facts do not establish the applicable content category.</summary>
    public bool? Applicable { get; }
    internal PdfStructureAttributeResolutionInfo(PdfStructureAttributeProperty property, PdfStructureAttributeOwner owner,
        PdfStructureAttributeOriginInfo[] origins, bool? applicable)
    { Property = property; Owner = owner; Origins = Array.AsReadOnly(origins); Applicable = applicable; }
}
