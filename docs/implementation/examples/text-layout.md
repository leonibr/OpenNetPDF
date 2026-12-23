# Text fragments, words and reading-order candidates

The `/text-layout/provenance` and `/text-layout/words` shared Web consumers integrate
I39-01 fragments and I39-02 word candidates. `/text-layout/lines` adds I39-03 line
candidates; `/text-layout/reading-order` adds I39-04 geometric blocks and ordering.
These and the I39-05 document facade/lifecycle workflow are implemented — verification
deferred. Further extraction families and extended heuristic profiles remain open.

The approved pure analysis shape is:

```csharp
var layout = text.AnalyzeLayout(new PdfTextLayoutOptions
{
    Stage = PdfTextLayoutStage.Fragments
}, token);
```

`text` is an already detached PdfPageText. Analysis uses its original immutable
text/glyphs and preserves its recovery/compatibility reports. It retains no input
stream or mutable builder, so the sample closes the reader and input before
analysis. Source is the exact original extraction, not rewritten text.

Each fragment exposes its UTF-16 source span, original glyph indices, associated
metric quads and nullable bounds. Pinned Unicode17 grapheme boundaries and
overlapping glyph mappings determine indivisible source intervals. A ligature,
one-to-many mapping or ActualText replacement is not split into guessed letter
boxes. Every glyph occurrence retains its own source identity, even for repeated
Forms. Nullable original source offsets remain nullable. Text without associated
glyphs has no fabricated geometry and receives an explicit issue.

Fixed recipes reuse original repeated-Form, Unicode and ActualText inputs. The
original empty-destination input has two painted glyphs, one with an empty Unicode
mapping. The zero-length recipe retains that occurrence without inventing a
character. Two additional original PDFs contain an empty program or unlocated ActualText with
combining/non-BMP characters and a CRLF. They have no fonts or glyphs and cannot
prove metric transforms. Existing font-containing inputs retain their ABeeZee
SIL OFL notice. Only offline original fixture byte authoring ran.

DefaultUserSpace keeps page default coordinates with Y up. DisplaySpace requires
PageInfo, captured from the actual source in this demo. It uses the MediaBox/CropBox
intersection and page rotation, transforms every quad corner, and preserves corner
identity. Bounds are coordinate minima/maxima even when display Y points down.
Pure analysis cannot prove that arbitrary caller-supplied PageInfo belongs to a
source extraction; callers must supply the correct page metadata.

The consumers explicitly select their stage. Default AnalyzeLayout options now
complete ReadingOrder with ContentOrder. All candidates remain versioned geometry heuristics,
without dictionary segmentation, tagged semantics, OCR or universal reading-order
accuracy. Metric quads describe metrics, not exact ink bounds.

For word candidates, request `Stage = PdfTextLayoutStage.Words`. Each word retains
verbatim source text, fragment indices, UTF-16 source spans, original glyph indices
and nullable geometry. Pinned Unicode17 categories define lexical boundaries;
CJK graphemes and punctuation remain separate candidates without dictionary
segmentation. Format controls remain in adjacent tokens without crossing delimiters
or proven geometric boundaries. Format-only input yields no words. Zero-length
glyph mappings remain fragments rather than empty words. Indivisible mappings
are not split merely because they contain a delimiter.

Private line candidates and trustworthy adjacent geometry can infer word gaps;
unknown geometry does not manufacture boundaries or boxes. Mixed directions,
overlaps and inferred gaps carry heuristic issues. The language recipe includes
Arabic, CJK and format controls in unlocated ActualText; it is not a shaping or
font demonstration. No spaces are inserted into source text.

Word analysis allows 4,096 words and 1,024 private line candidates within the same
work/storage limits. The word page includes a one-word-cap refusal control with
sync/async extraction. The control and all reported observations remain unexecuted.

Request `Stage = PdfTextLayoutStage.Lines` for line candidates using the same
baseline classification as Words. Each line exposes source-order fragment and
word references, its own union of source spans, bounds, nullable baseline angle
and resolved direction. A word spanning unlocated fragments may appear on several
lines; construct line text from line.SourceSpans, never whole referenced Word.Text.
Distinct zero-length anchors remain unless a same-line positive span covers or
touches them. Empty text with no fragments produces no lines.

The line demo declares identical text programs at page rotations0/90/180/270 with
nonzero MediaBox/CropBox origins, horizontal rows, vertical/oblique matrices and
overlapping shows. User/display selectors expose actual transformed metric quads;
the displayed input labels are not independently checked output expectations.
Line-linked issues preserve ambiguity; cross-line issues retain a null LineIndex.
MaxLines is1,024 in the sample. Reader closure, cancellation, bounded work/storage
and the same analysis deadline apply. No accuracy measurement has run.

Inputs are fixed embedded resources, bounded to 1 MiB, 2 pages, 256 objects and
32 MiB accounted storage per reader. Reader work is 20M per operation/100M lifetime;
decoded stream/lifetime bytes, graph/image/Form resources, glyphs, CMap and time
limits also apply. Layout allows 8,192 text units, 4,096 glyphs, 8,192 fragments/issues,
5M work, 8 MiB accounted storage and 20 seconds. Requests have 90-second deadlines.

Controls isolate missing display PageInfo and one-unit glyph/work caps. Only the
intended argument or ResourceLimitExceeded/PDF-080 diagnostic is handled; unrelated
errors, unexpected success and cancellation propagate. Reports show source-linked
observations without comparisons or independent oracles. UTF-16/glyph association,
coordinate, quota/cancel/cleanup, source-close, interoperability and performance
verification remains deferred. No tests, builds, requests, output/browser/render
checks or measurements ran, and no family completion is claimed.

## Reading-order candidates

`/text-layout/reading-order` integrates I39-04, implemented — verification deferred.
This is not an accuracy claim. The fixed selectors
request ReadingOrder with ContentOrder, Rows or Columns and an optional explicit
RightToLeft base direction. Lines keep source-order IDs; ReadingOrder is a separate
permutation. Blocks describe geometric candidates, not recovered semantic structure.

The original columns input declares a wide header, two text columns and a vertical
sidebar with intentionally interleaved source shows. Other inputs cover rotated
page geometry and unlocated multilingual text. Reports expose original source,
line spans, block membership, order indices and ambiguity without expected-output
comparisons. Construct line text from line-local source spans.

Columns uses the architect-selected bounded XY-cut and documented fallback for
overlapping or nonparallel lines. Strong overlap means at least half the area of
either positive-area line box; affected lines retain individual candidates and
issues. Split gap normalization uses actual projected fragment metric heights,
not axis-aligned box height. Required recursion beyond MaxLayoutDepth refuses
rather than silently dropping a split. The sample sets MaxLayoutDepth16,
MaxBlocks1,024, MaxLines1,024 and the shared finite work/storage/time limits.
RTL is an ordering policy, not source-text reversal or reshaping. Input/reader
close before pure analysis. All verification remains deferred.

Reading-order controls select a one-block cap over unlocated multilingual source
or a one-level depth cap over the column input. They handle only the intended
AnalyzeLayout/ResourceLimitExceeded/PDF-080 with MaxBlocks or MaxLayoutDepth.
Extraction setup is outside the catch; unexpected success, unrelated errors and
cancellation propagate. The controls remain unexecuted.

## Document workflow

`/text-layout/workflow` integrates I39-05, implemented — verification deferred.
Two operations share one reader: AllContent/ContentOrder, then
VisibleOnly/Columns. Options omit Stage to exercise the default ReadingOrder.
Display mode obtains actual page metadata through the facade. Results and the
original content-order text export are projected after reader/input closure.

Extraction allows 8,192 UTF-16 units, 4,096 glyphs/CMap entries, 8 Form levels and 64
invocations. Analysis uses the same finite layout caps above; whole requests have
120-second deadlines. Both operation-specific and reader generic/lifetime budgets
apply; a later call does not reset lifetime work.

Controls cover layout MaxWork=1, foreign optional-content state even with AllContent,
and mixed-visibility ActualText. Setup and foreign-owner closure occur outside the
narrow catches. Diagnostics retain actual GetPageTextLayout[Async] operation names,
PDF-080/MaxWork or PDF-023 unsupported content; foreign state retains
ArgumentException(options). Each refusal is followed by another AllContent operation
on that same reader. These are unexecuted journeys, not evidence that cleanup passed.

GetPageTextLayout and GetPageTextLayoutAsync snapshot options under the existing
reader guard and use actual sync/awaited-async parsing, followed by shared analysis.
Reader work/storage/lifetime/deadline counters span extraction and analysis; no
reentrant public getter or hidden lifetime reset occurs. The actual page metadata
is supplied even when display options omit PageInfo. Mismatched supplied geometry
fails ArgumentException(layoutOptions). Parser graph and extracted Source remain
paid together during analysis; no reduced-memory claim follows this implementation.
Returned results retain no owner callback, stream or parser. Combined-owner caps,
multiple-operation cleanup/cancellation and platform behavior remain unverified.

## Region selection

`/text-layout/regions` integrates I40-01, implemented — verification deferred.
The pure API is:

```csharp
var selection = layout.SelectRegion(region, new PdfTextRegionOptions
{
    Selection = PdfTextRegionSelection.Intersects
}, token);
```

`region` uses layout.CoordinateSpace already. Do not apply Crop/Rotate a second time.
Intersects requires positive metric-bounds intersection area; Contained includes
whole bounds on region edges. Selection keeps whole indivisible fragments, exact
source spans/text, unique original-order glyph indices and existing coordinate-space
quads. Partial selections are reported; missing/nonpositive bounds are excluded and
listed. Metric AABBs are not ink or polygon clipping. Zero-length source anchors
remain distinct unless a touching/containing positive span represents them.

Fixed recipes include all four page rotations, nonzero crop origins, oblique/vertical
text, ActualText, zero-length mappings and unlocated text. Broad, partial, edge and
distant boxes expose both selection modes. Partial/edge boxes derive from the first
located fragment; other occurrences can overlap them, so no expected result is
asserted. Source closes before analysis/selection. Region caps are 8,192 fragments,
4,096 glyphs, 8,192 text units, 5M work, 8 MiB accounted storage and 20 seconds, within
a 90-second request. A one-work-unit control isolates SelectRegion/PDF-080/MaxWork;
setup is outside the catch. No region observations or measurements have run.
