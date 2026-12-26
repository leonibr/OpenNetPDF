# Blank page import and splitting

Status: **implemented — verification deferred** for I16-01, I16-02 geometry and
I16-03 supported vector/text/embedded TrueType fonts and I16-04 JPEG/PNG/soft-mask
closure. Sharing/refusal recipes and genuine async import are implemented — verification deferred. Broader relationships remain follow-on work. This code
has authorized build/public-API test results in the R1 ledger.
Rendering, broader compatibility and measured resource verification remain deferred.

The shared web sample is `/features/PDF-020`. Its `Reorder` handler selects indexes
`[2,0,1]`; `Duplicate` selects `[1,1,0]`; `SplitFirst`, `SplitSecond` and `SplitThird`
each return one page. `PageQuota` maps only the exact ImportPages / PDF-080 /
ResourceLimitExceeded / MaxPagesPerImport refusal to 422. Unexpected diagnostics,
I/O failures and cancellation propagate.

Geometry recipes on that same page are `Geometry` (selection `[2,0,1]`),
`GeometryDuplicate` (`[1,1,0]`), `GeometrySplit` (`[0]`), `GeometrySave` (awaited
destination Save), `GeometryDescribe` (source geometry JSON), and `GeometryInspect`
(awaited source Open and geometry JSON). Handler names intentionally omit Razor's
stripped Async suffix. `GeometrySave` imports synchronously, disposes its source,
then awaits `SaveAsync`; it does not claim asynchronous import.

```csharp
using var destination = PdfDocumentBuilder.Create(new PdfBuildOptions {
    MaxPages = 3, MaxIndirectObjects = 32,
    MaxAccountedStorageBytes = 16_777_216,
    MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
    Deadline = TimeSpan.FromSeconds(30)
});
using (var stream = OpenFixedBoundedSource()) // caller-provided stable source
using (var source = PdfDocument.Open(stream, new PdfOpenOptions {
    LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 3,
    MaxIndirectObjects = 32, MaxDirectNesting = 16,
    MaxReferenceTraversalDepth = 16, MaxTokenBytes = 1024,
    MaxCollectionEntries = 64, MaxAccountedStorageBytes = 16_777_216,
    MaxWorkPerOperation = 2_000_000, MaxLifetimeWork = 20_000_000,
    Deadline = TimeSpan.FromSeconds(30)
}, cancellationToken))
{
    destination.ImportPages(source, new[] { 2, 0, 1 }, new PdfImportOptions {
        MaxPagesPerImport = 3, MaxCopiedBytes = 65_536,
        MaxClosureObjects = 32, MaxReferenceDepth = 16,
        Deadline = TimeSpan.FromSeconds(30)
    }, cancellationToken);
}
// The source document and stream are now disposed.
using var output = new MemoryStream(new byte[262_144], writable: true);
output.SetLength(0);
destination.Save(output, new PdfSaveOptions {
    LeaveOpen = true, MaxOutputBytes = 262_144,
    Deadline = TimeSpan.FromSeconds(30)
}, cancellationToken);
cancellationToken.ThrowIfCancellationRequested();
var responseBytes = output.ToArray();
```

`OpenFixedBoundedSource` represents the caller's own source acquisition, not a
library API. The sample's complete helper instead authors three fixed blank pages
(612×792, 420×595, 300×300) with public AddPage/Save into a nonexpanding 65,536-byte
slab. It needs no new embedded assets, provenance inventories or hash gates.
Splitting means separate builders with different selections and Save calls; there
is no separate file-writing split service. Caller indexes are zero-based, copied
at entry, ordered and allowed to repeat. Do not mutate the selection during copying.

The source is borrowed only during ImportPages. Do not externally change or dispose
its stream while the operation is active. Successful import leaves independently
owned destination values; Save does not borrow the source afterward. A failed
import call appends none of that call's selected pages. Existing destination state
and source ownership remain intact; source stream position restoration is not
promised. Import does not make external Save output transactional.

Blank pages are proved from their structure, never from empty extracted text.
Supported vector/text content and embedded TrueType font resources are copied
with their ordered stream references and per-page resource names. Unsupported
resources and semantic relationships, even unused ones, are refused instead of
silently discarded. Import preserves finite offset/fractional
MediaBox, nearest inherited CropBox and Rotate, and explicit leaf BleedBox/TrimBox/
ArtBox. Each coordinate stays in [-14400,14400], with positive box extents. Rotation
must be an integer multiple of 90 and normalizes to 0/90/180/270 without changing
coordinates. Missing CropBox defaults to effective MediaBox; missing BleedBox,
TrimBox and ArtBox default independently to effective CropBox. The latter three
are not inherited. Unknown geometry semantics, including UserUnit, remain refused.
Authored AddPage retains its existing zero-origin integral profile. Unsupported semantic
relationships may be rejected during Open before import. There is no general
signature detector, signature authentication, signature preservation, annotation,
form, encryption or arbitrary resource-copying claim. Selected JPEG/PNG and
soft-mask copying is scoped separately below.

`PdfPageInfo(int PageIndex, PdfPageBox MediaBox)` remains source-compatible. Its
additional init-only properties are `CropBox`, `Rotation`, `BleedBox`, `TrimBox`
and `ArtBox`. Absent optional box values are computed from the current MediaBox/
CropBox, so record `with` changes do not preserve a stale initializer default.
`Rotation` rejects nonmultiples of 90 and normalizes valid values modulo 360.

The second source is a fixed literal byte envelope authored offline in
`PageImportSample.Geometry.cs`; no product execution generated or validated it.
Its root supplies MediaBox `[-10.5,-20.25,500.75,700.125]`, CropBox
`[-5.25,-10.5,480.5,680.75]` and Rotate 450 (90). Page 0 inherits those values.
Page 1 overrides them with MediaBox `[12.125,-3.5,612.625,400.75]`, CropBox
`[20,-2,600,390]`, Rotate -90 (270), and explicit Bleed/Trim/Art boxes displayed
in the web page. Page 2 inherits nearest MediaBox
`[0.125,0.25,300.625,300.875]` and CropBox `[1,2,290,295]` from an intermediate
Pages node, then overrides rotation with 720 (0). These are declared fixture
expectations, not executed results.

All current sync/async page serialization paths share geometry formatting. Small
or fractional coordinates serialize as decimal PDF numbers from their admitted
double round-trip values, with exponent expansion rather than fixed-precision
rounding. Imported geometry is copied into independent owned records; no parser
or source metadata alias is retained. Source reparse comparisons now include all
admitted boxes and rotation. Geometry pages reserve additional retained storage;
Save reserves its larger bounded formatting workspace only when needed. Source
and destination quotas remain independent.

## JPEG, PNG, masks and resource reuse

The same page's Images/ImageSplit/ImageDuplicate/ImageCombine/ImageDescribe
handlers add the fixed profiles listed in `PageImportSample.ImagePresets`.
JPEG-gray/RGB use the existing 64×64 inputs; PNG profiles use original 4×2 cards
covering all selected color models, filters, palette/tRNS and split/empty IDAT.
Each source has three pages with extractable text, vectors and image placements.
Reorder selects [2,0,1], split [1], duplicate [1,1,0]. Combine imports mixed page2
(PNG and JPEG), an independent PNG page1, then appends an authored font/PNG page.
It exercises four distinct copied/registered base-image identities, scoped names,
independent subset-font sources and ordinary Save inventory integration.

Query `embedding=full|subset`, `compressed=true` and `asyncSave=true` select fixed
font/source encoding and actual awaited destination Save. All source reader/stream
scopes end first. Describe returns detached output length and reader geometry/text,
not pixels, rendered visibility, serialized-resource counts or observed pass-through.
There is no async ImportPages claim. Source recipe code is
[PageImportSample.Images.cs](../../samples/OpenNetPdf.Samples.Web/PageImportSample.Images.cs).

ImageLimit expects only ImportPages/PDF-080/MaxImages for a two-image mixed source
and cap one. ImageDecodeLimit expects only MaxLifetimeImageDecodedBytes with
one byte of destination allowance for RGBA validation. Unexpected failures and
cancellation propagate; partial output is never returned. PNG processing allowance
is monotone and includes repeated/mask validation and failed attempts. JPEG copying
does not decode pixels. Source image/mask/decoded quotas remain independent.

Images retain admitted encoded payloads, Filter/DecodeParms and typed soft-mask
edges; Length is rebuilt. Duplicate pages reuse source image/mask identities inside
the batch. Ordinary image validators run even for declared unused XObjects;
unsupported Forms and semantic profiles refuse. There is no decoded-pixel cache,
resampling, color-management or broad arbitrary-PDF claim.

Image recipes cap source/output at 262,144/1,048,576 bytes, selected pages at three
per import, target pages/fonts/base images at four, indirect/closure objects at128,
reference depth32, copied payload1MiB, owner storage64MiB, work32million/operation
and128million/lifetime, content131,072/stream and4MiB lifetime. Destination PNG
processing caps at131,072 bytes. Font/asset input caps at65,536 bytes each. PNG
dimension64/pixels4096/chunks64/decoded16384/inflated32768 and source mask/image
resource counts four remain finite. Fixed source slabs plus 1MiB output slab and
detached response can coexist pending collection; these logical bounds do not
measure physical peak memory. Existing codec host restrictions remain.

Deferred image checks include API/build, all selected profiles/filters/masks,
identity reuse/cross-source names, exact limits/rollback, same-source disposal,
sync/async Save and reader compatibility, HTTP/output/rendering and measurements.

The sample uses RequestAborted and fixed response filenames with no-store/nosniff.
Source/output caps are 65,536/262,144 bytes. Both owners allow three pages and 32
indirect objects; each has 16 MiB accounted storage, two million work per operation,
twenty million lifetime work and a 30-second deadline. Import caps three selected
pages, 65,536 copied payload bytes, 32 closure objects and reference depth 16.
The quota action reduces only MaxPagesPerImport to two. The complete helper states
additional finite parser/content limits. The source slab plus output slab and
detached response can retain 589,824 hosting bytes pending collection, in addition
to library budgets; this is not a measured process or managed-heap maximum.
The small geometry literal also remains resident as a fixed private array.

## Vector/text/font closure recipes

The same `/features/PDF-020` page adds `TextFull` and `TextSubset` (three pages
selected `[2,0,1]`), `TextFullSplit` and `TextSubsetSplit` (page 2 only), and
`TextCombine` (three independent sources, each with its own `/F1`). Append
`asyncSave=true` for genuine awaited destination Save, or `compressed=true` on
Full/Subset/Combine for fixed Flate-encoded source content. Import remains
synchronous. Each source contains transformed/clipped paths and text on pages
0/2, a vector-only page 1, and a shared font between pages 0/2. The combined
recipe imports subset/Full/subset families from separate disposed sources.

The helper uses the existing fixed licensed 46,016-byte ABeeZee resource, without
a hash gate. Full and subset source modes are ordinary public registration/Save
recipes. The import implementation copies an independently owned closed graph,
keyed by effective live source object number and generation within each call.
Duplicate target pages retain shared copied resources within that call. Separate
calls can duplicate resource data. Every indirect reference is remapped when Save
assigns destination object numbers; page-tree Parent/Kids/Count are rebuilt.
Names are preserved as decoded bytes and emitted with PDF escapes; string bytes
are emitted as hexadecimal. Raw content is never searched/replaced or rebuilt
from extracted text. Supported original content/ToUnicode filter streams retain
their encoded bytes. FontFile2 and CID-to-GID map streams normalize to independently
owned admitted decoded bytes; their normalized lengths are explicit.

Every declared font receives width and ToUnicode admission plus supported typed
font/descriptor/encoding/program checks, even when unused. The existing sfnt
directory/checksum/table/glyph graph/cmap/name/embedding-rights validator runs
without metrics estimation: already-subset programs need no H glyph. PDF widths
and ToUnicode remain independent of TrueType advances/Unicode cmap. Identity-H/
CIDFontType2 supports bounded explicit or Identity CID-to-GID maps; shown Identity
CIDs must be in the program's glyph range. Missing map tails select `.notdef`.
For the untagged Identity profile emitted by MuPDF, the Type0 font and descriptor
can use the embedded program's full name while the descendant uses its PostScript
name. Both names must match the embedded TrueType name table. This profile can
omit `CapHeight`. Import preserves the embedded program, glyph mapping, and widths.
Supported simple TrueType rendering currently uses explicit WinAnsi/MacRoman or
admitted bounded Differences resolved through actual post names/supported standard
names. Symbolic/default, StandardEncoding, MacExpert and unresolved naming profiles
remain incomplete and explicitly refused. Missing embedded programs and unsupported
embedding rights are refused; full no-subsetting programs may be copied unchanged,
but tagged subset programs with no-subsetting rights are refused.

Existing subset programs retain their data and encoding/map consistency. Colliding
six-letter subset tags are replaced consistently in copied BaseFont/FontName fields
for distinct families, without rewriting their already-embedded program-internal
names. Newly authored subsets reserve tags against copied families too. Resource
dictionaries stay scoped, so separate sources using `/F1` do not overwrite each
other. No global resource merge or raw content rewrite occurs.

These text recipes use independent 262,144-byte source and 1,048,576-byte output
caps; detached output is bounded by that output cap. Target/source limits include
four pages/fonts, 128 indirect/closure objects, 32 reference levels, 64 MiB accounted
storage, 32 million operation work and 128 million lifetime work, 131,072 bytes per
stream, four MiB lifetime content processing and 30-second deadlines. Import copied
payload is one MiB per call, including names/strings, retained stream bytes and
additional renamed names. Temporary/staged arrays and old/new inventories consume
storage separately. The helper states remaining finite parser/registration limits.
Logical budgets are not measured heap/CPU claims. Source stability is the caller's
responsibility throughout import; no source owner, parser or byte alias survives
successful publication.

Authored pages can coexist with copied pages. Vector commands appended internally
to a copied page serialize after its original content streams. Adding new authored
font/image resources onto a copied page awaits the later typed stamping/resource
binding scope; current public import supplies no imported-page builder handle.
Copied content is not silently discarded or resource names merged to simulate that
capability. No image/alpha closure, Form XObjects, annotations/actions/forms,
signature preservation, arbitrary filters/resources or async import are claimed.

Deferred checks: API/build compatibility, nearest inheritance and optional box
defaults, explicit box preservation, fractional decimal round trips, rotation
normalization, sync/async reader and Save parity, geometry and selection order, duplicate
page identity, no partial append on later failure, exact quota origin, disposal
independence, source guard/cleanup/cancellation behavior, HTTP results, output
validity, full/subset font admission and rendering, widths/encoding/ToUnicode/CID
map independence, tag collisions and scoped resource names, ordered content-stream
preservation and allocation/performance measurements. No test or measurement is claimed.


## Sharing, repeated import and refusal recipes

I16-05 is implemented — verification deferred. The same `#sharing-refusals`
section preserves existing duplicate-page and independent-source combine recipes,
and adds `ReimportCombined`: combined mixed JPEG/PNG/mask and subset-font pages
are saved, reopened, reordered into a fresh builder, then saved with awaited IO.
Renamed PDF subset tags retain their validated base identity while embedded
program names remain unchanged. Sources end before each destination Save.
Downloads do not establish private object counts, byte sharing or memory savings.

`LatePayloadRefusal` starts with a 400 × 500 destination page. The fixed selection
contains a blank source page followed by a JPEG-bearing page, with MaxCopiedBytes=1.
Only ImportPages/PDF-080/MaxCopiedBytes is caught. Destination Save/Open then
reports expected and observed retained page count/box; it is descriptive metadata,
not independent or executed atomicity proof. The route returns JSON/422, not PDF.
Source/output slabs are 262,144/1,048,576 bytes with independent owner/parser caps.

`UnsupportedRelationship` selects fixed signature certification permissions,
AcroForm or Annots dictionaries. A normal, bounded PDF envelope is authored from
fixed literals in a nonexpanding 65,536-byte slab. Expected refusal is
UnsupportedFeature at Open, before import. There is no signature authentication,
general signature detection or claim that malformed inputs were validated.
Unexpected errors/cancellation propagate. The repeated-import route can retain a
1 MiB combined buffer, 1 MiB destination slab and detached response simultaneously;
parser/builder and assets are additional bounded state. All routes use fixed
filenames, no-store/nosniff, RequestAborted and terminal disposal.

Deferred: compile/HTTP behavior, repeated subset-tag/resource mapping and shared
identities, unsupported relationship taxonomy, late failure rollback and quotas,
source independence, output/extraction/render compatibility and measurements.


## Awaited import

The `#async-import` section and `AsyncImport` handler use OpenAsync,
ImportPagesAsync, source disposal, then SaveAsync. Presets reuse the fixed image
list with Full/Subset fonts and reorder/split/duplicate selections. The separate
source generator still prepares its fixture with synchronous Save; the consumer
recipe uses awaited library source reads/import. Normal Stream positioning is
permitted because there is no SeekAsync; it does not permit synchronous byte reads
or a sync parser fallback. Existing image owner/slab/response limits apply.
`AsyncImportLimit` catches only ImportPagesAsync/PDF-080/MaxPagesPerImport, or the
selected destination MaxLifetimeImageDecodedBytes limit. Core/source integration
is implemented — broader verification deferred. The ledger records current
builds and exercised public workflows; exhaustive cancellation/fault/cleanup,
rendering, interoperability and performance evidence remains pending.


## Explicit nonseekable scratch-to-import workflow

I21-WEB-SPOOL-IMPORT-01 is implemented — verification deferred. The same page's
`#scratch-import` section calls the existing public async scratch/reader/import/
Save boundaries in one consumer workflow. A fixed mixed subset-font/JPEG/PNG
source is wrapped as nonseekable input. That wrapper refuses synchronous reads
and forwards bounded ReadAsync calls. OpenAsync receives an explicit private
sample in-memory factory; default Core nonseekable behavior is unchanged.
ImportPagesAsync copies [2,0,1], then the reader-owned scratch lease and original
input close before destination SaveAsync. This adds no new Core API/provider.

Input/scratch grants cap at 65,536 bytes; the factory grants exactly the requested
fixed capacity, uses a nonexpanding MemoryStream, and caps its logical array plus
bookkeeping at 67,648 bytes. Source preparation has a separate 262,144-byte slab;
output slab/response detachment each cap at 1 MiB. Existing independent image,
font, parser/builder, copied-closure, storage, work and deadline caps apply. This
is not a host-wide or concurrent aggregate reservation, a physical-memory result,
a production storage recommendation, filesystem fallback or secure deletion claim.
Source generation uses sync Save separately from the awaited consumer workflow.

`ScratchImportLimit` grants one byte and catches only
OpenAsync/PDF-080/MaxScratchBytes; no PDF is published on refusal. Unexpected
exceptions and request cancellation propagate; headers/filenames match the other
fixed import routes. The ledger records selected async-only/nonseekable workflow
tests. Remaining checks include exhaustive short reads and exact N/N+1 probes,
source/lease failure cleanup, import ownership, quotas/cancellation,
interoperability/rendering and representative allocation/CPU.
