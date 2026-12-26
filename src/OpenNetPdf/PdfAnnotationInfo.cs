namespace OpenNetPdf;

public sealed class PdfPageAnnotations
{
    public int PageIndex { get; }
    public IReadOnlyList<PdfAnnotationInfo> Items { get; }
    internal PdfPageAnnotations(int pageIndex, PdfAnnotationInfo[] owned)
    { PageIndex = pageIndex; Items = Array.AsReadOnly(owned); }
}

public sealed class PdfAnnotationAppearanceInfo
{
    public bool HasNormal { get; }
    public bool HasRollover { get; }
    public bool HasDown { get; }
    public bool NormalIsStateDictionary { get; }
    public string? AppearanceState { get; }
    public IReadOnlyList<string> NormalStates { get; }
    internal PdfAnnotationAppearanceInfo(bool hasNormal, bool hasRollover, bool hasDown,
        bool normalIsStateDictionary, string? appearanceState, string[] normalStates)
    {
        HasNormal = hasNormal; HasRollover = hasRollover; HasDown = hasDown;
        NormalIsStateDictionary = normalIsStateDictionary; AppearanceState = appearanceState;
        NormalStates = Array.AsReadOnly(normalStates);
    }
}

internal sealed record PdfAnnotationCommonInfo(int Index, PdfPageBox Rectangle, PdfAnnotationFlags Flags,
    string? Name, string? Contents, string? ModifiedDate, string? OptionalContentId, PdfAnnotationAppearanceInfo Appearance)
{
    internal PdfAnnotationBorder? BorderStyle { get; init; }
    internal PdfAnnotationLegacyBorderInfo? LegacyBorder { get; init; }
}

public abstract class PdfAnnotationInfo
{
    public int Index { get; }
    public PdfPageBox Rectangle { get; }
    public PdfAnnotationFlags Flags { get; }
    public string? Name { get; }
    public string? Contents { get; }
    public string? ModifiedDate { get; }
    public string? OptionalContentId { get; }
    public PdfAnnotationAppearanceInfo Appearance { get; }
    public PdfAnnotationBorder? BorderStyle { get; }
    public PdfAnnotationLegacyBorderInfo? LegacyBorder { get; }
    private protected PdfAnnotationInfo(PdfAnnotationCommonInfo common)
    {
        Index = common.Index; Rectangle = common.Rectangle; Flags = common.Flags; Name = common.Name;
        Contents = common.Contents; ModifiedDate = common.ModifiedDate; OptionalContentId = common.OptionalContentId;
        Appearance = common.Appearance; BorderStyle = common.BorderStyle; LegacyBorder = common.LegacyBorder;
    }
}

public sealed class PdfTextAnnotationInfo : PdfAnnotationInfo
{
    public string? Author { get; }
    public string? Subject { get; }
    public string? CreationDate { get; }
    public string? RichTextXml { get; }
    public string? DefaultStyle { get; }
    public double? Opacity { get; }
    public PdfAnnotationColor? Color { get; }
    public string? IconName { get; }
    public bool Open { get; }
    public int? PopupIndex { get; }
    public int? ReplyToIndex { get; }
    public string? ReplyType { get; }
    public string? State { get; }
    public string? StateModel { get; }
    public string? Intent { get; }
    internal PdfTextAnnotationInfo(PdfAnnotationCommonInfo common, string? author, string? subject, string? creationDate,
        string? richTextXml, string? defaultStyle, double? opacity, PdfAnnotationColor? color, string? iconName,
        bool open, int? popupIndex, int? replyToIndex, string? replyType, string? state, string? stateModel, string? intent = null) : base(common)
    {
        Author = author; Subject = subject; CreationDate = creationDate; RichTextXml = richTextXml; DefaultStyle = defaultStyle;
        Opacity = opacity; Color = color; IconName = iconName; Open = open; PopupIndex = popupIndex;
        ReplyToIndex = replyToIndex; ReplyType = replyType; State = state; StateModel = stateModel; Intent = intent;
    }
}

public sealed class PdfPopupAnnotationInfo : PdfAnnotationInfo
{
    public int ParentIndex { get; }
    public bool Open { get; }
    internal PdfPopupAnnotationInfo(PdfAnnotationCommonInfo common, int parentIndex, bool open) : base(common)
    { ParentIndex = parentIndex; Open = open; }
}

public sealed class PdfWidgetAnnotationInfo : PdfAnnotationInfo
{
    internal PdfWidgetAnnotationInfo(PdfAnnotationCommonInfo common) : base(common) { }
}

internal sealed class PdfRemovedAnnotationInfo(PdfAnnotationCommonInfo common) : PdfAnnotationInfo(common) { }

public sealed class PdfLinkAnnotationInfo : PdfAnnotationInfo
{
    public PdfLinkAnnotation Link { get; }
    public PdfAnnotationColor? Color { get; }
    public PdfAnnotationBorder? Border { get; }
    public PdfLinkHighlightMode? HighlightMode { get; }
    public IReadOnlyList<PdfAnnotationQuad> Quads { get; }
    internal PdfLinkAnnotationInfo(PdfAnnotationCommonInfo common, PdfLinkAnnotation link, PdfAnnotationColor? color,
        PdfAnnotationBorder? border, PdfLinkHighlightMode? highlightMode, PdfAnnotationQuad[] quads) : base(common)
    { Link = link; Color = color; Border = border; HighlightMode = highlightMode; Quads = Array.AsReadOnly(quads); }
    private PdfLinkAnnotationInfo(PdfAnnotationCommonInfo common, PdfLinkAnnotationInfo source) : base(common)
    { Link = source.Link; Color = source.Color; Border = source.Border; HighlightMode = source.HighlightMode; Quads = source.Quads; }
    internal PdfLinkAnnotationInfo WithCommon(PdfAnnotationCommonInfo common) => new(common, this);
}

internal static class AnnotationSnapshots
{
    internal static PdfAnnotationInfo WithCommon(PdfAnnotationInfo info, PdfAnnotationCommonInfo common) => info switch {
        PdfTextAnnotationInfo text => new PdfTextAnnotationInfo(common, text.Author, text.Subject, text.CreationDate,
            text.RichTextXml, text.DefaultStyle, text.Opacity, text.Color, text.IconName, text.Open, text.PopupIndex,
            text.ReplyToIndex, text.ReplyType, text.State, text.StateModel, text.Intent),
        PdfPopupAnnotationInfo popup => new PdfPopupAnnotationInfo(common, popup.ParentIndex, popup.Open),
        PdfHighlightAnnotationInfo highlight => highlight.WithCommon(common),
        PdfUnderlineAnnotationInfo line => line.WithCommon(common),
        PdfStrikeOutAnnotationInfo line => line.WithCommon(common),
        PdfSquigglyAnnotationInfo line => line.WithCommon(common),
        PdfInkAnnotationInfo ink => ink.WithCommon(common),
        PdfLineAnnotationInfo line => line.WithCommon(common),
        PdfSquareAnnotationInfo square => square.WithCommon(common),
        PdfCircleAnnotationInfo circle => circle.WithCommon(common),
        PdfPolygonAnnotationInfo polygon => polygon.WithCommon(common),
        PdfPolyLineAnnotationInfo polyline => polyline.WithCommon(common),
        PdfStampAnnotationInfo stamp => stamp.WithCommon(common),
        PdfWidgetAnnotationInfo => new PdfWidgetAnnotationInfo(common),
        PdfRemovedAnnotationInfo => new PdfRemovedAnnotationInfo(common),
        PdfLinkAnnotationInfo link => link.WithCommon(common),
        _ => throw new InvalidOperationException("Unknown owned annotation projection.")
    };
}
