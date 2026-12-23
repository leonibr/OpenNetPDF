namespace PdfLibrary;

/// <summary>Authors independent polylines with round caps and joins, without smoothing or recognition.</summary>
public sealed class PdfInkAnnotationDefinition : PdfMarkupAnnotationDefinition
{
    public IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> Strokes { get; }
    public PdfAnnotationBorder Border { get; init; } = new();

    public PdfInkAnnotationDefinition(PdfPageBox Rectangle, IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> Strokes) : base(Rectangle)
    { ArgumentNullException.ThrowIfNull(Strokes); this.Strokes = Strokes; }
}
