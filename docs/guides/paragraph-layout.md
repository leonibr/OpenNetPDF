# Paragraph layout

Reference the optional
`OpenNetPdf.Layout` package (or the `OpenNetPdf.Layout` project) alongside Core; Core has no Layout dependency
or added package references. The shared demo is `/features/PDF-011`.

```csharp
using OpenNetPdf;
using OpenNetPdf.Layout;

var token = CancellationToken.None;
using var builder = PdfDocumentBuilder.Create();
using var fontInput = File.OpenRead("licensed-font.ttf");
var font = builder.EmbedTrueTypeFont(fontInput,
    new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Subset }, token);
var paragraphs = new[] { new PdfParagraph("First paragraph.\r\n\r\nSecond hard line.",
    new PdfParagraphStyle { Font = font, FontSize = 12, LineHeight = 18,
        SpaceBefore = 8, SpaceAfter = 6 }) };
using var plan = PdfParagraphLayout.Plan(builder, paragraphs, cancellationToken: token);
foreach (var line in plan.Lines)
    Console.WriteLine($"{line.PageIndex}: {line.Text} at {line.X}, {line.BaselineY}");
PdfParagraphLayout.Emit(plan, token);
await using var output = File.Create("paragraphs.pdf");
await builder.SaveAsync(output, cancellationToken: token);
```

The font must belong to the same live builder. Full and Subset use the same
serialized six-place width metrics. `MeasureText` is also public on Core and
does not add commands, font use or subset glyph selections. Ascent rounds upward
and descent downward for conservative typographic admission. There is no kerning
or glyph-outline containment guarantee; italic ink may overhang margins.

Plan snapshots finite input/style values, rejects unsupported glyphs, collapses
ASCII spaces within hard lines, trims edges and preserves CRLF/lone CR/LF breaks
and empty hard lines, including the final break. The normalized logical text is
separate from word-wrapped painted lines. Input ranges refer to the original
paragraph and may include removed spaces; they are not indexes into rendered
strings. Unsupported controls do not become replacements. Whole words wrap
greedily with exact equality fitting. Overwide words refuse with `WordTooWide`
and paragraph/input/word indexes. Invalid content area and oversized line use
`InvalidContentArea` and `LineTooTall`. No CSS, shaping, bidi, hyphenation,
justification, fallback, widow/orphan rules or tables are provided by I19.

Line boxes paginate as units. Before-spacing applies once and is suppressed at
fresh page top; if it and the first line do not fit the remainder, both move to a
fresh page without that spacing. After-spacing clamps at the content bottom and
cannot create an empty trailing page. Empty lines consume geometry without
DrawText. Reader extraction cannot reconstruct original whitespace or wrap
separators, nor certify reading order or typography.

The default options use Letter pages, 36-point margins, 1,048,576 input code units,
10,000 paragraphs, 100,000 lines, 1,000 pages, 200,000 layout attempts,
10,000,000 work, 64 MiB conservative accounted storage and a 30-second deadline.
Caps are positive; margins/spacing nonnegative; decimal inputs have at most six
fractional places. Page dimensions use Core's positive integral 1..14,400 profile.
Resource failures are `PdfException`, ResourceLimitExceeded/PDF-080, exact limit
name and PlanParagraphs or EmitParagraphs. Core failures retain their own context.
Storage accounting conservatively charges cumulative allocations (including
temporary copies and measurement results); it is not a physical peak-memory
measurement and does not include caller/Core/font storage. Work is cancellable
and bounded; Plan and Emit are CPU operations, not fake asynchronous APIs.

Dispose the plan to drop its retained strings, font and builder references. A
previously obtained line value remains caller-owned. Plan does not dispose fonts
or builder. Serialize builder use/disposal during emission. Emission is atomic
only per public Core operation: a later failure leaves earlier pages/commands.
Repeated emission intentionally appends again. Use a fresh unpublished builder
when the entire PDF must be published only after successful emission and saving.

The shared web page includes short, wrapped, multipage, CRLF/empty-hard-line,
empty-paragraph and typed overwide refusal presets, Full/Subset downloads,
bounded plan JSON and an exact MaxLines safe422 example. The fixed licensed
ABeeZee font is the existing embedded resource. No output is rendered or checked
on requests; request cancellation propagates through actual SaveAsync.

Authorized build/public-API test results are in the R1 ledger.
Remaining checks include exhaustive correctness/edge/security tests, independent width and
pagination examples, output parsing/rendering, Full/Subset equivalence, ownership
and cancellation checks, allocation/peak-memory benchmarks, fuzzing and the
scheduled unified cumulative review. No new render or benchmark run is claimed.
