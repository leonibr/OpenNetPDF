namespace OpenNetPdf;

/// <summary>Detached stored stamp facts. Native comments and names do not reconstruct its artwork.</summary>
public sealed class PdfStampAnnotationInfo : PdfAnnotationInfo
{
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public string? StampName { get; }
    public PdfStampName? RecognizedStampName=>AnnotationStampNames.Parse(StampName);
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? Intent { get; }
    internal PdfStampAnnotationInfo(PdfAnnotationCommonInfo common,string? author,string? subject,string? creationDate,
        string? richTextXml,string? defaultStyle,double? opacity,PdfAnnotationColor? color,string? stampName,
        int? popupIndex,int? replyToIndex,string? replyType,string? intent) : base(common)
    {
        Author=author;Subject=subject;CreationDate=creationDate;RichTextXml=richTextXml;DefaultStyle=defaultStyle;
        Opacity=opacity;Color=color;StampName=stampName;PopupIndex=popupIndex;ReplyToIndex=replyToIndex;ReplyType=replyType;Intent=intent;
    }
    private PdfStampAnnotationInfo(PdfAnnotationCommonInfo common,PdfStampAnnotationInfo source,int? popup,int? reply) : base(common)
    {
        Author=source.Author;Subject=source.Subject;CreationDate=source.CreationDate;RichTextXml=source.RichTextXml;
        DefaultStyle=source.DefaultStyle;Opacity=source.Opacity;Color=source.Color;StampName=source.StampName;
        PopupIndex=popup;ReplyToIndex=reply;ReplyType=source.ReplyType;Intent=source.Intent;
    }
    internal PdfStampAnnotationInfo WithCommon(PdfAnnotationCommonInfo common)=>new(common,this,PopupIndex,ReplyToIndex);
    internal PdfStampAnnotationInfo WithRelationships(PdfAnnotationCommonInfo common,int? popup,int? reply)=>new(common,this,popup,reply);
}
