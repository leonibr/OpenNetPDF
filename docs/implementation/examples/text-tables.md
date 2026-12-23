# Source-linked table candidates

`/text-layout/tables` integrates I40-03, implemented — verification deferred.
It consumes actual Lines or ReadingOrder results from the shared text pipeline:

```csharp
var analysis = layout.AnalyzeTables(new PdfTableAnalysisOptions(), token);
```

Candidates express text/metric alignment, not ruled-line detection, tagged tables,
OCR, proven headers or recovered spreadsheet semantics. Lines use their own source
fragments. Eligible horizontal metrics define row groups and separated cell runs;
fixed first-occurrence column anchors do not drift. Cells preserve exact source
span unions/text and original glyphs without inserted whitespace or bidi reversal.
Every fragment not assigned to a cell remains in UnassignedFragmentIndices.

The rectangular grid includes explicit empty cells. Diagnostics expose missing
geometry, orientation exclusions, ambiguous columns, missing cells, irregular rows,
possible spans and overlaps. Final distinct anchors must meet MinColumns: groups
that collapse below it remain unassigned with IrregularRows and applicable ambiguity,
without a published table or invented confidence score. Source-adjacent aligned
prose can satisfy the same heuristic; it is a deliberate false-positive example.

Original fixtures declare three rows at y=260,242,224 and anchors x=40,130,220.
Variants omit a middle cell, contain aligned narrative text, or reverse source show
order. A vertical sidebar exposes orientation exclusions. Other fixed recipes have
oblique metrics or unlocated multilingual ActualText. Arabic without geometry stays
unlocated; this does not demonstrate a located RTL table. Display coordinates use
actual upstream crop/rotation once. Input labels are not verified output oracles.

JSON retains the source layout, table/line/cell associations, issues and unassigned
fragments after reader/input closure. CSV exports the first candidate only, quoting
every exact field and using geometric row/column order. It returns no download when
there is no candidate. The fixed CSV path caps text at 131,072 characters; it does not
recover types, formulas, merges or styles. Source order and geometry remain separate.

The sample limits tables to 16, rows to 128, columns to 16 per candidate, cells to 1,024,
issues to 1,024, work to 5M and accounted storage to 8 MiB, with 20-second analysis and
90-second request deadlines. MaxRows/MaxCells are operation totals across admitted
candidates; empty cells count. MinRows/MinColumns are at least 2 and cannot exceed
their corresponding caps. Work/storage for rejected groups is still charged.
Grid allocation follows quota/overflow admission. Extraction/layout also retain
their finite [shared limits](text-layout.md).

Controls isolate a one-work-unit cap and the unsupported Fragments-only stage.
Only actual AnalyzeTables/PDF-080/MaxWork or AnalyzeTables/PDF-031 unsupported
diagnostics are caught; setup is outside the catch. Unexpected success, unrelated
errors and cancellation propagate. No tests, builds, requests, output/browser/render
checks, table precision/recall or performance measurements ran. All are deferred.
