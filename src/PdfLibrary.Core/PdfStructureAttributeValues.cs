namespace PdfLibrary;

public enum PdfStructureAttributeOwner { Layout, List, Table }
public enum PdfStructureAttributePlacement { Block, Inline, Before, Start, End }
public enum PdfStructureAttributeWritingMode { LrTb, RlTb, TbRl }
public enum PdfStructureAttributeBorderStyle { None, Hidden, Dotted, Dashed, Solid, Double, Groove, Ridge, Inset, Outset }
public enum PdfStructureAttributeTextAlign { Start, Center, End, Justify }
public enum PdfStructureAttributeBlockAlign { Before, Middle, After, Justify }
public enum PdfStructureAttributeInlineAlign { Start, Center, End }
public enum PdfStructureAttributeTextDecoration { None, Underline, Overline, LineThrough }
public enum PdfStructureAttributeRubyAlign { Start, Center, End, Justify, Distribute }
public enum PdfStructureAttributeRubyPosition { Before, After, Warichu, Inline }
public enum PdfStructureAttributeListNumbering { None, Disc, Circle, Square, Decimal, UpperRoman, LowerRoman, UpperAlpha, LowerAlpha }
public enum PdfStructureAttributeTableScope { Row, Column, Both }
public enum PdfStructureAttributeLineHeightKind { Number, Normal, Auto }

/// <summary>A stored RGB metadata assertion; it does not paint content.</summary>
public readonly record struct PdfStructureAttributeRgb(double Red, double Green, double Blue);
public readonly record struct PdfStructureAttributeRectangle(double Left, double Bottom, double Right, double Top);

/// <summary>One uniform value, or four before/after/start/end values. Null border edges mean no border.</summary>
public sealed class PdfStructureAttributeEdges<T> where T : struct
{
    public bool IsUniform { get; }
    public T? UniformValue { get; }
    public IReadOnlyList<T?>? Edges { get; }
    /// <summary>Computed-only unknown uniform value, distinct from a known absent edge.</summary>
    public bool IsUniformValueUnresolved { get; }
    /// <summary>Computed-only unknown edge mask; a false entry with a null value is a known absent edge.</summary>
    public IReadOnlyList<bool>? UnresolvedEdges { get; }
    internal PdfStructureAttributeEdges(T value) { IsUniform = true; UniformValue = value; }
    internal PdfStructureAttributeEdges(T? value, bool unresolved)
    {
        if (unresolved && value is not null) throw new InvalidOperationException("An unresolved edge cannot have a value.");
        IsUniform = true; UniformValue = value; IsUniformValueUnresolved = unresolved;
    }
    internal PdfStructureAttributeEdges(T?[] edges, bool[]? unresolved = null)
    {
        if (edges.Length != 4 || unresolved is not null && unresolved.Length != 4) throw new InvalidOperationException("Invalid computed edge shape.");
        for (int i = 0; i < 4; i++) if (unresolved?[i] == true && edges[i] is not null) throw new InvalidOperationException("An unresolved edge cannot have a value.");
        Edges = Array.AsReadOnly(edges); UnresolvedEdges = unresolved is null ? null : Array.AsReadOnly(unresolved);
    }
}

public sealed class PdfStructureAttributeDimension
{
    public double? Number { get; }
    public bool IsAuto => Number is null;
    internal PdfStructureAttributeDimension(double? number) { Number = number; }
}
public sealed class PdfStructureAttributeLineHeight
{
    public PdfStructureAttributeLineHeightKind Kind { get; }
    public double? Number { get; }
    internal PdfStructureAttributeLineHeight(PdfStructureAttributeLineHeightKind kind, double? number = null) { Kind = kind; Number = number; }
}
public sealed class PdfStructureAttributeOrientation
{
    public int? Angle { get; }
    public bool IsAuto => Angle is null;
    internal PdfStructureAttributeOrientation(int? angle) { Angle = angle; }
}
public sealed class PdfStructureAttributeNumericSequence
{
    public double? Number { get; }
    public IReadOnlyList<double>? Values { get; }
    public bool IsArray => Values is not null;
    internal PdfStructureAttributeNumericSequence(double number) { Number = number; }
    internal PdfStructureAttributeNumericSequence(double[] values) { Values = Array.AsReadOnly(values); }
}
