namespace OpenNetPdf;

/// <summary>Detached line endpoints and stored metadata. Absent leader/caption/ending facts remain absent.</summary>
public sealed class PdfLineAnnotationInfo : PdfAnnotationInfo
{
    public PdfAnnotationPoint Start { get; }
    public PdfAnnotationPoint End { get; }
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public PdfAnnotationColor? InteriorColor { get; }
    public string? StartEndingName { get; }
    public string? EndEndingName { get; }
    public PdfLineEndingStyle? StartEnding=>AnnotationLineEndingNames.Parse(StartEndingName);
    public PdfLineEndingStyle? EndEnding=>AnnotationLineEndingNames.Parse(EndEndingName);
    public double? LeaderLineLength { get; }
    public double? LeaderLineExtension { get; }
    public double? LeaderLineOffset { get; }
    public bool? Caption { get; }
    public string? CaptionPosition { get; }
    public PdfAnnotationPoint? CaptionOffset { get; }
    public IReadOnlyList<double>? RectangleDifferences { get; }
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? Intent { get; }

    internal PdfLineAnnotationInfo(PdfAnnotationCommonInfo common,PdfAnnotationPoint start,PdfAnnotationPoint end,
        string? author,string? subject,string? creationDate,string? richTextXml,string? defaultStyle,double? opacity,
        PdfAnnotationColor? color,PdfAnnotationColor? interiorColor,string? startEndingName,string? endEndingName,
        double? leaderLineLength,double? leaderLineExtension,double? leaderLineOffset,bool? caption,string? captionPosition,
        PdfAnnotationPoint? captionOffset,double[]? ownedRectangleDifferences,int? popupIndex,int? replyToIndex,string? replyType,string? intent) : base(common)
    {
        Start=start;End=end;Author=author;Subject=subject;CreationDate=creationDate;RichTextXml=richTextXml;
        DefaultStyle=defaultStyle;Opacity=opacity;Color=color;InteriorColor=interiorColor;
        StartEndingName=startEndingName;EndEndingName=endEndingName;LeaderLineLength=leaderLineLength;
        LeaderLineExtension=leaderLineExtension;LeaderLineOffset=leaderLineOffset;Caption=caption;
        CaptionPosition=captionPosition;CaptionOffset=captionOffset;
        RectangleDifferences=ownedRectangleDifferences is null?null:Array.AsReadOnly(ownedRectangleDifferences);
        PopupIndex=popupIndex;ReplyToIndex=replyToIndex;ReplyType=replyType;Intent=intent;
    }

    private PdfLineAnnotationInfo(PdfAnnotationCommonInfo common,PdfLineAnnotationInfo source,int? popup,int? reply,
        PdfAnnotationPoint start,PdfAnnotationPoint end,double? leaderLength,double? leaderExtension,double? leaderOffset,
        PdfAnnotationPoint? captionOffset,IReadOnlyList<double>? differences) : base(common)
    {
        Start=start;End=end;Author=source.Author;Subject=source.Subject;CreationDate=source.CreationDate;
        RichTextXml=source.RichTextXml;DefaultStyle=source.DefaultStyle;Opacity=source.Opacity;Color=source.Color;
        InteriorColor=source.InteriorColor;StartEndingName=source.StartEndingName;EndEndingName=source.EndEndingName;
        LeaderLineLength=leaderLength;LeaderLineExtension=leaderExtension;LeaderLineOffset=leaderOffset;
        Caption=source.Caption;CaptionPosition=source.CaptionPosition;CaptionOffset=captionOffset;
        RectangleDifferences=differences;PopupIndex=popup;ReplyToIndex=reply;ReplyType=source.ReplyType;Intent=source.Intent;
    }

    internal PdfLineAnnotationInfo WithCommon(PdfAnnotationCommonInfo common)=>WithRelationships(common,PopupIndex,ReplyToIndex);
    internal PdfLineAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common,int? popup,int? reply)=>
        new(common,this,popup,reply,Start,End,LeaderLineLength,LeaderLineExtension,LeaderLineOffset,CaptionOffset,RectangleDifferences);
    // All new geometric facts are already validated and owned by the staging operation.
    internal PdfLineAnnotationInfo WithGeometry(PdfAnnotationCommonInfo common,PdfAnnotationPoint start,PdfAnnotationPoint end,
        double? leaderLength,double? leaderExtension,double? leaderOffset,PdfAnnotationPoint? captionOffset,double[]? ownedDifferences)=>
        new(common,this,PopupIndex,ReplyToIndex,start,end,leaderLength,leaderExtension,leaderOffset,captionOffset,
            ownedDifferences is null?null:Array.AsReadOnly(ownedDifferences));
}
