# Structural page editing

Seat: Implementer. All selected structural Core APIs, resource cleanup, sync/async
Save integration and shared demo source are implemented — verification deferred.
The same web sample adds `/features/PDF-020/edits`.

The Architect-selected APIs are ReorderPages, RemovePage, InsertPage,
SetPageRotation, SetPageCropBox and ResizePage. Indexes refer to current order.
Reorder requires an exact permutation; source import can already order/duplicate
its selection separately. Page handles retain identity across reorder/insertion;
removal permanently invalidates that page's handles. Resource registrations stay
owned and reusable until builder disposal, even after their last page is removed.

Rotation normalizes integer quarter turns without rewriting coordinates. Crop
must fit inside MediaBox; null clears the explicit crop. Cropping clips visible
content without erasing hidden data. Resize accepts fractional dimensions through
PdfPageSize while AddPage/Insert retain integral admission. BoxOnly changes media
extent without moving content. ScaleContent scales around the old media origin,
transforms explicit subsidiary boxes and composes successive page transforms.
It does not search/replace content bytes, resample images or rewrite font metrics.

The fractional-scale preset changes 612 × 792 to 200 × 264, exposing ordinary
decimal matrix coefficients beyond the six-place public Transform profile.
Reader cm admission is operator-specific finite binary64, with conversion
underflow/overflow refusal and finite composed CTM checks in both reader paths.
Other numeric operand profiles remain unchanged. The recipe has not been run.

Removal stages surviving imported resource/content reachability, compacts copied
object identities and authored resource IDs, and clears removed handle aliases.
Shared reachable objects survive. Known released arrays, streams and typed content
storage are refunded; copied value nodes without individual retention metadata
remain conservatively charged. Lifetime text/image/work costs are not refunded.
ScaleContent encloses the ordered contents in two small raw wrapper streams,
using one composed finite binary64 matrix. The wrapper streams remain uncompressed;
Save compression selects authored page content/image streams. Their three commands,
peak graphics level, stream bytes, indirect objects, formatting and lifetime
content costs have explicit admission. Newly appended commands remain inside the
page-level wrapper. Identity composition removes the wrapper pair.

The fixed presets cover reorder/remove/insert, rotate, crop/clear, both resize
modes, text/vector and text/image scaling, repeated scaling and imported nonzero
fractional geometry. They use actual
font/vector/image pages and draw through original handles after structural edits.
Download uses sync Save, Save awaits SaveAsync, and Describe returns detached
reader geometry/text from bounded before/after snapshots. Declared scale matrices
are worked recipe values, not parsed output observations. Source code:
[PageEditsSample.cs](../../samples/OpenNetPdf.Samples.Web/PageEditsSample.cs).

RemovedHandle exercises only a deliberately removed handle's DrawText contract,
then reuses the image registration on a surviving page. LastPage removes every
page and expects SaveAsync/PDF-003/UnsupportedFeature. PageLimit expects only
InsertPage/PDF-080/MaxPages. These expected contexts return 422; no PDF is published
on failure. Unexpected exceptions and cancellation propagate.

All recipes use fixed inputs, at most eight pages, one font/image, 128 indirect
objects, finite owner storage/work/content/deadlines and 1 MiB input/output caps.
Font/PNG sources each cap at 65,536 bytes. Download uses a nonexpanding 1 MiB slab
and detached response copy. Description uses two sequential 1 MiB snapshots which
can coexist pending collection; library state is additional. Request cancellation,
fixed filenames, no-store/nosniff and terminal disposal are explicit. The font is
licensed ABeeZee and the existing PNG is an original CC0 card. PNG decoding/encoding
follows the [managed R1 codec contract](codec-hosts.md).

Unsupported document relationships remain refused, not silently dropped. Cropping
is not redaction, rotation is not content rotation, and per-call mutation atomicity
does not make external Save transactional. No uploads, expression engine, native
rendering or arbitrary PDF compatibility is claimed.

Current build/public-API test results are in the R1 ledger.
Broader verification remains for stable/detached handles, exact output
order/boxes/transforms/defaults, unused/surviving resources, shared imported closure,
last removal, atomic cancellation/quota failure, sync/async Save parity, HTTP,
independent rendering/interoperability and representative allocation/CPU/peak-memory evidence.
