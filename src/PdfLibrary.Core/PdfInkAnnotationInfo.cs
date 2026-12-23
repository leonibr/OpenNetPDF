namespace PdfLibrary;

/// <summary>Detached native ink paths and markup metadata, independent of appearance programs.</summary>
public sealed class PdfInkAnnotationInfo : PdfAnnotationInfo
{
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public IReadOnlyList<IReadOnlyList<PdfAnnotationPoint>> Strokes { get; }
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? Intent { get; }

    // Each inner collection and its points are immutable and privately owned.
    internal PdfInkAnnotationInfo(PdfAnnotationCommonInfo common, string? author, string? subject,
        string? creationDate, string? richTextXml, string? defaultStyle, double? opacity,
        PdfAnnotationColor? color, IReadOnlyList<PdfAnnotationPoint>[] owned, int? popupIndex,
        int? replyToIndex, string? replyType, string? intent) : base(common)
    {
        Author = author; Subject = subject; CreationDate = creationDate; RichTextXml = richTextXml;
        DefaultStyle = defaultStyle; Opacity = opacity; Color = color; Strokes = Array.AsReadOnly(owned);
        PopupIndex = popupIndex; ReplyToIndex = replyToIndex; ReplyType = replyType; Intent = intent;
    }

    private PdfInkAnnotationInfo(PdfAnnotationCommonInfo common, PdfInkAnnotationInfo source, int? popupIndex, int? replyToIndex) : base(common)
    {
        Author = source.Author; Subject = source.Subject; CreationDate = source.CreationDate;
        RichTextXml = source.RichTextXml; DefaultStyle = source.DefaultStyle; Opacity = source.Opacity;
        Color = source.Color; Strokes = source.Strokes; PopupIndex = popupIndex;
        ReplyToIndex = replyToIndex; ReplyType = source.ReplyType; Intent = source.Intent;
    }

    internal PdfInkAnnotationInfo WithCommon(PdfAnnotationCommonInfo common) => new(common, this, PopupIndex, ReplyToIndex);
    internal PdfInkAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common, int? popupIndex, int? replyToIndex) => new(common, this, popupIndex, replyToIndex);
    internal PdfInkAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common, IReadOnlyList<PdfAnnotationPoint>[] owned)
        => new(common, Author, Subject, CreationDate, RichTextXml, DefaultStyle, Opacity, Color, owned,
            PopupIndex, ReplyToIndex, ReplyType, Intent);
}
