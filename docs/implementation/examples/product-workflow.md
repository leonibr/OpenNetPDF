# Fixed invoice to composed PDF workflow

Seat: **Implementer**. Ticket **I22-WEB-COMPOSE-01**, **implemented — verification
deferred**. This delivers the concrete I22 consumer integration recipe; it does
not complete I22, accept P1 or supply release/benchmark/fuzz/host evidence.

Open `/features/PDF-003/product-workflow` in the existing Web sample. Handlers:

- `?handler=Download&preset=merge&embedding=subset`: sync consumer/Save.
- `?handler=Save&preset=merge&embedding=full`: genuine awaited consumer/Save.
- `?handler=Describe&preset=merge&embedding=subset&asynchronous=true`:
  detached public-reader observations after the same full pipeline.
- Replace `preset=merge` with `preset=split` for a separate one-page split.

Only `merge`/`split` and `full`/`subset` are admitted. No user strings, page
selection expressions, uploads, external fonts, scripts or request renderers.
Responses set `no-store`/`nosniff` and use fixed PDF filenames. Only a completed
pipeline returns a PDF, after Save, output reopen/extraction and disposal. Errors
and cancellation propagate; there is no broad catch or success-shaped fallback.

## Public API recipe and observed data

`P1WorkflowSample.Run` uses existing `InvoiceSample.Download("multipage", mode,
token)`, which registers ABeeZee and the original RGBA card, plans/emits the
complete fixed 48-row Layout table/report, supplies illustrative amounts/totals
and saves the complete generated source. These strings demonstrate layout; this
is not a business calculation or billing implementation.

The composed consumer opens this bounded source, extracts zero-based pages
`[0,1]`, then calls `ImportPages` or genuine `ImportPagesAsync` in that order.
Its independent one-page attachment owner registers ABeeZee and an original opaque
RGB PNG, draws a title/image, Saves, reopens/extracts and imports `[0]`. Independent
sources use the normal font/image resource namespaces; copied resources remain
page-scoped and destination stamps use typed destination-owned font references.
No string replacement rewrites original PDF bytes. The source font resources can
have identical names; no parsed-resource or collision-correctness assertion is
inferred from extraction.

Merged page 2 receives opaque solid RGB text: a blue overlay at baseline
`(40,650)` size18 and red underlay at `(60,400)` size12. The latter is inside the
original opaque RGB image rectangle `(40,350,256,128)`. Underlay paints before
original content, overlay after it. Underlay text can remain extractable despite
occlusion. There is no redaction, hidden-content erasure, alpha or blend support.

Split generates the same complete invoice, extracts/imports only `[1]` into a
separate destination and Saves one page. It omits the attachment and layers.
Merge returns the first two invoice pages plus attachment, not the complete
source invoice. Selection is fixed and bounded by the known multipage recipe;
if a future helper change removes page1, ordinary index validation fails rather
than substituting a different selection.

All source builders/readers/streams end before final destination Save. Generated
font/image input streams also end within their owning source or registration
scope. The final output is reopened with a bounded reader, then detached after
its disposal. Download and Describe both run the full pipeline: the latter returns
JSON, not a second PDF. Detached descriptions contain source count, selected
indices, MediaBox/CropBox/rotation, actual extracted text/glyph counts and final
byte/page counts. They contain no owner handles or glyph arrays. They claim no
equality, visibility, safety, render correctness or measured performance.

The `asynchronous` switch selects real sync/async Open, extraction, import and
Save. Geometry getters read already-admitted metadata. Font/PNG registration and
the reused invoice generator are awaited in both modes; “sync” describes the
consumer path and final Save. All asynchronous disposal is awaited. This recipe
does not exercise nonseekable scratch; the separate stream-workflows demo does.

## Explicit limits

Each operation uses a 30-second deadline. A linked token combines RequestAborted
with a 180-second whole-recipe timeout. No output is published on timeout.

| Boundary | Fixed finite bounds |
| --- | --- |
| Source/final bytes | Each input/output slab and detached PDF <=1 MiB; output slabs cannot expand |
| Destination/attachment builder | 8 pages, 4 fonts, 4 images, 2 stamps/page, 512 indirect objects; 4,096 commands/page, graphics depth32; 4,096 code units/run, 65,536 lifetime; 1 MiB content/stream, 8 MiB lifetime; 128 KiB decoded-image lifetime; 1,024 Info bytes; 64 MiB storage; 32,000,000 work/operation, 200,000,000 lifetime |
| Reader | 32 pages, 512 indirect objects, direct/reference depth32, token4,096 bytes, collection4,096 entries, 4,096 operators/page, graphics depth32; 1 MiB content/stream, 8 MiB lifetime, 1,024 Info bytes; 64 MiB storage; 32,000,000 work/operation, 200,000,000 lifetime |
| Reader images/filter | 4 image and 4 mask resources, encoded bytes65,536, dimension64, pixels4,096, markers1,024, decoded bytes16,384, filter chain4, predictor row65,536 bytes; scratch cap1 MiB but no scratch lease/factory |
| Each import | 2 selected pages, 1 MiB copied payload, 512 closure objects, reference depth32 |
| Each extraction | 8,192 code units/glyphs, 65,536 CMap entries, 65,536 CMap units, 1 Form invocation/depth; no Forms are generated |
| Each font registration | 65,536 input/subset bytes, 32 tables, 512 glyphs, subset depth64, subset edges4,096 |
| PNG registration | 65,536 input bytes, dimension64, pixels4,096, chunks64, decoded16,384 bytes, inflated32,768 bytes |

CMap allowances accumulate across font-map uses, including cached reuse; they are
not a count of distinct retained dictionaries. The
fixed-consumer quota decision
derives the finite mapping ceiling from this recipe's authored text runs and page
operator cap. Each selected page has its own extraction call. Actual storage,
work, decoded lifetime and all other limits remain independently enforced; no
library default or user-input allowance is increased.

The existing invoice helper has its own finite owner/plan limits: builder32 pages,
one font/image, 256 objects, 4,096 commands/page, depth16, 4,096 units/run,
65,536 lifetime text, 2 MiB content/stream and16 MiB lifetime, 128 KiB decoded-image
lifetime, 32 MiB owner storage, 4 million operation/200 million lifetime work.
Its Layout options cap200 rows,4 columns,804 cells,32,768 input code units,
4,096 lines,32 pages,8,192 attempts,4 million work and16 MiB plan storage.
Its output remains a nonexpanding1 MiB slab with a <=1 MiB detached response.
All those helper deadlines are30 seconds; its font/PNG admission matches above.
The complete generated invoice is admitted up to32 pages; only two are imported
for merge and one for split. Output builders cap8, with fixed outputs3/1.

## Conservative per-request accounting

The sample declares a16 MiB logical buffer/description envelope and192 MiB of
potential simultaneous owner/plan storage reservations. These are structural
upper allowances, not a new allocator, global request admission limit or heap
measurement. Invoice generation overlaps destination64 MiB, invoice owner32 MiB
and Layout plan16 MiB. Independent attachment generation overlaps two64 MiB
builders. Import/output observation overlaps destination64 MiB and reader64 MiB.
The192 MiB allowance conservatively covers those simultaneous owner/plan stages;
import also participates in its separately enforced per-call aggregate ceilings.

The16 MiB allowance covers generated-source slabs and detached source arrays,
attachment slab/array overlap, final slab/detached PDF overlap, copied description
strings/records, and one bounded extraction result at a time. Six page-description
records maximum each retain <=8,192 UTF-16 text units; glyph lists are consumed
only for their count. Even worst-case six-byte JSON escaping for all these units
is under0.3 MiB before the small fixed metadata envelope, below1 MiB total JSON.
No complete invoice-plan description or all-source glyph inventory is retained.
These deliberately conservative allowances are separate from actual library
logical reservations; they do not assert exact managed array/object costs.

Disposal ends ownership but does not force collection. Delayed collection,
runtime/serializer/framework overhead, host/native costs and concurrent requests
add physical memory outside these logical owner limits. No scratch/provider grant,
disk/network store, native renderer or large cap-exhaustion request is introduced.
Representative allocation, peak-memory and CPU evidence remain deferred.

## Retained restrictions and deferred checks

Full/Subset is explicit for all newly registered fonts. Import retains admitted
already-subset programs and typed mapping/resource closure independently of the
destination stamp font. Flate selects applicable authored content/image streams;
copied streams retain their admitted encoding. Opaque text layers are not privacy
deletion. Existing supported import/reader profiles still refuse unsupported
relationships, annotations/actions/forms, signature/certification relationships,
encryption and unsupported fonts/images. Nothing promises signature preservation,
authentication, general PDF compatibility or a native rendering result.

ABeeZee/OFL and original PNG/CC0 assets are reused without modification or a new
dependency. R1 codec portability follows the [managed codec contract](codec-hosts.md). No
product license, release version, package publication or host-support choice is
made by this example.

The R1 ledger records authorized builds and public workflow tests,
including selected page order/text, Full/Subset, sync/async Save and stamp layers.
Independent rendering/interoperability, exhaustive resource collisions and opaque
occlusion, subset glyph fidelity, cancellation/deadline/quota cleanup and
representative allocation/memory/CPU checks remain broader verification work.
This example does not supply release or measured-performance acceptance.
