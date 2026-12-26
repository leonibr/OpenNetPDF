namespace OpenNetPdf.Layout;

public sealed class PdfFlowDocument
{
    public required IReadOnlyList<PdfFlowBlock> Blocks { get; init; }
    public required IReadOnlyList<PdfFlowFontBinding> Fonts { get; init; }
    public IReadOnlyList<PdfFlowComponent> Components { get; init; } = Array.Empty<PdfFlowComponent>();
    public IReadOnlyList<PdfFlowFootnote> Footnotes { get; init; } = Array.Empty<PdfFlowFootnote>();
}
public sealed class PdfFlowFontBinding
{
    public required string Key { get; init; }
    public required PdfFont Font { get; init; }
    public required PdfParagraphTextProfile Profile { get; init; }
    public IReadOnlyList<PdfFont> FallbackFonts { get; init; } = Array.Empty<PdfFont>();
}
public sealed class PdfFlowText
{
    public required IReadOnlyList<PdfFlowInline> Inlines { get; init; }
    public decimal FontSize { get; init; } = 12m;
    public decimal LineHeight { get; init; } = 16m;
    public decimal SpaceBefore { get; init; }
    public decimal SpaceAfter { get; init; }
    public PdfParagraphBaseDirection BaseDirection { get; init; } = PdfParagraphBaseDirection.LeftToRight;
    public bool StandardLigatures { get; init; } = true;
    public bool Kerning { get; init; } = true;
}
public abstract record PdfFlowInline { private protected PdfFlowInline() { } }
public sealed record PdfFlowLiteral(string Text, string FontKey) : PdfFlowInline;
public sealed record PdfFlowPageReference(string AnchorKey, string FontKey) : PdfFlowInline;
public sealed record PdfFlowFootnoteReference(string FootnoteKey, string FontKey) : PdfFlowInline;

public abstract record PdfFlowBlock { private protected PdfFlowBlock() { } }
public sealed record PdfFlowParagraph(PdfFlowText Content) : PdfFlowBlock;
public sealed record PdfFlowHeading(string AnchorKey, string Title, int Level,
    PdfFlowText Content) : PdfFlowBlock;
public sealed record PdfFlowAnchor(string Key) : PdfFlowBlock;
public sealed record PdfFlowPageBreak : PdfFlowBlock;
public sealed record PdfFlowImage(PdfImage Image, decimal Width, decimal Height,
    bool PreserveAspectRatio = true) : PdfFlowBlock;

public enum PdfFlowListMarker { Decimal = 0, LowerLatin = 1, UpperRoman = 2, Bullet = 3 }
public sealed record PdfFlowList : PdfFlowBlock
{
    public required IReadOnlyList<PdfFlowListItem> Items { get; init; }
    public required string MarkerFontKey { get; init; }
    public PdfFlowListMarker Marker { get; init; } = PdfFlowListMarker.Decimal;
    public int Start { get; init; } = 1;
    public string Bullet { get; init; } = "\u2022";
    public decimal MarkerFontSize { get; init; } = 12m;
    public decimal Indent { get; init; } = 24m;
    public decimal MarkerGap { get; init; } = 6m;
    public decimal SpaceBetweenItems { get; init; } = 4m;
}
public sealed record PdfFlowListItem(IReadOnlyList<PdfFlowBlock> Blocks);
public sealed record PdfFlowColumns : PdfFlowBlock
{
    public required IReadOnlyList<PdfFlowBlock> Blocks { get; init; }
    public int Count { get; init; } = 2;
    public decimal Gap { get; init; } = 18m;
}
public sealed record PdfFlowComponent(string Key, IReadOnlyList<PdfFlowBlock> Blocks);
public sealed record PdfFlowComponentUse(string ComponentKey, string InstanceKey) : PdfFlowBlock;
public sealed record PdfFlowTableOfContents : PdfFlowBlock
{
    public required string FontKey { get; init; }
    public decimal FontSize { get; init; } = 12m;
    public decimal LineHeight { get; init; } = 16m;
    public int MaximumLevel { get; init; } = 6;
    public decimal LevelIndent { get; init; } = 12m;
    public decimal LabelWidth { get; init; } = 48m;
    public decimal LabelGap { get; init; } = 12m;
}
public sealed record PdfFlowFootnote(string Key, PdfFlowText Content);
