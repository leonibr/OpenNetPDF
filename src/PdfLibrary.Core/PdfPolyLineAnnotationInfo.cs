namespace PdfLibrary;

/// <summary>Detached ordered stored vertices and appearance-independent markup facts.</summary>
public sealed class PdfPolyLineAnnotationInfo : PdfAnnotationInfo
{
    public IReadOnlyList<PdfAnnotationPoint> Vertices {get;}
    public string? Author {get;}
    public string? Subject {get;}
    public string? CreationDate {get;}
    public string? RichTextXml {get;}
    public string? DefaultStyle {get;}
    public double? Opacity {get;}
    public PdfAnnotationColor? Color {get;}
    public PdfAnnotationColor? InteriorColor {get;}
    public string? StartEndingName {get;}
    public string? EndEndingName {get;}
    public PdfLineEndingStyle? StartEnding=>AnnotationLineEndingNames.Parse(StartEndingName);
    public PdfLineEndingStyle? EndEnding=>AnnotationLineEndingNames.Parse(EndEndingName);
    public bool HasBorderEffect {get;}
    public string? BorderEffectStyle {get;}
    public double? BorderEffectIntensity {get;}
    public int? PopupIndex {get;}
    public int? ReplyToIndex {get;}
    public string? ReplyType {get;}
    public string? Intent {get;}
    internal PdfPolyLineAnnotationInfo(PdfAnnotationCommonInfo common,IReadOnlyList<PdfAnnotationPoint> vertices,
        string? author,string? subject,string? created,string? rich,string? style,double? opacity,PdfAnnotationColor? color,
        PdfAnnotationColor? interior,string? startEnding,string? endEnding,bool hasEffect,string? effectStyle,double? effectIntensity,
        int? popup,int? reply,string? replyType,string? intent):base(common)
    {Vertices=vertices;Author=author;Subject=subject;CreationDate=created;RichTextXml=rich;DefaultStyle=style;Opacity=opacity;Color=color;InteriorColor=interior;
      StartEndingName=startEnding;EndEndingName=endEnding;HasBorderEffect=hasEffect;BorderEffectStyle=effectStyle;BorderEffectIntensity=effectIntensity;
      PopupIndex=popup;ReplyToIndex=reply;ReplyType=replyType;Intent=intent;}
    internal PdfPolyLineAnnotationInfo WithCommon(PdfAnnotationCommonInfo common)=>WithRelationships(common,PopupIndex,ReplyToIndex);
    internal PdfPolyLineAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common,int? popup,int? reply)=>
        new(common,Vertices,Author,Subject,CreationDate,RichTextXml,DefaultStyle,Opacity,Color,InteriorColor,StartEndingName,EndEndingName,HasBorderEffect,BorderEffectStyle,BorderEffectIntensity,popup,reply,ReplyType,Intent);
    internal PdfPolyLineAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common,IReadOnlyList<PdfAnnotationPoint> vertices)=>
        new(common,vertices,Author,Subject,CreationDate,RichTextXml,DefaultStyle,Opacity,Color,InteriorColor,StartEndingName,EndEndingName,HasBorderEffect,BorderEffectStyle,BorderEffectIntensity,PopupIndex,ReplyToIndex,ReplyType,Intent);
}
