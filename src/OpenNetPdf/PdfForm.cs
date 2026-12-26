namespace OpenNetPdf;

[Flags]
public enum PdfFormFieldFlags : uint
{
    None = 0, ReadOnly = 1, Required = 2, NoExport = 4,
    Multiline = 1u << 12, Password = 1u << 13, NoToggleToOff = 1u << 14,
    Radio = 1u << 15, Pushbutton = 1u << 16, Combo = 1u << 17, Edit = 1u << 18,
    Sort = 1u << 19, FileSelect = 1u << 20, MultiSelect = 1u << 21,
    DoNotSpellCheck = 1u << 22, DoNotScroll = 1u << 23, Comb = 1u << 24,
    RichText = 1u << 25, RadiosInUnison = 1u << 25, CommitOnSelectionChange = 1u << 26
}

[Flags]
public enum PdfFormWidgetFlags : uint
{
    None = 0, Invisible = 1, Hidden = 2, Print = 4, NoZoom = 8, NoRotate = 16,
    NoView = 32, ReadOnly = 64, Locked = 128, ToggleNoView = 256, LockedContents = 512
}

public enum PdfFormQuadding { Left = 0, Center = 1, Right = 2 }
public sealed record PdfFormChoiceOption(string ExportValue, string DisplayText);
public sealed record PdfFormRichText(string Xml, string DefaultStyle);

public sealed class PdfForm
{
    public IReadOnlyList<PdfFormFieldInfo> Fields { get; }
    public IReadOnlyList<PdfFormHierarchyNode> Hierarchy { get; }
    public bool NeedAppearances { get; }
    public uint SignatureFlags { get; }
    internal PdfForm(PdfFormFieldInfo[] fields, PdfFormHierarchyNode[] hierarchy, bool needAppearances, uint signatureFlags)
    { Fields = Array.AsReadOnly(fields); Hierarchy = Array.AsReadOnly(hierarchy); NeedAppearances = needAppearances; SignatureFlags = signatureFlags; }
}

public sealed class PdfFormHierarchyNode
{
    public int Index { get; }
    public int? ParentIndex { get; }
    public string? PartialName { get; }
    public string FullName { get; }
    public bool IsTerminal { get; }
    public IReadOnlyList<int> ChildIndexes { get; }
    internal PdfFormHierarchyNode(int index, int? parent, string? partial, string full, bool terminal, int[] children)
    { Index = index; ParentIndex = parent; PartialName = partial; FullName = full; IsTerminal = terminal; ChildIndexes = Array.AsReadOnly(children); }
}

public sealed class PdfFormWidgetInfo
{
    public int PageIndex { get; }
    public PdfPageBox Rectangle { get; }
    public PdfFormWidgetFlags Flags { get; }
    public int Rotation { get; }
    public string? AppearanceState { get; }
    public IReadOnlyList<string> NormalAppearanceStates { get; }
    public bool HasNormalAppearance { get; }
    public bool NormalAppearanceIsStateDictionary { get; }
    public string? Caption { get; }
    public string? RolloverCaption { get; }
    public string? DownCaption { get; }
    public string? OnStateName { get; }
    public string? ExportValue { get; }
    public string? OptionalContentId { get; }
    internal PdfFormWidgetInfo(int page, PdfPageBox rectangle, PdfFormWidgetFlags flags, int rotation,
        string? state, string[] states, bool appearance, bool map, string? caption, string? rollover,
        string? down, string? on, string? export, string? optional)
    { PageIndex = page; Rectangle = rectangle; Flags = flags; Rotation = rotation; AppearanceState = state;
      NormalAppearanceStates = Array.AsReadOnly(states); HasNormalAppearance = appearance; NormalAppearanceIsStateDictionary = map;
      Caption = caption; RolloverCaption = rollover; DownCaption = down; OnStateName = on; ExportValue = export; OptionalContentId = optional; }
}

public abstract class PdfFormFieldInfo
{
    public int HierarchyIndex { get; }
    public string FullName { get; }
    public string? AlternateName { get; }
    public string? MappingName { get; }
    public PdfFormFieldFlags Flags { get; }
    public IReadOnlyList<PdfFormWidgetInfo> Widgets { get; }
    private protected PdfFormFieldInfo(int index, string full, string? alternate, string? mapping, uint flags, PdfFormWidgetInfo[] widgets)
    { HierarchyIndex = index; FullName = full; AlternateName = alternate; MappingName = mapping; Flags = (PdfFormFieldFlags)flags; Widgets = Array.AsReadOnly(widgets); }
}

public sealed class PdfTextFieldInfo : PdfFormFieldInfo
{
    public string? Value { get; }
    public string? DefaultValue { get; }
    public bool ValueRedacted { get; }
    public bool DefaultValueRedacted { get; }
    public int? MaximumLength { get; }
    public PdfFormRichText? RichText { get; }
    public bool RichTextRedacted { get; }
    public IReadOnlyList<byte> DefaultAppearance { get; }
    public PdfFormQuadding Quadding { get; }
    internal PdfTextFieldInfo(int i, string n, string? a, string? m, uint f, PdfFormWidgetInfo[] w,
        string? v, string? d, int? length, PdfFormRichText? rich, byte[] da, PdfFormQuadding q, bool valueRedacted = false, bool defaultValueRedacted = false, bool richTextRedacted = false) : base(i,n,a,m,f,w)
    { ValueRedacted = valueRedacted || (f & (1u << 13)) != 0 && !string.IsNullOrEmpty(v); DefaultValueRedacted = defaultValueRedacted || (f & (1u << 13)) != 0 && !string.IsNullOrEmpty(d);
      Value = ValueRedacted ? null : v; DefaultValue = DefaultValueRedacted ? null : d; MaximumLength = length;
      bool password=(f & (1u << 13)) != 0;RichTextRedacted=password&&(richTextRedacted||rich is not null);RichText=password?null:rich;
      DefaultAppearance = Array.AsReadOnly(da); Quadding = q; }
}

public sealed class PdfCheckBoxFieldInfo : PdfFormFieldInfo
{
    public string? Value { get; }
    public string? DefaultValue { get; }
    internal PdfCheckBoxFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w,string? v,string? d) : base(i,n,a,m,f,w) { Value=v; DefaultValue=d; }
}
public sealed class PdfRadioFieldInfo : PdfFormFieldInfo
{
    public string? Value { get; }
    public string? DefaultValue { get; }
    internal PdfRadioFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w,string? v,string? d) : base(i,n,a,m,f,w) { Value=v; DefaultValue=d; }
}
public sealed class PdfPushButtonFieldInfo : PdfFormFieldInfo
{
    internal PdfPushButtonFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w) : base(i,n,a,m,f,w) { }
}
public sealed class PdfComboBoxFieldInfo : PdfFormFieldInfo
{
    public IReadOnlyList<PdfFormChoiceOption> Options { get; }
    public string? Value { get; }
    public string? DefaultValue { get; }
    public bool Editable { get; }
    public IReadOnlyList<byte> DefaultAppearance { get; }
    public PdfFormQuadding Quadding { get; }
    internal PdfComboBoxFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w,PdfFormChoiceOption[] options,string? v,string? d,byte[] da,PdfFormQuadding q) : base(i,n,a,m,f,w)
    { Options=Array.AsReadOnly(options); Value=v; DefaultValue=d; Editable=(f & (1u<<18))!=0; DefaultAppearance=Array.AsReadOnly(da); Quadding=q; }
}
public sealed class PdfListBoxFieldInfo : PdfFormFieldInfo
{
    public IReadOnlyList<PdfFormChoiceOption> Options { get; }
    public IReadOnlyList<string>? Value { get; }
    public IReadOnlyList<string>? DefaultValue { get; }
    public IReadOnlyList<int> SelectedIndexes { get; }
    public IReadOnlyList<int> DefaultSelectedIndexes { get; }
    public int TopIndex { get; }
    public bool MultiSelect { get; }
    public IReadOnlyList<byte> DefaultAppearance { get; }
    public PdfFormQuadding Quadding { get; }
    internal PdfListBoxFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w,PdfFormChoiceOption[] options,string[]? v,string[]? d,int[] selected,int[] defaults,int top,byte[] da,PdfFormQuadding q) : base(i,n,a,m,f,w)
    { Options=Array.AsReadOnly(options); Value=v is null?null:Array.AsReadOnly(v); DefaultValue=d is null?null:Array.AsReadOnly(d); SelectedIndexes=Array.AsReadOnly(selected); DefaultSelectedIndexes=Array.AsReadOnly(defaults); TopIndex=top; MultiSelect=(f & (1u<<21))!=0; DefaultAppearance=Array.AsReadOnly(da); Quadding=q; }
}
public sealed class PdfUnsignedSignatureFieldInfo : PdfFormFieldInfo
{
    internal PdfUnsignedSignatureFieldInfo(int i,string n,string? a,string? m,uint f,PdfFormWidgetInfo[] w) : base(i,n,a,m,f,w) { }
}
