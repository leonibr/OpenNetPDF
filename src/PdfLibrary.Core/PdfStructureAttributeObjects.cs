namespace PdfLibrary;

/// <summary>Closed immutable standard structure attributes; not a public COS object.</summary>
public abstract class PdfStructureAttributeObjectInfo
{
    /// <summary>Snapshot-local identity, or null for a computed effective view.</summary>
    public int? Index { get; }
    public PdfStructureAttributeOwner Owner { get; }
    private protected PdfStructureAttributeObjectInfo(int? index, PdfStructureAttributeOwner owner) { Index = index; Owner = owner; }
}

public sealed class PdfStructureLayoutAttributesInfo : PdfStructureAttributeObjectInfo
{
    internal PdfStructureLayoutAttributesInfo(int? index) : base(index, PdfStructureAttributeOwner.Layout) { }
    public PdfStructureAttributePlacement? Placement { get; internal init; }
    public PdfStructureAttributeWritingMode? WritingMode { get; internal init; }
    public PdfStructureAttributeRgb? BackgroundColor { get; internal init; }
    public PdfStructureAttributeEdges<PdfStructureAttributeRgb>? BorderColor { get; internal init; }
    public PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>? BorderStyle { get; internal init; }
    public PdfStructureAttributeEdges<double>? BorderThickness { get; internal init; }
    public PdfStructureAttributeEdges<double>? Padding { get; internal init; }
    public PdfStructureAttributeRgb? Color { get; internal init; }
    public double? SpaceBefore { get; internal init; }
    public double? SpaceAfter { get; internal init; }
    public double? StartIndent { get; internal init; }
    public double? EndIndent { get; internal init; }
    public double? TextIndent { get; internal init; }
    public PdfStructureAttributeTextAlign? TextAlign { get; internal init; }
    public PdfStructureAttributeRectangle? BBox { get; internal init; }
    public PdfStructureAttributeDimension? Width { get; internal init; }
    public PdfStructureAttributeDimension? Height { get; internal init; }
    public PdfStructureAttributeBlockAlign? BlockAlign { get; internal init; }
    public PdfStructureAttributeInlineAlign? InlineAlign { get; internal init; }
    public PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle>? TBorderStyle { get; internal init; }
    public PdfStructureAttributeEdges<double>? TPadding { get; internal init; }
    public double? BaselineShift { get; internal init; }
    public PdfStructureAttributeLineHeight? LineHeight { get; internal init; }
    public PdfStructureAttributeRgb? TextDecorationColor { get; internal init; }
    public double? TextDecorationThickness { get; internal init; }
    public PdfStructureAttributeTextDecoration? TextDecorationType { get; internal init; }
    public PdfStructureAttributeRubyAlign? RubyAlign { get; internal init; }
    public PdfStructureAttributeRubyPosition? RubyPosition { get; internal init; }
    public PdfStructureAttributeOrientation? GlyphOrientationVertical { get; internal init; }
    public long? ColumnCount { get; internal init; }
    public PdfStructureAttributeNumericSequence? ColumnGap { get; internal init; }
    public PdfStructureAttributeNumericSequence? ColumnWidths { get; internal init; }
}

public sealed class PdfStructureListAttributesInfo : PdfStructureAttributeObjectInfo
{
    public string? ListNumberingName { get; }
    public PdfStructureAttributeListNumbering? RecognizedListNumbering { get; }
    internal PdfStructureListAttributesInfo(int? index, string? name, PdfStructureAttributeListNumbering? recognized)
        : base(index, PdfStructureAttributeOwner.List) { ListNumberingName = name; RecognizedListNumbering = recognized; }
}

public sealed class PdfStructureTableAttributesInfo : PdfStructureAttributeObjectInfo
{
    public long? RowSpan { get; }
    public long? ColSpan { get; }
    public IReadOnlyList<IReadOnlyList<byte>>? Headers { get; }
    public PdfStructureAttributeTableScope? Scope { get; }
    public string? Summary { get; }
    internal PdfStructureTableAttributesInfo(int? index, long? rows, long? columns, IReadOnlyList<byte>[]? headers,
        PdfStructureAttributeTableScope? scope, string? summary) : base(index, PdfStructureAttributeOwner.Table)
    { RowSpan = rows; ColSpan = columns; Headers = headers is null ? null : Array.AsReadOnly(headers); Scope = scope; Summary = summary; }
}
