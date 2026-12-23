namespace PdfLibrary;

/// <summary>Detached stored ellipse metadata. Circle does not imply equal rectangle dimensions.</summary>
public sealed class PdfCircleAnnotationInfo : PdfAnnotationInfo
{
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public PdfAnnotationColor? InteriorColor { get; }
    public IReadOnlyList<double>? RectangleDifferences { get; }
    public bool HasBorderEffect { get; }
    public string? BorderEffectStyle { get; }
    public double? BorderEffectIntensity { get; }
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? Intent { get; }

    internal PdfCircleAnnotationInfo(PdfAnnotationCommonInfo common,string? author,string? subject,string? creationDate,
        string? richTextXml,string? defaultStyle,double? opacity,PdfAnnotationColor? color,PdfAnnotationColor? interiorColor,
        double[]? ownedDifferences,bool hasBorderEffect,string? borderEffectStyle,double? borderEffectIntensity,
        int? popupIndex,int? replyToIndex,string? replyType,string? intent) : base(common)
    {
        Author=author;Subject=subject;CreationDate=creationDate;RichTextXml=richTextXml;DefaultStyle=defaultStyle;Opacity=opacity;
        Color=color;InteriorColor=interiorColor;RectangleDifferences=ownedDifferences is null?null:Array.AsReadOnly(ownedDifferences);
        HasBorderEffect=hasBorderEffect;BorderEffectStyle=borderEffectStyle;BorderEffectIntensity=borderEffectIntensity;
        PopupIndex=popupIndex;ReplyToIndex=replyToIndex;ReplyType=replyType;Intent=intent;
    }
    private PdfCircleAnnotationInfo(PdfAnnotationCommonInfo common,PdfCircleAnnotationInfo source,int? popup,int? reply,IReadOnlyList<double>? differences) : base(common)
    {
        Author=source.Author;Subject=source.Subject;CreationDate=source.CreationDate;RichTextXml=source.RichTextXml;
        DefaultStyle=source.DefaultStyle;Opacity=source.Opacity;Color=source.Color;InteriorColor=source.InteriorColor;
        HasBorderEffect=source.HasBorderEffect;BorderEffectStyle=source.BorderEffectStyle;BorderEffectIntensity=source.BorderEffectIntensity;
        RectangleDifferences=differences;PopupIndex=popup;ReplyToIndex=reply;ReplyType=source.ReplyType;Intent=source.Intent;
    }
    internal PdfCircleAnnotationInfo WithCommon(PdfAnnotationCommonInfo common)=>new(common,this,PopupIndex,ReplyToIndex,RectangleDifferences);
    internal PdfCircleAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common,int? popup,int? reply)=>new(common,this,popup,reply,RectangleDifferences);
    internal PdfCircleAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common,double[]? ownedDifferences)=>
        new(common,this,PopupIndex,ReplyToIndex,ownedDifferences is null?null:Array.AsReadOnly(ownedDifferences));
}
