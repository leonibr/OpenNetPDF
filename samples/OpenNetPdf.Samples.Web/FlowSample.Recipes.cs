using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web;

internal static partial class FlowSample
{
    private static PdfFlowText Text(params PdfFlowInline[] inlines) => new()
    { Inlines = inlines, FontSize = 12, LineHeight = 24, SpaceAfter = 6,
        BaseDirection = PdfParagraphBaseDirection.FirstStrong };
    private static PdfFlowParagraph Latin(string text) => new(Text(new PdfFlowLiteral(text, "latin")));
    private static PdfFlowParagraph Mixed() => new(Text(
        new PdfFlowLiteral("Flow: Latin and ", "latin"),
        new PdfFlowLiteral("\u0633\u0644\u0627\u0645 \u0661\u0662\u0663", "arabic"),
        new PdfFlowLiteral(" remain in logical order. Spaces are preserved.\r\nNext explicit line.", "latin")));
    private static PdfFlowParagraph Japanese() => new(Text(
        new PdfFlowLiteral("日本語「こんにちは」。カタカナ 123 日本語「こんにちは」。", "japanese")));
    private static PdfFlowHeading Heading(string key, string title, int level = 1) =>
        new(key, title, level, Text(new PdfFlowLiteral(title, "latin")));
    private const string Continuation = "Flow keeps literal spaces and complete shaped lines across pages and columns. " +
        "A list marker appears once with its first body line, while later lines retain the same indentation. ";

    private static PdfFlowList Numbered(PdfFlowListMarker marker, int start = 1) => new()
    {
        MarkerFontKey = "latin", Marker = marker, Start = start,
        Indent = marker == PdfFlowListMarker.UpperRoman ? 96 : 48,
        MarkerGap = 6, MarkerFontSize = 12, SpaceBetweenItems = 5,
        Items = new PdfFlowListItem[]
        {
            new(new PdfFlowBlock[] { Mixed(), Japanese(), Latin(Continuation + Continuation) }),
            new(new PdfFlowBlock[] { Latin(Continuation),
                new PdfFlowList { MarkerFontKey = "latin", Marker = PdfFlowListMarker.Bullet,
                    Indent = 24, Items = new PdfFlowListItem[] { new(new PdfFlowBlock[] { Japanese() }) } } })
        }
    };
    private static PdfFlowBlock[] Lists() =>
    [Heading("lists", "Flow lists"), Numbered(PdfFlowListMarker.Decimal, 9),
        Numbered(PdfFlowListMarker.LowerLatin, 26), Numbered(PdfFlowListMarker.UpperRoman, 3998)];
    private static PdfFlowBlock[] Columns(PdfImage image) =>
    [Heading("before-columns", "Flow before columns"), Mixed(),
        new PdfFlowColumns { Count = 2, Gap = 18, Blocks = new PdfFlowBlock[]
        {
            Heading("columns", "Flow columns"), Japanese(), Latin(Continuation + Continuation),
            new PdfFlowImage(image, 72, 48), Mixed(),
            Numbered(PdfFlowListMarker.Decimal, 7), Japanese(), Latin(Continuation)
        } }, Heading("after-columns", "Flow after columns"), Mixed()];
    private static PdfFlowComponent[] Components() =>
    [new("card", new PdfFlowBlock[]
    { Heading("entry", "Reusable Flow card", 2), Mixed(), Japanese() })];
    private static PdfFlowBlock[] ComponentUses() =>
    [Heading("components", "Flow components"), new PdfFlowComponentUse("card", "first"),
        new PdfFlowColumns { Blocks = new PdfFlowBlock[]
        { new PdfFlowComponentUse("card", "second"), new PdfFlowComponentUse("card", "third") } },
        new PdfFlowList { MarkerFontKey = "latin", Indent = 36,
            Items = new PdfFlowListItem[] { new(new PdfFlowBlock[]
            { new PdfFlowComponentUse("card", "in-list") }) } }];
    private static PdfFlowBlock[] Contents() =>
    [Heading("contents", "Flow contents"), new PdfFlowTableOfContents { FontKey = "latin", LineHeight = 24 },
        new PdfFlowParagraph(Text(new PdfFlowLiteral("Forward reference to section ", "latin"),
            new PdfFlowPageReference("/last", "latin"), new PdfFlowLiteral("; component page ", "latin"),
            new PdfFlowPageReference("/first/entry", "latin"))),
        new PdfFlowPageBreak(), new PdfFlowComponentUse("card", "first"),
        Heading("level-three", "Third heading level", 3), Mixed(),
        Heading("level-four", "Fourth heading level", 4), Japanese(),
        new PdfFlowPageBreak(), Heading("level-five", "Fifth heading level", 5),
        Mixed(), Heading("last", "Flow final section", 6),
        new PdfFlowParagraph(Text(new PdfFlowLiteral("Back to contents page ", "latin"),
            new PdfFlowPageReference("/contents", "latin")))];
    private static PdfFlowFootnote[] Notes(bool oversized = false) =>
    [new("first-note", Text(new PdfFlowLiteral(oversized
        ? string.Concat(Enumerable.Repeat(Continuation, 12))
        : "A complete note is placed with its first reference; later references reuse its number.", "latin"))),
        new("second-note", Text(new PdfFlowLiteral("A second note preserves the source ", "latin"),
            new PdfFlowLiteral("日本語", "japanese"), new PdfFlowLiteral(" exactly.", "latin")))];
    private static PdfFlowBlock[] Footnotes(bool oversized = false) =>
    [Heading("notes", "Flow footnotes"),
        new PdfFlowParagraph(Text(new PdfFlowLiteral("Flow first reference", "latin"),
            new PdfFlowFootnoteReference("first-note", "latin"),
            new PdfFlowLiteral(" stays with its complete note.", "latin"))),
        new PdfFlowColumns { Blocks = new PdfFlowBlock[]
        { Japanese(), Latin(Continuation + Continuation),
            new PdfFlowParagraph(Text(new PdfFlowLiteral("Flow note from a column", "latin"),
                new PdfFlowFootnoteReference("second-note", "latin"))), Mixed(),
            Latin(Continuation), Latin(Continuation) } },
        new PdfFlowParagraph(Text(new PdfFlowLiteral("Repeated first note", "latin"),
            new PdfFlowFootnoteReference("first-note", "latin")))];

    private static PdfFlowDocument Document(string preset, PdfFlowFontBinding[] fonts, PdfImage image)
    {
        PdfFlowBlock[] blocks;
        PdfFlowComponent[] components = [];
        PdfFlowFootnote[] notes = [];
        switch (preset)
        {
            case "lists": blocks = Lists(); break;
            case "columns": blocks = Columns(image); break;
            case "components": blocks = ComponentUses(); components = Components(); break;
            case "contents": case "relayout-limit":
                blocks = Contents(); components = Components(); break;
            case "footnotes": case "footnote-too-tall":
                blocks = Footnotes(); notes = Notes(preset == "footnote-too-tall"); break;
            case "missing-reference":
                blocks = [new PdfFlowParagraph(Text(new PdfFlowLiteral("Flow missing page ", "latin"),
                    new PdfFlowPageReference("/absent", "latin")))]; break;
            case "component-cycle":
                components = [new("cycle", new PdfFlowBlock[] { new PdfFlowComponentUse("cycle", "again") })];
                blocks = [new PdfFlowComponentUse("cycle", "root")]; break;
            case "attempt-quota": blocks = [Latin(Continuation + Continuation + Continuation), Mixed()]; break;
            case "diagnostics": case "combined":
                components = Components(); notes = Notes();
                blocks =
                [Heading("overview", "Flow combined document"), new PdfFlowTableOfContents { FontKey = "latin", LineHeight = 24 },
                    new PdfFlowParagraph(Text(new PdfFlowLiteral("Forward page ", "latin"),
                        new PdfFlowPageReference("/finish", "latin"))),
                    Numbered(PdfFlowListMarker.Decimal, 9),
                    new PdfFlowColumns { Blocks = new PdfFlowBlock[]
                    { new PdfFlowComponentUse("card", "card-one"), new PdfFlowImage(image, 64, 48),
                        new PdfFlowParagraph(Text(new PdfFlowLiteral("Flow coupled note", "latin"),
                            new PdfFlowFootnoteReference("first-note", "latin"))), Japanese() } },
                    Heading("finish", "Flow combined finish"),
                    new PdfFlowParagraph(Text(new PdfFlowLiteral("Back to page ", "latin"),
                        new PdfFlowPageReference("/overview", "latin"),
                        new PdfFlowLiteral(". Repeated note ", "latin"),
                        new PdfFlowFootnoteReference("first-note", "latin")))]; break;
            default: throw new ArgumentOutOfRangeException(nameof(preset));
        }
        return new() { Fonts = fonts, Blocks = blocks, Components = components, Footnotes = notes };
    }
}
