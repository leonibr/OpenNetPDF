namespace PdfLibrary;

/// <summary>Detached highlight metadata and raw stored quad order; native ordering is not normalized.</summary>
public sealed class PdfHighlightAnnotationInfo : PdfAnnotationInfo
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
    internal PdfHighlightAnnotationInfo(PdfAnnotationCommonInfo common,string? author,string? subject,string? creationDate,
        string? richTextXml,string? defaultStyle,double? opacity,PdfAnnotationColor? color,PdfAnnotationQuad[] ownedQuads,
        int? popupIndex,int? replyToIndex,string? replyType,string? intent=null) : base(common)
    {
        Author=author;Subject=subject;CreationDate=creationDate;RichTextXml=richTextXml;DefaultStyle=defaultStyle;Opacity=opacity;Color=color;
        Quads=Array.AsReadOnly(ownedQuads);PopupIndex=popupIndex;ReplyToIndex=replyToIndex;ReplyType=replyType;Intent=intent;
    }
    private PdfHighlightAnnotationInfo(PdfAnnotationCommonInfo common,PdfHighlightAnnotationInfo source,int? popupIndex,int? replyToIndex) : base(common)
    {
        Author=source.Author;Subject=source.Subject;CreationDate=source.CreationDate;RichTextXml=source.RichTextXml;DefaultStyle=source.DefaultStyle;
        Opacity=source.Opacity;Color=source.Color;Quads=source.Quads;PopupIndex=popupIndex;ReplyToIndex=replyToIndex;ReplyType=source.ReplyType;Intent=source.Intent;
    }
    internal PdfHighlightAnnotationInfo WithCommon(PdfAnnotationCommonInfo common)=>new(common,this,PopupIndex,ReplyToIndex);
    internal PdfHighlightAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common,int? popupIndex,int? replyToIndex)=>new(common,this,popupIndex,replyToIndex);
    internal PdfHighlightAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common,PdfAnnotationQuad[] ownedQuads)=>
        new(common,Author,Subject,CreationDate,RichTextXml,DefaultStyle,Opacity,Color,ownedQuads,PopupIndex,ReplyToIndex,ReplyType,Intent);
}
