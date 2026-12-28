namespace OpenNetPdf;

/// <summary>A link annotation with explicit border artwork and interaction metadata.</summary>
/// <remarks>The supplied link initializes comment, Print and optional-content
/// metadata. Definition initializers can override those values. Its rectangle and
/// target remain the supplied link's values. The consuming operation validates and
/// snapshots inputs; constructing this value neither attaches nor follows a link.</remarks>
public sealed class PdfLinkAnnotationDefinition : PdfAnnotationDefinition
{
    public PdfLinkAnnotation Link { get; }
    public PdfAnnotationBorder Border { get; init; } = new(0);
    public PdfAnnotationColor? Color { get; init; }
    public PdfLinkHighlightMode HighlightMode { get; init; } = PdfLinkHighlightMode.None;
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; init; } = [];

    public PdfLinkAnnotationDefinition(PdfLinkAnnotation Link)
        : base(Link?.Rectangle ?? throw new ArgumentNullException(nameof(Link)))
    {
        this.Link = Link;
        Contents = Link.Contents;
        Flags = Link.Print ? PdfAnnotationFlags.Print : PdfAnnotationFlags.None;
        OptionalContentMembershipId = Link.OptionalContentMembershipId;
    }
}
