# Managed shaping and logical text sample

Seat: Implementer. Source-authored against the
operative I28 dispatch.
**I28-01 through I28-03 implemented — verification deferred.** Latin and Arabic
shape/measure/draw, logical mapping, sync/async save/read/import and Full/Subset
consumers are integrated, including reusable shaped stamps, page removal/reuse,
geometry edits and typed revision preservation. No runtime success is established.

Open `/Shaping` in the shared Web sample. Every listed preset has sync/awaited
JSON and Full/eligible Subset download choices. There are no request-supplied
fonts or text, uploads, font lookup, fallback, native rendering or network calls.
Assets and full original licenses live in
[`Fixtures/I28`](../../samples/OpenNetPdf.Samples.Web/Fixtures/I28/README.md).

| Outcome | Fixed presets | Consumer surface |
| --- | --- | --- |
| I28-01 | latin-ligatures, latin-mark, latin-stacked-marks | Shape/measure/draw, immutable glyph/source spans, repeated save, extraction/search, eager import and reopen |
| I28-02 | arabic-joined, arabic-lam-alef, arabic-vocalized, arabic-zwj, arabic-zwnj | Explicit Arabic RTL, logical controls retained, same complete PDF consumer |
| I28-03 | latin-stamps, arabic-stamps | Reusable result, committed snapshots after disposal, both layers/rotation, imported scaled/cropped pages, page edits, typed revision and reopened logical recovery |

The source presets use `office fi ffi`, `a\u0301`, `a\u0301\u0323`,
`\u0633\u0644\u0627\u0645`, `\u0644\u0627`,
`\u0628\u0650\u0633\u0652\u0645\u0650`, and beh/ZWJ/beh or beh/ZWNJ/beh.
These fixed recipes exercise selected script profiles, not automatic paragraph bidi.

```csharp
using var run = builder.ShapeText(font, "office fi ffi", new PdfShapingOptions
{
    Script = PdfShapingScript.Latin,
    Direction = PdfShapingDirection.LeftToRight,
    Language = PdfShapingLanguage.English,
    MaxOutputGlyphs = 256,
    MaxMarksPerCluster = 16
}, cancellationToken);
var glyphs = run.Glyphs.ToArray();
var measured = builder.MeasureShapedText(run, 28, cancellationToken);
page.DrawShapedText(run, 40, 700, 28, cancellationToken);
```

The snippet inherits finite default shaping limits; the runnable source explicitly
sets lookup/context/depth/work/storage/deadline caps as well. `LogicalText` stays
unnormalized. Each glyph carries its original UTF-16 span and design-unit advances
and offsets; `Advance` sums X advances. Measurement returns PDF points and
conservative ascent/descent, not ink bounds. Both directions use a left-side
baseline origin. The Arabic recipe sets script Arabic, direction RightToLeft and
language Arabic and computes `x = rightEdge - measured.Advance`.

The fixed static-glyf fonts use `EmbedOpenTypeFont`/`EmbedOpenTypeFontAsync`, which
return the same owned `PdfFont` with Unicode validation. Legacy `EmbedTrueTypeFont`
keeps its earlier ASCII admission rules; its eligible static-glyf handles also
support shaping through temporary validation within each shaping operation, without
changing their original metrics or ordinary drawing. Registration closes the source before
shaping. Each source run is drawn twice,
then disposed before two saves; committed command snapshots remain builder-owned.
The first PDF is opened, text extracted and searched with the exact logical input,
and page 0 imported twice. Source reader disposal precedes destination serialization.
The copied PDF is reopened and every page is queried again, including the rotated
second page in the stamp recipes. JSON includes public glyph snapshots,
logical strings, search results, page geometry and output lengths without asserting
expected GIDs, metrics, byte equality or rendering equivalence.

The stamps recipes scale imported page 0 to 306×396, crop it, rotate page 1, register
a destination-owned font, draw/stamp a temporary third page, remove it, and reuse
the same live result on the surviving pages in three stamp commands:
overlay, underlay at 33 degrees and overlay at 90 degrees. The result is disposed
before save. A typed `PdfRevisionChanges` rotation/metadata append then produces
the downloadable final PDF; the latest revision is reopened for logical text/search.
The source font uses eligible Subset in these recipes, while the destination stamps
use selected Full/Subset. This avoids two full Amiri programs in the 1 MiB envelope;
there is no implicit Full-to-Subset fallback. Stamp baselines use current original
page coordinates; page rotation affects viewer space independently.

Shaping APIs perform synchronous CPU work. Async selection genuinely awaits library
font/PDF I/O, extraction, import, serialization, revision append and reader cleanup;
it never uses Task.Run. The request token is linked to a 180-second recipe ceiling.
Responses use no-store/nosniff. `unsupported` sends Greek Omega through the explicit
Latin profile; `glyph-quota` lowers intermediate/output glyph capacity to one.
Only their exact PDF-013 ShapeText UnsupportedFeature or MaxOutputGlyphs resource
error becomes 422. Unexpected library failures propagate rather than becoming a
successful-looking control response. If either negative input unexpectedly produces
a shaping result, the recipe raises an unexpected error before drawing or saving.

Source limits include 786432-byte fonts, 8192 registered glyphs, 32 tables,
256 input code units/run, 8192 lifetime text units, 256 output glyphs,
256 lookup applications, 64 context glyphs, depth 16 and 16 marks/cluster.
Shaping work is 10 million and new shaping storage 16 MiB. Builder/reader owners
have 64 MiB logical storage, 100 million operation work and 500 million lifetime
work; operation deadlines are 30 seconds. Readers cap tokens at 8192 bytes and
extraction at 4096 glyphs/text units. Import caps pages, closure, copied bytes and
reference depth. Owners admit at most eight pages; the recipe emits two.
Each of four fixed output slabs and the final detached array is at most 1 MiB;
font ownership, snapshots and PDF maps have separate library limits. These bounds
are not measured CPU, physical allocation or peak-memory guarantees.

ActualText replaces each whole painted run once, including joining controls.
Truthful ToUnicode handles unambiguous glyph sequences; shared/reordered clusters
retain conservative many-to-many search geometry. No exact caret/ink geometry,
PDF/UA, general bidi, mixed-script support, CJK, automatic fallback, variable/CFF
shaping or signature-authenticity claim is made. Logical extraction here uses strict
normal open/reopen, not a new damaged-input recovery mode or repair authorization.

No tests, build, type/lint/format checks, product parser executions, output validation,
browser/render checks, benchmarks, fuzzing or review ran. Real font admission and
lookups, glyph/metric literals, Full/Subset parity, sync/async parity, cancellation,
quotas/rollback, source closure, snapshot lifetimes, imported geometry, revision
mapping and output envelope remain deferred verification obligations.
