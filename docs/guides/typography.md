# Mixed bidi and named horizontal CJK

Seat: Implementer. I29-01 through I29-04 consumer sources are authored against the
operative dispatch.
**I29-01 through I29-04 implemented — verification deferred.** Paragraph shaping,
measurement/drawing, generic Unicode registration/subsetting and logical PDF
save/read/search/import consumers are integrated. This does not establish runtime
correctness or acceptance. No tests, builds, output checks, rendering or measurements ran.

The shared Web route is `/Typography`. Fixed presets are `mixed-bidi`, `mixed-rtl`,
`mixed-controls`, `controls-only`, `japanese`, `chinese`, `korean`, `unsupported`
and `glyph-quota`. Controls-only input retains its original logical string with
zero painted glyphs and no invented font resource through the same lifecycle.
Choose awaited or synchronous JSON/PDF links. Every recipe explicitly registers
Subset; the route has no Full retry, arbitrary text/font input, uploads, font search,
runtime downloads or native rendering. Separate fallback, stamp and line-break
sections below extend the same page beyond these original four outcomes.

The complete bounded lifecycle implementation is in
`samples/OpenNetPdf.Samples.Web/TypographySample.cs`; its Bidi/Japanese/Chinese/Korean partials
define the four fixed consumers. The page displays escaped logical strings and the
JSON reports selected font labels, glyph IDs, source spans, levels, line/run metrics,
visual run indices, measurement and escaped logical extraction/search summaries
for every page, including both destination copies after source disposal.
Byte levels become numeric JSON arrays rather than base64. Font handles and raw
control-bearing text records are never serialized. Visual inspection lists logical
slices in actual run placement order; it is not a string rendering oracle.

## Public consumer recipe

The following uses caller-supplied licensed fixed font streams and destination
streams; keep each stream live across its associated read/save. The original font
streams may close after registration returns: the builder owns independent programs.
Use the Web source's finite options when adapting the full lifecycle to a request.
Eligible existing `EmbedTrueTypeFont` handles can also participate: paragraph shaping
admits their Unicode capabilities temporarily under the same operation budgets,
without changing their ordinary ASCII metrics. The explicit OpenType registration
path used here retains Unicode admission facts with the owned font.

```csharp
// Actual async font reads; use EmbedOpenTypeFont for the synchronous recipe.
var latin = await builder.EmbedOpenTypeFontAsync(latinSource,
    new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset }, token);
var arabic = await builder.EmbedOpenTypeFontAsync(arabicSource,
    new PdfFontOptions { LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset }, token);
const string logical = "Invoice: \u2067سلام ١٢٣\u2069.";
var page = builder.AddPage(new PdfPageSize(612, 792));
using (var paragraph = builder.ShapeParagraph(logical,
[
    new() { Utf16Start = 0, Utf16Length = 10, Font = latin,
        Profile = PdfParagraphTextProfile.Latin },
    new() { Utf16Start = 10, Utf16Length = 8, Font = arabic,
        Profile = PdfParagraphTextProfile.Arabic },
    new() { Utf16Start = 18, Utf16Length = 2, Font = latin,
        Profile = PdfParagraphTextProfile.Latin }
], new PdfParagraphShapingOptions
{
    BaseDirection = PdfParagraphBaseDirection.FirstStrong,
    LineEnds = [logical.Length],
    MaxFontSpans = 16, MaxLines = 8, MaxRuns = 64, MaxFontTrials = 128,
    MaxOutputGlyphs = 512, MaxWork = 10_000_000,
    MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
}, token))
{
    var glyphs = paragraph.Glyphs.ToArray();
    var runs = paragraph.Runs.ToArray();
    var lines = paragraph.Lines.ToArray();
    var sourceIndices = paragraph.ScalarUtf16Starts.ToArray();
    var levels = paragraph.ResolvedLevels.ToArray();
    var visualIndices = paragraph.VisualRunIndices.ToArray();
    var measured = builder.MeasureShapedParagraph(paragraph, 20, 36, token);
    page.DrawShapedParagraph(paragraph, 40, 700, 20, 36, token);
    page.DrawShapedParagraph(paragraph, 40, 500, 20, 36, token);
} // Dispose before either Save. The two committed commands retain their snapshots.

await builder.SaveAsync(firstOutput, saveOptions, token);
await builder.SaveAsync(repeatedOutput, saveOptions, token);
firstOutput.Position = 0;
var source = await PdfDocument.OpenAsync(firstOutput, openOptions, token);
try
{
    var extracted = await source.GetPageTextAsync(0, extractionOptions, token);
    var matches = extracted.FindText(logical, searchOptions, token);
    await destination.ImportPagesAsync(source, [0, 0], importOptions, token);
}
finally { await source.DisposeAsync(); }
// Source reader is closed before destination Save. Imported resources are independent.
await destination.SaveAsync(importedOutput, saveOptions, token);
importedOutput.Position = 0;
await using var reopened = await PdfDocument.OpenAsync(importedOutput, openOptions, token);
var recovered = await reopened.GetPageTextAsync(0, extractionOptions, token);
var recoveredMatches = recovered.FindText(logical, searchOptions, token);
```

CPU shaping/measurement/drawing/search use synchronous public methods; there is no
Task.Run or pretend shaping async. The complete Web implementation selects actual
async registration, save, open, extraction, import and reader cleanup, or their
synchronous equivalents. It saves twice, reports both byte counts, and does not
assert byte equality or recovered-text correctness without deferred verification.

## Four fixed outcomes

Mixed bidi uses existing I28 `sample-i28-amserif.ttf` and
`sample-i28-amiri.ttf`, with contiguous explicit Latin and Arabic font/profile spans.
It never shapes visually reversed input. The mixed input includes bracketed European
digits, Arabic-Indic digits, isolates, two explicit lines and an indivisible CRLF.
`mixed-rtl` explicitly selects the RTL base; normal mixed uses FirstStrong.
`mixed-controls` includes an RTL override and nested directional isolates. The
complete Unicode17 P1–L4/mirroring/overflow/unmatched-control algorithm remains a
Core obligation, not a claim proved by these selected presets.

Japanese uses AMJapanese Regular, derived from M PLUS1p Regular 1.062, and
`PdfParagraphTextProfile.Japanese`. Its fixed string is
`日本語「こんにちは」。カタカナ 123`.
Simplified Chinese uses AMChinese Regular, derived from LXGW WenKai GB Lite Regular
1.530, and `ChineseSimplified`, with `简体中文「你好，世界！」123`.
Korean uses AMKorean Regular, derived from NanumGothic Regular 3.020, and `Korean`,
with `한국어「안녕하세요」。漢字 123`.

For each CJK recipe, register its own fixed font with explicit Subset and supply one
span over the entire string; do not guess a font by script, locale or filename:

```csharp
var font = await builder.EmbedOpenTypeFontAsync(source,
    new PdfFontOptions
    {
        LeaveOpen = true, EmbeddingMode = PdfFontEmbeddingMode.Subset,
        MaxInputBytes = 4_194_304, MaxSubsetBytes = 4_194_304,
        MaxTables = 64, MaxGlyphs = 32_768
    }, token);
const string logical = "日本語「こんにちは」。カタカナ 123";
using var paragraph = builder.ShapeParagraph(logical,
    [new() { Utf16Start = 0, Utf16Length = logical.Length, Font = font,
        Profile = PdfParagraphTextProfile.Japanese }],
    new PdfParagraphShapingOptions { LineEnds = [logical.Length] }, token);
```

For Chinese specifically, set both font MaxInputBytes and MaxSubsetBytes to
33,554,432; create its builder with MaxWorkPerOperation 250,000,000 and
MaxLifetimeWork 1,000,000,000. These explicit recipe ceilings permit actual source
inspection/reuse work; they are not measured costs or automatic library defaults.
Japanese/Korean retain the ordinary 4 MiB registration ceiling. Reuse the full
measure/draw/dispose/save/open/extract/search/import/source-close/save/reopen sequence
for every profile, as the Web implementation does.

All result glyph/run/line metrics use normalized 1000-em units, independent of the
font's original units/em. Measurement returns PDF points. Glyph X/Y are final origins
relative to their line's left baseline, Y upwards; baseline i is
`(x, y - i * lineHeight)`. The sample uses size 20 and lineHeight 36. Right alignment
is explicit `rightEdge - measurement.Width`. Metrics are not ink bounds. Scalar
levels are I1/I2 before line L1 (255 for removed controls); run/glyph levels reflect
line L1. All source indices refer to original, unnormalized UTF-16.

Immutable result views remain builder-bound even if retrieved before disposal.
Copy needed values while live; Font references still belong to their builder.
Caller result disposal cannot invalidate successfully committed drawing commands.
ActualText preserves each entire nonempty logical input once per draw, including
controls and hard separators; truthful ToUnicode and conservative many-to-many
search geometry remain part of the Core/read/import contract.

## Bounds, refusals and remaining dependencies

The request has RequestAborted plus a linked 180-second overall cancellation ceiling,
30-second operation deadlines, no-store and nosniff. Builders/readers cap pages at
8, fonts at 4, text at 256 UTF-16 units per operation, lifetime text at 8192,
paragraph glyphs at 512, lines at 8, runs at 64 and trials at 128. Paragraph storage
is 16 MiB under a 128 MiB owner cap. Three fixed-capacity 1 MiB output slabs and one
detached output occupy at most 4 MiB of sample output arrays at once, in addition to
owner/font/parser buffers. Source programs, output, content, object graphs, lookup
work, lifetime work and failed-attempt overlap remain independently bounded by the
actual library options/contracts. These are logical reservations, not process peaks.

Outputs are capped at 1 MiB. Source-program and MaxSubsetBytes limits are separate
from output size. If real generic subsetting cannot fit the fixed recipe under the
output ceiling, refuse; do not silently switch to Full, replace a font or raise caps.
`unsupported` catches only PDF-013/ShapeParagraph/UnsupportedFeature. `glyph-quota`
catches only PDF-013/ShapeParagraph/ResourceLimitExceeded/MaxOutputGlyphs. Those
exact refusals use HTTP 422 with escaped bounded fields; every unexpected fault
propagates. A pending registration/subset implementation failure is not converted
into a successful-looking demonstration or a generic anticipated 422.

Actual Core dependencies include integrated I28 Latin/Arabic shaping, Unicode17
bidi/grapheme/script data and complete paragraph placement; generic Unicode static
glyf subsetting preserving GIDs and complete composite closure; Unicode name/cmap4/12;
OS/2 v1/v2/v3/v4/v5 handling; bounded unselected cmap14/Mac cmap6/static vhea/vmtx;
and full logical ActualText read/search/import preservation. Font metadata inspection
does not establish admission. No fixture-name allowlist or weakened production font
validation is permitted. See the [fixture README](../../samples/OpenNetPdf.Samples.Web/Fixtures/I29/README.md)
for exact sources, full notices, reserved names, structured identity changes and the
fixture-only exact empty-DSIG removal.

Named profiles admit actual mapped horizontal repertoire, not all regional CJK.
Modern conjoining jamo, UVS, vertical/ruby text, traditional/Hong-Kong typography,
other scripts, automatic normalization, font fallback, paragraph stamps, wrapping
and pagination remain outside these four consumer sources. Combining Japanese marks
require actual ccmp/attachment support rather than spacing-mark approximation.
Explicit line endpoints must preserve graphemes, clusters and connecting Arabic
contexts and include all mandatory separator ends. No UAX14 opportunities are
implemented by these original four recipes. The separate I29-05/06/07 sections below
are integrated in batch04, with verification deferred.

## Ordered fallback demo integration — I29-05

**Implemented — verification deferred.** Core source, demo source and shared routing
are integrated. `/Typography?handler=Fallback&preset=fallback-arabic`
selects the fixed Arabic secondary-hit recipe. Other fixed presets are
`fallback-order`, `fallback-japanese`, `fallback-chinese`, `fallback-korean`,
`fallback-all-miss` and `fallback-context`; `asynchronous=false` selects actual
synchronous I/O and `download=true` returns the resulting PDF when successful.

`TypographySample.Fallback.cs` supplies ordered candidate lists, snapshots of actual
selected handles/indices/reasons/metrics and the complete repeated-draw/save/read/
search/import/source-close/reopen lifecycle. Candidate order uses distinct handles
even when programs match. Complementary Amiri cmap derivatives demonstrate that
collective scalar coverage cannot split one base/mark context across fonts. Their
full OFL, modification note and authoring script live in
`samples/OpenNetPdf.Samples.Web/Fixtures/I29/Fallback`; both assets are embedded by name.
Source generation is not evidence of production font admission. The two negative
presets accept only the expected PDF-013 ShapeParagraph UnsupportedFeature error;
unexpected success or other failures propagate. Existing bounds and explicit
Subset policy apply, including the larger Chinese limits.

Supply explicit same-builder candidate handles; no font search occurs:

```csharp
using var paragraph = builder.ShapeParagraph(logical,
[
    new() { Utf16Start = 0, Utf16Length = logical.Length, Font = primary,
        FallbackFonts = new[] { secondary }, Profile = PdfParagraphTextProfile.Arabic }
], shapingOptions, token);
// Runs identify the actual candidate; metrics also come from that selected font.
var selection = paragraph.Runs.Select(run => new
    { run.FontCandidateIndex, run.SelectionReason }).ToArray();
```

## Paragraph stamps and line-break opportunities — verification deferred

The new `TypographySample.Stamps.cs` and `.LineBreaks.cs` consumers and their shared
handlers/sections are integrated. I29-07's public Core adapter and private Unicode17
engine are integrated. I29-06 multi-font stamp snapshots and save/CID/subset/async/
removal consumers are also integrated. Both are **implemented — verification deferred**.
No executable checks ran.

`/Typography?handler=ParagraphStamps` imports two pages, closes the source, applies
scale/crop/viewer rotation, and uses one destination-owned mixed paragraph with
ordered fallback for overlay/underlay/rotated stamps. A temporary stamped page is
removed before the same result is reused. Result disposal precedes repeated saves,
extraction and a typed rotation/Info incremental revision. All reopened pages are
reported. The retained original source byte array adds at most 1 MiB to the common
sample output-buffer ceiling; this is logical accounting, not a memory measurement.

`/Typography?handler=LineBreaks&preset=line-break-mixed` displays every Unicode17
UAX14 default opportunity as a UTF-16 offset and mandatory flag. Other fixed presets
are `line-break-japanese` and `line-break-crlf`. Explicit fixed legal endpoints are
supplied to ShapeParagraph; the caller then measures/draws/disposes/saves/reads/
imports/closes/reopens. CRLF cannot be divided and mandatory ends remain present.
The API provides candidates, not automatic wrapping, locale dictionary handling,
hyphen insertion or permission to cut a shaped cluster/joining context. Both
handlers support `asynchronous=false` and `download=true` under existing bounds.

```csharp
var opportunities = builder.GetParagraphLineBreaks(logical, token);
// Choose complete legal endpoints; ShapeParagraph still checks cluster/context limits.
using var paragraph = builder.ShapeParagraph(logical, spans,
    new PdfParagraphShapingOptions { LineEnds = chosenEnds }, token);
builder.AddShapedParagraphStamp(0, paragraph, 28,
    new PdfTextStampOptions { X = 20, Y = 300, FontSize = 12,
        Layer = PdfStampLayer.Overlay }, token);
// The committed stamp retains its own snapshot when paragraph is disposed.
```

Deferred verification includes independent literal glyph IDs/levels/order/source
spans/normalized metrics, Unicode conformance and edge cases, full font admission,
malformed-font/rights/resource refusals, cancellation/rollback/lifetime/disposal,
true async/nonseekable parity, repeated save/extraction/search/import/reopen, trusted
rendering/interoperability and CPU/allocation/retention/process-peak measurements.
