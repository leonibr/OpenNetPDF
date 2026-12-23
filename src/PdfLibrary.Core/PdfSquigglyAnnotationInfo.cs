namespace PdfLibrary;

/// <summary>Detached stored Squiggly metadata. Quad order is retained without inferring a baseline from native producer layouts.</summary>
public sealed class PdfSquigglyAnnotationInfo : PdfAnnotationInfo
{
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? Intent { get; }

    // The native reader/authoring candidate funds and transfers its private array.
    // No native StrokeWidth/amplitude/wavelength is invented: AP and distinct BS/Border facts remain authoritative.
    internal PdfSquigglyAnnotationInfo(PdfAnnotationCommonInfo common, string? author, string? subject,
        string? creationDate, string? richTextXml, string? defaultStyle, double? opacity,
        PdfAnnotationColor? color, PdfAnnotationQuad[] owned, int? popupIndex, int? replyToIndex,
        string? replyType, string? intent) : base(common)
    {
        Author = author; Subject = subject; CreationDate = creationDate; RichTextXml = richTextXml;
        DefaultStyle = defaultStyle; Opacity = opacity; Color = color; Quads = Array.AsReadOnly(owned);
        PopupIndex = popupIndex; ReplyToIndex = replyToIndex; ReplyType = replyType; Intent = intent;
    }

    private PdfSquigglyAnnotationInfo(PdfAnnotationCommonInfo common, PdfSquigglyAnnotationInfo source, int? popupIndex, int? replyToIndex) : base(common)
    {
        Author = source.Author; Subject = source.Subject; CreationDate = source.CreationDate;
        RichTextXml = source.RichTextXml; DefaultStyle = source.DefaultStyle; Opacity = source.Opacity;
        Color = source.Color; Quads = source.Quads; PopupIndex = popupIndex;
        ReplyToIndex = replyToIndex; ReplyType = source.ReplyType; Intent = source.Intent;
    }

    internal PdfSquigglyAnnotationInfo WithCommon(PdfAnnotationCommonInfo common) => new(common, this, PopupIndex, ReplyToIndex);
    internal PdfSquigglyAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common, int? popupIndex, int? replyToIndex) => new(common, this, popupIndex, replyToIndex);
    internal PdfSquigglyAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common, PdfAnnotationQuad[] owned) =>
        new(common, Author, Subject, CreationDate, RichTextXml, DefaultStyle, Opacity, Color, owned, PopupIndex, ReplyToIndex, ReplyType, Intent);
}
