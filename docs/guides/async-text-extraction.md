# Async PDF text extraction: authored source scope

This public API integration is source-authored and pending independent review.
It has not been built or executed and is not accepted/runtime-verified support.
The complete library roadmap and I12/I21 fixture, correctness, ownership, native,
performance and Web gates remain outstanding.

```csharp
PdfPageText text;
await using (var document = await PdfDocument.OpenAsync(fixedSeekableSource,
    new PdfOpenOptions { LeaveOpen = true }, cancellationToken))
{
    text = await document.GetPageTextAsync(0,
        new PdfTextExtractionOptions { MaxTextCodeUnits = 64, MaxGlyphs = 64 },
        cancellationToken);
}
// Dispose fixedSeekableSource through its caller owner.
// Text/Glyphs and ordinal FindText remain detached after document disposal.
```

GetPageTextAsync is non-async at entry. Document overlap guard, disposed state,
page index and copied option validation throw synchronously in that order.
Operational token/deadline/source/parse/limit failures fault/cancel the returned
Task. A valid pre-cancelled call is cancellation; argument failures precede it.
All limits are copied before returning and the guard covers reparse, nested work,
awaited cleanup, final copies and final source/token/deadline validation. Concurrent
reader calls/disposal are refused; no queue or Task.Run adapter.

The stricter copied extraction/document deadline applies throughout. Extraction
reparses all supported pages/resources/contents, emits only the requested leaf,
and revalidates page count and selected detached geometry before publication.
It never disposes the document source. Existing LeaveOpen/document DisposeAsync
ownership applies, including separately established scratch ownership. Source
stability is the existing length/stable-byte contract; same-length mutation is
not claimed detected. No source spool/full-PDF buffer is introduced.

| Source-authored boundary | Scope and limitations |
| --- | --- |
| Structure | PDF1.7 classic/xref streams, supported object streams, revisions/hybrid and exact historical owner bounds. Current OpenAsync still requires seekable source. |
| Fonts | Simple TrueType and horizontal Type0 Identity-H/CIDFontType2, declared widths/ascent/descent. No installed-font lookup, shaping or binary outline metrics. Unused embedded programs/embedding rights are not read. |
| Unicode | Full supported declarative ToUnicode codespaces/bfchar/bfrange, later overrides, valid UTF16BE surrogate/ligature/empty destinations; no usecmap/PostScript/recovery or replacement characters. |
| Operators | All contracted BT/ET/Tf/Tm/Td/TD/T*/Tj/TJ/quotes/spacing/scaling/rise/leading, Tr0–3, q/Q/cm and supported vector/path grammar. Text clipping4–7 remains unsupported. |
| Contents | Nonnull raw/empty/ASCIIHex/ASCII85/Flate, ordered chains and supported TIFF/PNG predictor profiles; mixed/repeated/empty arrays concatenate without separators. R1 uses the [managed portable codec](codec-hosts.md); actual sync/async execution and remaining limits are recorded in the ledger. |
| Forms | Iterative FormType1/Matrix/BBox, explicit complete scope or absent Resources→ROOT PAGE, bounded cycles/depth/invocations, repeated appearances. Explicit null fails; explicit empty does not merge. |
| Results | One source code→one glyph record with UTF16 span, baseline/advance/metric quad/mode and nullable genuine content/Form provenance. Mixed string occurrences expose null source fields. No visibility/reading-order/ink-bound claim. |
| Search | Existing detached synchronous ordinal overlapping FindText with independent search limits; no source I/O or async search wrapper. |
| Refusals | Unsupported fonts/vertical writing/other XObjects/OCR/general PDF families remain explicit. I21-05 adds only the original I14 gray/RGB structural JPEG Image Do grammar, no pixel extraction or OCR. No silent omission or general compatibility claim. |

Default extraction limits are1048576 UTF16 units,100000 glyphs,65536 expanded
CMap entries,1048576 CMap units,10000 Form invocations,64 Form depth and30 seconds,
subject to stricter document limits/deadline. Replays pay full work/content domains
and may hit caps earlier than synchronous extraction. Limits are logical accounted
storage/work policies, not measured CLR/process peak promises. No partial result
escapes on parsing/mapping/output/cleanup/cancellation/final-validation failure.

The same [PDF030 Web section](../../samples/OpenNetPdf.Samples.Web/Pages/TextExtraction.cshtml)
contains ten authored async fixed-fixture actions plus the existing sync examples.
No handlers were executed or captured. Fixtures are existing licensed bounded I12
inputs, with RequestAborted and no-store/nosniff; no uploads/arbitrary URLs/options.
Immutable final result transfer occurs after complete cleanup; Form/text state,
fonts/maps/lexer/index/decoder contexts remain operation-private.

The PDF014 reader section additionally contains five fixed JPEG PDF actions and
one expected pixel-limit refusal. Existing licensed JPEG payloads are copied
unchanged; a filtered page/Form with neighboring text exercises terminal parent
replay and declared text continuity. Image headers/JPEG structure are consumed
through awaited reader bytes; images contribute no glyphs. Inputs are capped at
65,536 bytes and JPEG resources at one distinct resource, with repeated visits
still paying full encoded-content/work debits. RequestAborted and awaited
document/source cleanup precede detached responses. All actions are authored
and unexecuted; writer readiness and full library acceptance remain separate.
