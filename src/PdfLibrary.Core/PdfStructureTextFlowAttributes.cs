namespace PdfLibrary;

/// <summary>Caller-authored text-flow properties for a structure element's Layout attributes.</summary>
public sealed record PdfStructureTextFlowAttributes
{
    public PdfStructureAttributePlacement? Placement { get; init; }
    public PdfStructureAttributeWritingMode? WritingMode { get; init; }
    public double? SpaceBefore { get; init; }
    public double? SpaceAfter { get; init; }
    public double? StartIndent { get; init; }
    public double? EndIndent { get; init; }
    public double? TextIndent { get; init; }
    public PdfStructureAttributeTextAlign? TextAlign { get; init; }
    public PdfStructureAttributeBlockAlign? BlockAlign { get; init; }
    public PdfStructureAttributeInlineAlign? InlineAlign { get; init; }
    public PdfStructureAttributeLineHeightKind? LineHeightKind { get; init; }
    public double? LineHeightNumber { get; init; }
}
