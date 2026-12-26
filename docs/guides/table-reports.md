# Tables, reports and illustrative invoices

Run the [standalone table example](../../src/OpenNetPdf.Layout/Package.md#table-with-a-repeating-header) in a .NET 10 console project with OpenNetPdf.Layout installed.
The same web sample adds `/features/PDF-011/invoices` alongside paragraph layout.

`PdfTableReportLayout.Plan(builder, report, options, token)` snapshots explicit
column widths, header/data rows, text styles and optional report bands. Text cells
wrap whole words using emitted font metrics; image cells use explicit target boxes
and optional aspect-preserving contain scaling. Rows are indivisible. Headers
repeat on table pages; the first title/logo appears once, running header on
continuations, footer on every page and closing totals once. Final `Page X of Y`
labels are measured after pagination without reflow. No business values are computed.

`PdfTableReportLayout.Emit(plan, token)` appends through public Core operations.
Planning does not add pages or mark font/image use. A plan is bound to its builder,
and fonts/images must belong to that live builder. Dispose the plan to release
retained references; it never disposes caller owners. Emission permits earlier
mutations if a later operation fails. Use a fresh unpublished builder and publish
only after successful emission, Save and cleanup for all-or-nothing delivery.

The source recipe is [InvoiceSample.cs](../../samples/OpenNetPdf.Samples.Web/InvoiceSample.cs).
Its fixed presets are small, multipage, empty, reuse, closing, numbers and oversized.
`Download` selects `embedding=full|subset`; `Describe` returns detached planned
rows, bands, text lines, image geometry and final number strings without exposing
font/image handles. Descriptions do not parse, render or extract generated PDFs.
`RowLimit` catches only PlanTableReport/PDF-080/MaxRows. Oversized catches only
RowTooTall at row zero. Other failures and cancellation propagate; no partial PDF
is returned. There are no uploads, templates, remote fetches or native previews.

The `small` preset is a fictional service invoice for Northstar Studio and Cedar
& Coast Cafe. Its quantities, line prices, subtotal, tax, due date and balance
are fixed illustrative strings; the library does no tax, currency or invoice
arithmetic, and the document explicitly says no payment is requested. The other
fixed presets continue to exercise repeated rows, empty reports, image reuse,
longer page labels, oversized rows and closing-only continuation. One existing
original CC0 RGBA PNG is reused as the invoice mark alongside the licensed
ABeeZee font. R1 codec portability follows the [managed codec contract](codec-hosts.md).

Sample caps: 200 rows, four columns, 804 cells, 32,768 input code units, 4,096 lines,
32 pages, 8,192 attempts, four million layout work and 16 MiB accounted layout
storage. Source font/PNG caps are 65,536 bytes each. Builder limits independently
bound pages, resources, content, storage and work. Output has a fixed nonexpanding
1 MiB slab and Save cap; detachment can overlap with a second 1 MiB buffer. Plans,
sources and retained builder state coexist with those hosting buffers. This is
logical accounting, not a measured physical memory bound. Request cancellation,
fixed filenames, no-store/nosniff and terminal owner cleanup are explicit.

Selected scope: Basic Latin/CR/LF, explicit columns, black vector borders on an
unpainted background, no spans/nested tables/auto widths/shaping/fallback/CSS or
whole-report rollback. Glyph ink may overhang metric advance boxes. Unsupported
fonts/images preserve their Core errors. Layout exceptions carry safe reason and
row/cell/input/block context; quotas name the exact finite limit.

At its original checkpoint the small Subset invoice was generated through the web
sample and visually inspected as a one-page PDF at 144 dpi; no automated tests ran
at that checkpoint. Current authorized build/public-API test results are in the
R1 ledger. Broader independent
wrapping and row/band/page-number examples, overflow and quota paths,
ownership/cancellation/cleanup, Full embedding and alpha compatibility, output
parsing/extraction/interoperability and representative resource measurements
remain deferred. This visual check does not establish acceptance or release
readiness. One unified sequential review is due at 20 completed tickets or train close.
