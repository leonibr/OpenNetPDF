# PdfLibrary.Layout

Optional managed .NET 10 paragraph and table/report layout. References Core only;
Core remains independent of Layout. Implemented — verification deferred.

Paragraphs use explicit owner-bound fonts/styles, whole-word wrapping, normalized
hard lines, spacing, margins and line-box pagination. Table reports add explicit
columns, text/image cells, padding/black borders, indivisible rows, repeated report
bands, a once-only closing block and final page numbers. The library does not
calculate invoice amounts or discover fonts.

Use `PdfParagraphLayout.Plan` or `PdfTableReportLayout.Plan` with a live builder,
inspect the immutable disposable plan, then call the corresponding `Emit` and
Core Save/SaveAsync. Planning adds no pages or resource usage. Plans retain owner
references until disposed and never dispose caller owners. Emission uses ordinary
Core operations: later failure can leave earlier mutations, and repeated emission
appends again. Use a fresh builder and publish only after successful Save and
cleanup when delivery must be all-or-nothing.

Inputs, lines, pages, work, storage, attempts and deadlines have finite caps.
Selected text is printable Basic Latin plus CR/LF. There is no shaping, fallback,
CSS, hyphenation, table spans/nesting/auto widths, ink containment or whole-emission
rollback. Images consume existing supported Core handles and profiles.

See [paragraph examples](../../docs/implementation/examples/paragraph-layout.md)
and [table/report examples](../../docs/implementation/examples/table-reports.md).
The same web app exposes `/features/PDF-011` and `/features/PDF-011/invoices` with
bounded fixed-font/image inputs, plan descriptions, downloads and typed refusals.
Compilation, correctness, output/HTTP/rendering, resource/ownership/cancellation
and performance verification remain deferred. No compatibility or release claim.

## Unicode document flow — verification deferred

`PdfFlowLayout.Plan/Emit` adds literal Unicode paragraphs, ordered explicit font
bindings, decimal/alphabetic/Roman/bullet lists, physical columns, declarative
components, confirmed contents/page references, coupled footnotes and source-linked
diagnostics. Core shapes the whole paragraph and emits complete selected line
fragments, preserving context and logical ranges across columns/pages. Existing
ASCII paragraph/table APIs retain their scoped behavior above.

Plans expose owner-guarded immutable views and retain the final shaped resources.
Emit can be repeated and can leave earlier pages committed after a later failure;
use a fresh builder for delivery. Components execute no callbacks, and page-reference
pagination publishes only after actual previous-pass confirmation. The hard
RelayoutLimit bounds nonconvergence; optional retained cycle-state caching is absent.
Footnotes are indivisible and stay with their first reference, with a full-width band
shared by columns. All inputs, expansion, shaping trials, overlap, work and storage
are bounded; conservative reservations are not measured memory or CPU.

The same `/Flow` Web sample provides six feature sections, a combined document,
HTML plan/source/anchor/note inspection, JSON/PDF downloads and precise fixed
failure cases. See [advanced flow examples](../../docs/implementation/examples/advanced-flow.md).
Core/Layout/Web/docs are integrated; compilation, behavioral/resource/ownership
checks, output/interoperability/rendering and performance remain unverified.
