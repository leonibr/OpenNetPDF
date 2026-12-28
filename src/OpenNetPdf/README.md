# OpenNetPdf

See [units and paper sizes](../../docs/guides/r1-guide.md#units-and-paper-sizes) for `PdfLength` and `PdfPageSize`. Run the conversion tests from the repository root with `dotnet test -c Release tests/OpenNetPdf.Tests.Core --filter FullyQualifiedName~PdfLengthTests`.

The selected R1 Flate/PNG paths use a bounded managed codec on .NET 10, with no
library-imposed OS, architecture, RID or exact-runtime-patch gate. The initial
package is `OpenNetPdf` `0.1.0-alpha.1`; current acceptance, actual checks and known
excluded APIs are in the [R1 guide](../../docs/guides/r1-guide.md)
and [codec portability notes](../../docs/guides/codec-hosts.md).
Later-train platform-codec paths retain their separate legacy restrictions.

I58-01 adds read-only `PdfSignatureInspector.Inspect/InspectAsync` for referenced
AcroForm/catalog signatures in admitted historical views, physical definition
identity, exact byte-range/exclusion facts and direct lexical Contents coverage.
Every input uses one immutable snapshot with a matching explicit scratch factory,
shared source guard, authentication and resource budget. Signed Open/import/rewrite
restrictions remain; CMS is NotEvaluated in Core. Existing reader token/reference
limits and the field walk's depth64 can refuse earlier than inspection ceilings.
The optional Signatures package consumes the private guarded bridge for selected
CMS integrity. See [26 inventory journeys/17 controls](../../docs/guides/signature-inventory.md)
and [22 integrity journeys/15 controls](../../docs/guides/signature-integrity.md).
Implemented — verification deferred; no trust, revocation, trusted-time,
modification-policy or PAdES acceptance claim.

I54-01/02/03 add opt-in `PdfSaveOptions.Linearization` for selected clear or R6-protected authored
and native pages, advanced resources, forms, navigation, structure and catalogs.
Bounded memory or explicit external scratch stages actual typed producers once;
frozen layout emits page/shared/Info and actual catalog-family hints, with two
classic xrefs without seeking caller output. The reader accepts their
validated base pair as one revision, preserving ordinary history/security guards.
Detached reports describe actual offsets/passes/scratch use; ordinary handles
survive repeated saves. R6 and selected lossless/lossy optimization combinations
share the actual pre-pass layout baseline, protected hint/anchor payloads and
physical stream census. Implemented — verification deferred; no Annex F,
progressive-viewer, interoperability or performance claim. See [usage and limits](../../docs/guides/linearization.md).

I53-01/02 add explicit `PdfSaveOptions.LossyImages` pixel bounds for selected opaque
8-bit DeviceGray/DeviceRGB authored and copied sampled/PNG/JPEG images. Integer box sampling
reduces resolution; existing Flate supplies save-local replacements only for
smaller complete emitted bodies. Sync/async output, lossless/encryption coexistence
and detached reports retain original handles for a later ordinary save. Other
color/mask/identity/codec profiles are preserved; copied wrappers/predictors and
shared resources use frozen typed overlays, including encryption/lossless coexistence.
Implemented — verification deferred; no fidelity or performance claim. See the
[38 journeys/30 controls](../../docs/guides/lossy-optimization.md).

The optional Rendering package now consumes Core's original-source page execution
under the exclusive document guard. Gray/RGB paths and simple embedded TrueType
fills are **implemented — verification deferred** with true sync/async source
acquisition, finite limits and explicit unsupported-visible-semantics failures.
Core retains zero external package references. See [rendering usage and limits](../../docs/guides/rendering.md).

I47-03 connects composite metric facts, lazy vertical-role acquisition and exact
indirect-font bindings while preserving PDF widths. Rendering consumes modes0–7;
structural Open admission of valid text clipping does not enable unsupported
clipping observations in extraction/import/edit/asset consumers. Named direct
binding, Standard14 source-metric and encoding/profile holds remain explicit.

I47-02 acquires bounded original-source Gray/RGB image planes through existing
raw/Flate/predictor/JPEG decoders and releases them after the renderer callback.
Structural Open/Render admit native stencils, keys, explicit/soft masks and
applicable Matte without widening other consumers' closed preservation/edit
profiles. Source and canonical decoded production both count toward limits.

For JPEG inputs of at least 4 KiB with a codec scratch limit of at least 64 KiB,
the decoder builds an eight-bit prefix table for each Huffman table in use.
Each lookup table adds 1,024 bytes of entries plus array overhead to accounted
scratch. Longer codes and ambiguous prefixes use the canonical decoder.
Lookahead stops before an FF byte so normal stuffing, padding and restart
checks still apply. The [rendering benchmark](../../tests/integration/LazyContent/README.md#jpeg-entropy-and-transparency-trials)
covers both decoding and compositing.
The benchmark covers selected gallery inputs. Broader image conformance is tracked in the shared rendering guide.

I47-04A retains actual calibrated/default/Indexed source descriptors and bounded
parameter/lookup payloads through guarded painting, with sync/async reacquisition
and q/Q intent/color preservation. Graphics performs conversion at actual paint;
Core does not acquire a renderer dependency. I47-05 retains guard-owned ICC and
function programs over actual acquired payloads, including encoded table slices
and iterative sampled/stitching graphs. Rendering/Graphics execute actual ICC,
tint and expanded-base Indexed Matte conversion. Explicit ICC supplies CMYK;
unprofiled CMYK remains unsupported. Both `/render/color` and `/render/icc` are
implemented with verification deferred. No color/output check has run.

AcroForm inventory and structural authoring are **implemented — verification deferred**.
`PdfDocument.GetForm`/`GetFormAsync` and builder `GetForm` return detached typed
fields, hierarchy and widgets. `SetForm(PdfFormDefinition?)` atomically replaces
authored text, checkbox/radio/pushbutton, combo/list, inert rich-text and unsigned
signature structures; null removes the authored form. Text/choice defaults use an
explicit same-builder Full/basic font. Checkbox/radio AP streams are empty state
placeholders until explicitly filled or regenerated. `FillForm` and
`RegenerateFormAppearances` now atomically publish fixed-size plain-text values,
all-widget N/R/D artwork and owned font resources. Native Tx designs retain
admitted geometry/resources; canonical redesign requires explicit permission.
Actual TrueType/CFF ink bounds govern fit. Full/basic visible ASCII and widgetless
Unicode are implemented — verification deferred. I29-backed fixed multiline,
Arabic/CJK/fallback/spans, LTR comb and restricted proven auto-size now share
atomic AP, CID replay and actual subset closure. Multiline/contextual size-zero
layout remains a required pending extension; joining comb, VT/FF and advanced
CFF shaping refuse explicitly. Checkbox/radio typed fills now atomically publish
exact V/AS, complete generated/reused state artwork and detached snapshots while
retaining Opt/DV/export identities. Combo/list fills now use exact display-value
and V/I/TI domains, actual visible selected rows and per-widget N/R/D publication;
empty values do not leave stale artwork. Rich AP uses actual admitted faces,
sizes/colors/baselines/decorations and consistent V/RV/DS; push captions and
neutral unsigned boxes are generated without actions/signing. These profiles
are implemented — verification deferred; see [appearances](../../docs/guides/form-appearances.md).
`FlattenForm` selectively regenerates or deliberately copies normal artwork to
ordinary page content, with Screen/Print handling and explicit data remove/retain
reports. Painted AP/font resources stay owned through later Fill/SetForm/page
edits. Native independent-empty-ancestor semantics and flattened-stamp occurrence
editing remain explicit boundaries. See [flattening](../../docs/guides/form-flattening.md).
Native password V/DV and rich XML/style are redacted in public snapshots, including
an explicit RichTextRedacted flag. Original private data remains in preserved PDFs.
Native assembly supports explicit import prefixes, representable repeated pages,
page edits, retained widgetless fields and whole-form replacement/removal; strict
partial-field/ordinal-button/unsafe-scaling refusals remain. See the
[form contracts and demos](../../docs/guides/forms.md).
Reader/builder `ExportFormData`/`ExportFormDataAsync` stream current values as FDF
or XFDF with explicit password/NoExport/value-less omissions and preflight limits.
These exports and FDF/XFDF `ImportFormData`/`ImportFormDataAsync` are **implemented —
verification deferred**. Both imports map exact typed targets under one atomic AP
transaction and close owned sources before publication. XFDF adds bounded strict
XML/encoding/namespaces and preserves the closed rich-body profile; executable,
external and XFA packet roles refuse. See [interchange](../../docs/guides/form-data.md).

Text notes and owned popups are **implemented — verification deferred** through
reader/builder `GetAnnotations`, reader `GetAnnotationsAsync` and builder
`AddAnnotation`/`ReplaceAnnotation`/`RemoveAnnotation`. One ordered page sequence
preserves Link/Widget/Text/Popup slots across native import, edits and saves.
Canonical notes paint seven vector icons; comments and rich XML remain inert
metadata, and native viewer fallback is explicit. Fixed-view page scaling,
ownership, locks, topology, OC and finite quotas bind. Styled link transforms are
integrated with explicit nonuniform scalar-style limits. Highlight also has typed inventory,
actual Multiply/opacity polygon APs, whole replacement/removal, raw native quad/AP
preservation and page/import/save lifecycle. Underline, StrikeOut and Squiggly
also have actual oriented stroke/wave APs and complete selected lifecycle paths.
Missing/unmatched usable normal AP refuses nonidentity line-markup scaling;
unchanged native fallback remains admitted.
Ink is also implemented with independent native paths, actual round-cap/join
solid/dashed APs, atomic replacement/removal and selected page/import/save paths;
zero border width paints no ink. The same fallback/style scaling holds apply.
Line authoring/native inventory, all ten vector endings, explicit interior fills,
replacement/removal and page/import/save paths are implemented with verification
deferred. Native leader/caption and raw ending facts remain distinct from actual
APs; private RD and affected scaling retain named holds. See
[lines and endings](../../docs/guides/annotation-lines.md).
See [notes and popups](../../docs/guides/annotations.md).
See [text markup](../../docs/guides/annotation-markup.md).
Square/Circle and Polygon/PolyLine are also implemented with verification
deferred: real bounded rectangle/ellipse and closed/open vector APs, typed native
metadata, replacement/removal and selected import/page/save lifecycle. See
[shapes](../../docs/guides/annotation-shapes.md) and
[paths](../../docs/guides/annotation-paths.md) for fallback,
style, effect and editing boundaries.
Supplied text/image Stamp annotations are implemented with verification deferred:
actual shaped glyph recordings or uniformly contained images, fourteen standard
names, independent AP font/image lifetimes and selected native/import/page/save
lifecycle. No comment-to-caption inference, text autofit or host resource lookup.
See [annotation stamps](../../docs/guides/annotation-stamps.md).
Common annotation removal/replacement retires newly unreachable Native/Popup/AP
objects and exact font/image uses against surviving page/form/link/flattened
roots. Replacement keeps the main annotation identity; page-removal refunds and
disposal share its ownership accounting. Shared payload floors, registered source
handles and imported metadata keep their disclosed accounting. Implemented with
verification deferred; see [resource lifetimes](../../docs/guides/annotation-retirement.md).
Styled links and annotation-index edits are also implemented with verification
deferred: five real border APs, single navigation ownership, native style/quad
transforms and basic SetPageLinks compatibility. Nonuniform nonzero scalar styles
retain an explicit boundary. See
[styled links](../../docs/guides/annotation-links.md).

Page-associated logical structure is **implemented — verification deferred**:
actual element/MCID authoring, reader/builder inventory, bounded native topology/
RoleMap/IDTree/ParentTree validation, canonical import and sync/async save.
Stored MarkInfo flags remain claims; structure does not establish PDF/UA or
accessibility. Direct associated edits, automatic stream relocation, unsupported
stream/attribute owners and human semantic authoring retain explicit boundaries.
See [structure foundation](../../docs/guides/structure.md).
Detached snapshots also expose bounded `ValidateSemantics` advisories for missing
authored language and Figure/Formula alternatives, with deterministic issue codes,
snapshot-local indices and explicit truncation. They do not diagnose rejected native
structure or establish PDF/UA. Implemented — verification deferred; see
[semantic advisories](../../docs/guides/structure-semantic-validation.md).
After importing tagged pages, `PdfDocumentBuilder.GetStructureElementHandle` maps
an exact element in that builder's current snapshot to a live handle for existing
semantic setters. Every builder mutation invalidates the snapshot, so reacquire it
before resolving another element; foreign/stale snapshots and elements from another
snapshot are rejected. This narrow path does not promise general import preservation.
`PdfDocument.ValidateStructure` and `ValidateStructureAsync` aggregate fixed
unsupported terminal-role/cyclic-mapping findings in element preorder, then the
safely classifiable page-content and ordinary Form-stream MCID/MCR relationships,
followed by ordered ParentTree and IDTree findings. The four content codes are
`UnassociatedPageMarkedContent`, `UnobservedPageMcr`,
`UnassociatedStreamMarkedContent` and `UnobservedStreamMcr`. They retain validated
MCIDs, page indices where applicable and a bounded expected element index for an
unobserved stream MCR, without exposing stream identity. Reports are bounded by
`MaxStructureInspectionIssues` while retaining an exact total and truncation flag.
Malformed or otherwise unsafe later relationships discard earlier findings and
return only the fixed refusal. Existing `GetStructure` throwing behavior remains
unchanged, and inspection never exposes parser messages or partial snapshots.
Each unsupported terminal structure role or cyclic role mapping returns
`UnsupportedStructureRole` with only that element's snapshot-local preorder
index. Inspection continues only through role-independent validation. If later
attribute validation depends on unresolved role meaning, a generic refusal
discards the role report; malformed role-map entries and other unsupported
profiles also remain generic.
See [source inspection](../../docs/guides/structure-source-inspection.md).
Annotation and whole image/completed-group relationships are also implemented
through the three AssociateStructure operations, actual OBJR/scalar inverse and
rendering witnesses, source-independent repeated import and frozen save plans.
See [whole-object structure](../../docs/guides/structure-objects.md).
Ordinary Form-stream MCIDs are also implemented with verification deferred:
group recording BeginStructure/EndStructure, actual single-invocation ownership,
native stream-local inverses and source-independent import/save/page lifecycle.
Unplaced groups cannot produce snapshots or save. See
[Form-stream structure](../../docs/guides/structure-streams.md).
Native appearance-stream MCIDs are implemented with verification deferred,
including all N/R/D/raw states, optional exact StmOwn, observable annotation-slot
ownership and source-independent import/save. See
[appearance-stream structure](../../docs/guides/structure-appearances.md).
Explicit partial/repeated structure assembly and associated page removal are
implemented with verification deferred. Opt-in projection retains hierarchy
metadata/stable handles, remaps actual domains and prunes excluded unused resource
bindings from recorded execution facts. Defaults remain closed-component/refuse.
See [structure assembly](../../docs/guides/structure-assembly.md).
Native standard Layout/List/Table attributes and classes are implemented with
verification deferred: detached stored/effective values and provenance, exact
ClassMap/A/C/R preservation, header dependency closure, semantic ancestor revision
updates and frozen sync/async save. Previously stale metadata cannot become current
as a side effect of revision increment. Human attribute repair is not exposed.
See [structure attributes](../../docs/guides/structure-attributes.md).

Selected attachment inventory is implemented with verification deferred:
`PdfDocument.GetAttachments` and `GetAttachmentsAsync` return detached metadata
with separate original, Unicode, display and suggested filenames. Inspection
validates bounded metadata/filter declarations without decoding payloads, opening
paths or expanding archives. Native untouched revisions preserve admitted data;
page import does not implicitly merge catalog attachments.
`CopyAttachmentTo`/`CopyAttachmentToAsync` now stream decoded files to explicit
caller-owned destinations, enforcing declared Size/MD5, strict EOF and finite
decoded/ratio/aggregate/lifetime limits. Failed attempts retain consumed usage;
partial output must be discarded. No implicit paths or archive expansion. These
APIs are implemented with verification deferred, under existing ordinary-filter
host restrictions. Builder `AddAttachment`/`AddAttachmentAsync`, inventory/copy and
`RemoveAttachment` are also implemented: bounded owned chunks, explicit input
ownership, atomic publication, safe authored basenames and PDF1.7 serialization.
Removing current reachability does not promise secure erasure. Selected collections
now provide detached GetPortfolio/Async and atomic builder Set/Get, eight field
kinds, exact decimal/date/text values, prefixes, bounded sort/view/initial hints
and native preservation. Removing Collection retains attachments; removing an
initial member stages container fallback. Schema-less/private/derived CI projection,
attachment import and other associated-file owner profiles remain named follow-ups;
the scoped widgeted Text sanitizer accepts one `/AF` owner with a bounded set of
distinct catalog aliases. See the
[attachment guide](../../docs/guides/attachments.md).

The current .NET 10 core writes fresh classic-xref PDF 1.7 documents with selected
vector/text, Full/Subset static TrueType, selected CFF1 Full fonts, JPEG/PNG
resources, page assembly/editing,
opaque text layers and six standard information fields. Its bounded reader supports
classic/stream xref, compressed object values, latest incremental/hybrid inspection
and selected text extraction/search. New deliveries are implemented with verification
deferred; this is limited content support, not a general PDF engine.

Encryption, arbitrary rewriting/repair, XMP and unselected font/image profiles remain
outside these delivered contracts. Selected incremental writing is implemented
with verification deferred; see the revision guide below.
Use the [consumer guide index](../../docs/guides/README.md) for
current scoped recipes and the ledger for
delivery state; historical evidence is not a claim that new paths were checked.

```csharp
using OpenNetPdf;

using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
{
    MaxPages = 10,
    MaxDocumentInfoBytes = 4096
});
builder.AddPage(PdfPageSize.Letter);
builder.AddPage(new PdfPageSize(300, 400));
builder.SetDocumentInfo(new PdfDocumentInfo
{
    Title = "AΩ😀",
    Author = "Ashley Marques",
    Subject = "Blank pages",
    Keywords = "sample,pages",
    Creator = "Sample application",
    Producer = ""
});
using var output = new MemoryStream();
var saved = builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 16_384 });
output.Position = 0;
PdfDocumentInfo? info;
PdfPageInfo first;
using (var reader = PdfDocument.Open(output, new PdfOpenOptions
{
    MaxInputBytes = 16_384,
    MaxPages = 10,
    MaxDocumentInfoBytes = 4096
}))
{
    first = reader.GetPageInfo(0);
    info = reader.GetDocumentInfo();
}
// first and info are immutable detached values and remain usable here.
```

Pass a cancellation token to metadata, Save, Open and read operations when running
inside a request. Operations on the same owner must not overlap. Streams remain
open by default; set LeaveOpen=false to transfer cleanup responsibility. The builder
has no parsed-document Save API: regeneration creates a separate builder and output.

`SaveAsync` now participates in the selected resource-bearing workflows, including
Full/Subset fonts, JPEG/PNG, imported pages, text layers and None/Flate output options.
The earlier blank-only I21 candidate restriction is historical. The
[stream workflow guide](../../docs/guides/stream-workflows.md)
shows sync, awaited and explicit-scratch ownership, source disposal and repeated
Save. Implementation and parity verification remain deferred. Failed writes may
leave invalid partial output; publish only after successful completion and cleanup.

`EmbedTrueTypeFontAsync(Stream, PdfFontOptions?, CancellationToken)` uses bounded
awaited source reads for the selected static TrueType policy. Pending font state
remains private through validation and owned cleanup. Async APIs retain operation
guards across awaits; async naming does not relax resource limits or supported
profiles. Logical accounting is not a measured physical-memory guarantee.

The reader resolves each inheritable MediaBox, Resources and Rotate independently
from the nearest ancestor. Leaf declarations override ancestry; dictionary null means
absent. Selected inherited geometry, cardinal rotation and scoped vector/text/font/
image resources are admitted by the page-import contract. Fresh blank pages use
positive integral dimensions no greater than 14400 points; selected page resizing
and imported geometry have their own documented bounds. See
[page editing](../../docs/guides/page-editing.md) and
[page import](../../docs/guides/page-import.md).

Info supports Title, Author, Subject, Keywords, Creator, Producer, CreationDate
and ModificationDate. Null Info means absent. A non-null all-null value means
a present empty dictionary. Null fields are omitted. Empty text stays empty.
The writer emits text in UTF-16BE with a BOM. The reader also accepts
PDFDocEncoding and the supported PDF 2.0 inspection path accepts UTF-8 with a BOM.
Undefined byte values, language escapes and custom fields remain unsupported.

Dates are optional ASCII PDF date strings, such as `D:20261227030857+00'00'`
or `D:202612`. The modification field uses the PDF key `/ModDate`. The writer
does not supply defaults or convert time zones. Invalid date syntax raises
`ArgumentException` on the setter. To copy Info when building a new document,
pass `source.GetDocumentInfo(token)` to `builder.SetDocumentInfo`. Page import
does not copy document metadata. XMP remains a separate store.

The page reader tolerates a direct catalog `/Info` dictionary containing just a
`/Producer` string, as emitted by MuPDF. The trailer `/Info` entry supplies the
metadata returned by `GetDocumentInfo`.

On write, MaxDocumentInfoBytes counts the two-byte BOM plus two bytes per
UTF-16 code unit for each text field and one byte per date character.
Title AΩ😀 therefore costs 10 bytes. On read, the limit applies separately
to encoded bytes and decoded UTF-16 storage across all fields. Work, storage, token, collection, traversal and output quotas
also apply. Invalid setter Unicode raises ArgumentException(info); reader malformed
values raise PdfException(MalformedInput). Inspect Code, FeatureId, Operation and
LimitName for public failures; exception messages do not contain PDF text.

Vector streams can be saved with `new PdfSaveOptions { ContentCompression =
PdfContentCompression.Flate }`; the default is `None`. Blank pages retain their
existing representation and allocate no codec. Compressed writing makes two
sequential encoding passes, so a36-byte drawing consumes72 lifetime content bytes.
The reader accepts a single plain FlateDecode member, including absent/empty
DecodeParms or Predictor1. TIFF Predictor2 supports packed depths1/2/4/8/16 and
positive component/column counts within the copied `MaxPredictorRowBytes` limit
(default1MiB). It admits two row buffers, accounts inflated and reconstructed
bytes separately, and preserves unused padding bits. PNG Predictor10–15 accepts
all five row tags, including mixed tags, at every supported depth and component
stride. Previous rows contain reconstructed bytes; packed padding is retained.
PNG inflated byte accounting includes tags, while reconstructed accounting does
not: a tagged36-byte row consumes37+36 lifetime bytes. Ordered ASCIIHexDecode,
ASCII85Decode and FlateDecode chains use a flat scheduler with bounded intermediate
buffers. Every intermediate output and predictor inflated/reconstructed output
counts toward lifetime limits; no image or raw-decoder API is exposed.

This bounded R1 increment uses the [managed portable codec](../../docs/guides/codec-hosts.md)
on .NET 10, without a library-imposed OS, architecture, RID or exact-runtime-patch
gate. Actual execution coverage remains explicit in the ledger; uncompressed
operation retains its existing behavior. Invalid encoded data is MalformedInput;
trailing encoded bytes or a second member are refused rather than silently ignored.
Codec reservations are logical accounting, not a process-memory or CPU-time cap.

See the [shared web sample](../../samples/OpenNetPdf.Samples.Web/README.md),
I04 contract, and
bounded codec handoff.
Accepted measurements and examples make no physical peak-memory or throughput
guarantee. The shared PDF-002 sample demonstrates the accepted bounded Flate/predictor subset.

The reader recognizes ASCIIHexDecode with PDF whitespace,
case-insensitive digits, required > marker and odd-nibble low-zero padding. Invalid
digits or a missing marker are malformed; nonwhite trailing data and nonnull ASCII
parameters are unsupported. The native-free stage feeds the shared vector grammar,
charges actual decoded and lifetime bytes, and retains encoded-origin diagnostics.
ASCII85Decode additionally supports checked big-endian full tuples, boundary z,
partial groups padded with u, required ~> and the same PDF whitespace/trailing policy.
Tuple overflow, a single final digit and z inside a group are malformed. Actual
emitted bytes are charged individually, including zero and partial groups, and
separate stream decodes retain lifetime charges. MaxFilterChainLength is copied
and must be positive (default4). Ordered filter arrays may use a caller-raised finite
limit within work and storage budgets; driving does not recurse through upstream
stages. An empty filter array means unfiltered content. DecodeParms arrays must
align with filter slots and contain dictionaries or null; ASCII dictionaries remain
unsupported. All simultaneously active codecs and predictor rows are admitted
before allocation, and upstream completion and leftover bytes are checked.
No public raw decoder or ASCII writer option is exposed. Native-free ASCII decoding
does not select the Flate runtime restriction.

## Full static TrueType and printable Latin

Register a bounded static TrueType program with `EmbedTrueTypeFont` and use its opaque,
owner-bound font with `DrawText`. The verified unchanged fixture is ABeeZee-Regular.ttf
from googlefonts/abeezee commit b9bd3f3522d91aca81eb668f56d40c2c62a90125; retain its
OFL1.1/copyright/RFN notice when distributing the unmodified program. Embedding rights
(fsType) validation and redistribution license obligations are distinct. Generic supported
font policies validate complete tables/glyph graphs and derive metrics; there is no font
hash whitelist or caller-supplied trusted descriptor.

```csharp
using var source = File.OpenRead("ABeeZee-Regular.ttf");
using var output = new MemoryStream(new byte[262144], writable: true);
output.SetLength(0);
using var builder = PdfDocumentBuilder.Create();
var font = builder.EmbedTrueTypeFont(source,
    new PdfFontOptions { LeaveOpen = true }, cancellationToken);
var page = builder.AddPage(PdfPageSize.Letter);
page.DrawText(font, "H A!", 40m, 700m, 8m, cancellationToken);
builder.Save(output, new PdfSaveOptions
{
    ContentCompression = PdfContentCompression.None,
    MaxOutputBytes = 262144,
    LeaveOpen = true
}, cancellationToken);
// Dispose builder and owned wrappers before returning detached output bytes.
```

The contract accepts U+0020–U+007E only, with proportional advances and typed BE16 hex
codes, full unchanged font program,95 widths/CID mapping/ToUnicode and font resource
sharing across pages. It honors the current transform/clip while isolating text state
from following vectors. None/Flate page content uses the same bounded byte partitions;
font/map/CMap streams are initially unfiltered. Registration copies/owns the program;
caller arrays cannot mutate later output. Registered-unused/empty text preserves no-font
blank/vector output. No stream/path is retained by the font after registration.

Unsupported Unicode/control/surrogate/missing requested glyph and unavailable metric
policies refuse rather than silently substituting. Full embedding has no subset prefix;
no shaping, fallback, layout/kerning or WOFF/WOFF2 support is claimed by this writing subset.
The H descriptor estimator supports its declared straight on-curve simple-glyph policy,
not a general hinting/font renderer. Owner/scalar/path/reentry/cancellation and finite
input/table/glyph/font/text/storage/work/content/object/output limits apply. Requests
pass their exact token through registration, DrawText and Save; expected exceptions
expose Code/FeatureId/Operation/LimitName without PDF/font text in messages.

Ordinary builder defaults retain128MiB logical accounted storage,10M work per operation
and100M lifetime work. Logical reservations, caller buffers, process-wide allocated-byte
deltas, managed heap estimates and process observations are distinct; none proves true
physical peak or private work counts. The [shared demo](../../samples/OpenNetPdf.Samples.Web/README.md)
includes actual owned browser font loading and separately labeled offline PDF previews,
full metrics/embedding reviews
and seven-profile accounting.
These limited contracts do not imply complete broad font/text feature coverage.

## Explicit bounded font subsetting (implementation; verification deferred)

`PdfFontOptions.EmbeddingMode` selects immutable per-registration Full (default)
or Subset behavior through `PdfFontEmbeddingMode`. Subset has finite byte/depth/edge
options and admits only the explicit static TrueType table/version profile and
embedding rights. Original GIDs, glyph zero, composite dependencies and complete
hmtx metrics survive; unused outlines are removed and only shown ASCII codes enter
the rebuilt cmap. Head/hhea/maxp/name/post/OS2 fields and product checksums follow
the current Architect policy. No arbitrary glyph IDs, shaping or font fallback.

Each Save builds a bounded immutable program before output, uses it for count and
emission, then clears per-save plans under the operation guard. Original fonts and
committed commands remain unchanged. Sync/async Save share the candidate; no subset
cache or successful-looking Full fallback is used. Naming/rights and resource limits
remain explicit. This source work is unverified: it does not establish output
compatibility, memory/CPU savings, physical peak bounds or complete font support.
See [usage](../../docs/guides/font-subsetting.md) and the shared
PDF-012 section. Automated checks remain deferred under the execution policy.

## Text measurement and optional paragraph layout — verification deferred

`PdfDocumentBuilder.MeasureText(font, text, fontSize, cancellationToken)` returns
detached Advance/Ascent/Descent values for the current supported font repertoire.
It uses actual serialized font metrics under owner/work/deadline guards and adds
no page commands or subset glyph selections. Full/Subset share the metric contract.

The optional `OpenNetPdf.Layout` project consumes this public seam for bounded
immutable paragraph plans, whole-word wrapping, hard lines, spacing, pagination
and emission through public Core APIs. Table/report plans also consume guarded,
nonmutating `GetImageInfo(image, cancellationToken)` for detached pixel dimensions;
it validates owner affinity without exposing image buffers or committing use.
Core has no dependency on Layout and gains no package references. See
[paragraph usage](../../docs/guides/paragraph-layout.md),
[table/report usage](../../docs/guides/table-reports.md) and
`/features/PDF-011` in the shared sample. All new measurement/layout behavior
is implemented with compilation, correctness, output and performance verification
deferred; no typographic, ink-containment or transactional-emission claim is made.

## PNG images and alpha — implemented, verification deferred

`AddPng`/`AddPngAsync` register bounded 8-bit noninterlaced gray, RGB, indexed,
gray-alpha and RGBA inputs, including the selected palette/transparency-key cases.
Registration owns normalized color and optional straight-alpha planes. `DrawImage`
reuses the owner-bound handle; Save emits its color/soft-mask family together.
`PdfSaveOptions.ImageCompression` selects None or Flate independently of page
`ContentCompression`; JPEG remains DCT pass-through. Reader paths admit the
selected raw/filtered image and mask profile without retaining decoded pixels.

Finite PNG input/chunk/dimension/pixel/inflated/decoded limits combine with builder
storage/work/lifetime decoded limits. Reader mask-resource and decoded-byte limits
remain independent. Other bit depths, Adam7, ICC, APNG and unsupported metadata
refuse; there is no general color-management or advanced-transparency claim.
Compilation, decoding/integrity, masks, ownership, cancellation, reader/output
compatibility, HTTP, rendering and measurements are deferred. See
[PNG usage and limitations](../../docs/guides/png-images.md) and
the shared `/features/PDF-014/png` sample.

## Page import, geometry and embedded fonts — verification deferred

`PdfDocumentBuilder.ImportPages(source, pageIndexes, options, cancellationToken)`
copies an ordered selection, including duplicates, into independently owned
destination pages. One call stages its whole append before publication. Source
document and stream may be disposed after successful import and before Save.
Splitting uses separate destination builders with different selections.

Current import copies selected vector/text streams and admitted embedded TrueType
font resources, including Full and already-subset programs. It preserves scoped
resource names, ordered streams, independent PDF widths/ToUnicode/encoding/GID
maps and source-disposal independence. Every declared font requires an admitted
embedded program and rights validation, including unused fonts. Simple-font
support uses explicit WinAnsi/MacRoman and admitted Differences; symbolic/default,
MacExpert, named StandardEncoding and unresolved glyph-name profiles refuse.
Type0 support is Identity-H/CIDFontType2 with admitted glyph mappings. Existing
subsets retain their glyph IDs/programs rather than being subset again.

Copied admitted content/ToUnicode streams retain their original encoded bytes,
Filter and DecodeParms. Save's ContentCompression selects newly authored page
content; ImageCompression selects newly authored PNG planes. These options do
not promise that every stream in the output uses None or Flate. Import still
validates the supported stream profile and budgets before retaining those bytes.

Blankness is determined structurally when relevant. Import preserves nonzero/fractional boxes,
nearest inherited MediaBox/CropBox/rotation, and explicit leaf Bleed/Trim/Art boxes.
Absent CropBox defaults to MediaBox; other optional boxes default to CropBox.
Rotation is an integer multiple of 90, normalized modulo 360 without changing
coordinates. Finite coordinates remain bounded to [-14400,14400] with positive
extents. UserUnit and unknown geometry semantics refuse; authored AddPage keeps
its existing zero-origin integral profile. Sync/async reader and Save paths share
the geometry contract. Empty text extraction is not blankness proof.
Selected JPEG/PNG image closure, soft-mask references and shared image identities
are copied with their admitted encoded bytes. Decoded PNG planes and masks consume
the destination lifetime decoded-image budget; JPEG import does not decode pixels.
Broader resource relationships remain follow-on work. ImportPagesAsync provides
awaited source parsing/copying/decoding for the same selected closure, with both
owner guards held through terminal cleanup and atomic publication. Ordinary Stream
positioning is permitted; source byte reads use ReadAsync. Sources may be disposed
after successful import, before Save. Verification remains deferred.
It does not authenticate or preserve signatures.

Structural editing is implemented — verification deferred. ReorderPages requires an exact permutation;
InsertPage adds an integral-size blank page at a current index. Existing drawing
handles retain page identity across both operations. SetPageRotation sets absolute
normalized quarter turns; SetPageCropBox accepts a contained box or null to clear
it. Crop clips without erasing content. RemovePage invalidates that page's drawing
handles, prunes unreachable imported objects and excludes unused authored resources;
registered fonts/images remain reusable. ResizePage supports BoxOnly and ScaleContent,
fractional dimensions, explicit subsidiary boxes and one composed page transform.
Sync/async Save emits raw scale wrapper streams around the ordered contents.
These authored APIs are not verified. See
[page editing](../../docs/guides/page-editing.md).

`PdfImportOptions` bounds selected pages, copied bytes, closure objects, traversal
depth and deadline alongside independent source and destination owner budgets.
Do not change or dispose the external source stream during import. No source
stream position restoration or transactional external Save is promised.
Compilation, ownership/atomicity/failure/quota/cancellation behavior, output,
HTTP and performance checks remain deferred. See the same app's
`/features/PDF-020` and [usage example](../../docs/guides/page-import.md).

## Bounded text extraction and detached literal search (I12 candidate)

The implemented I12 candidate adds `PdfDocument.GetPageText` and detached
`PdfPageText.FindText`. Independent functional and collector correctness reviews
are recorded; complete I12 acceptance and official measurement remain pending.
Use these bounded contracts rather than assuming arbitrary PDF text compatibility.

```csharp
PdfPageText text;
using (var source = File.OpenRead("fixed-input.pdf"))
using (var document = PdfDocument.Open(source,
    new PdfOpenOptions { MaxInputBytes = 262144, LeaveOpen = true }, cancellationToken))
    text = document.GetPageText(0, new PdfTextExtractionOptions
    {
        MaxTextCodeUnits = 65536,
        MaxGlyphs = 10000
    }, cancellationToken);
var matches = text.FindText("ABA", new PdfTextSearchOptions
{
    MaxQueryCodeUnits = 16,
    MaxMatches = 100,
    MaxWork = 100000,
    MaxAccountedStorageBytes = 1048576
}, cancellationToken);
// text and matches are detached; their use does not read the disposed source.
```

Supported font resources are Simple TrueType one-byte codes and Type0 Identity-H
with CIDFontType2, declared widths/descriptor metrics and the closed ToUnicode
mapping grammar. Unicode destinations may contain ligatures, surrogate pairs or
empty mappings. Ordered content streams are byte-concatenated and decoded on
demand; every GetPageText call reparses and consumes the document's shared lifetime
work/decode budget. Nested/repeated FormType1 appearances use bounded iterative
frames; absent Form resources fall back to root-page resources. Cycles and
unsupported font/operator/mapping kinds refuse with typed errors.

Glyph records preserve UTF-16 spans, character codes, baselines, advance vectors,
four metric corners and available source provenance. Metrics describe declared
width/ascent/descent, not painted ink or visibility. Search is ordinal,
case-sensitive UTF-16 matching, includes overlaps and associates matches with
contributing glyph spans/quads. No Unicode normalization, inferred separators,
words/lines/reading order, regex, OCR, shaping or layout is provided. Added character
spacing and TJ adjustments affect advances without widening metric quads. Word
spacing applies to simple one-byte code32, not Identity-H two-byte0032.

Copied finite extraction/search options bound output, mappings, Form traversal,
work, storage and deadlines. Failure does not expose a partial result. Source
ownership, exact cancellation token, reentry and cleanup policies remain explicit.
Logical reservations, detached caller retention, process-wide allocation, global
managed heap estimates and process observations are distinct; no physical-peak or
private-counter claim follows. See the operator/encoding matrix,
functional review,
collector review
and [shared PDF030 sample](../../samples/OpenNetPdf.Samples.Web/README.md).


## Opaque text overlays and underlays

I18-01/02 are implemented — verification deferred. AddTextStamp uses current
page indexes, target-owned fonts and immutable copied PdfTextStampOptions with
Overlay/Underlay, baseline/size/rotation and solid RGB channels. Cardinal matrices
are exact; noncardinal rotation coefficients round once to six places, midpoint
to even. Text remains in the approved printable-Latin font repertoire, with
conservative metric-corner coordinate admission. No opacity or redaction is implied.

Underlays execute in call order, then the entire isolated original content block,
then overlays in call order. Later ordinary drawing remains in the original block;
optional page scaling encloses the full sequence. Imported names stay scoped and
typed stamp-font bindings avoid collisions. Subset planning includes stamp glyphs.
Removal/disposal clear layer aliases; registered fonts remain independently owned.
Save/SaveAsync share the frame/resource inventory. Stamp/scale frames remain raw;
ordinary authored content/image compression and copied stream encodings retain
their documented semantics. MaxStampsPerPage defaults to1024 alongside combined
command/depth/byte/object/storage/work/text limits. No-stamp pages keep their prior
framing. See [text stamps](../../docs/guides/text-stamps.md).
Compilation, isolation/order/resource/rotation/limit/failure behavior, output,
HTTP, rendering and measurements remain unverified.


## Shared import limits

ImportPages/ImportPagesAsync have one fixed shared context from guarded entry
through terminal cleanup and atomic publication. Work10M, accepted decoded-stage
bytes512 MiB, expanded PNG plane pixels100M, live logical source+destination
storage128 MiB, full scratch grants512 MiB and at most30 seconds apply alongside
tighter existing owner/import limits. Owner quotas precede shared refusal for the
same debit. Actual source retention includes image/mask categories; decoder output
is admitted before forwarding, repeat decode counts again, and encoded JPEG pass-
through is not pixel expansion. Font validation participates. Cleanup detaches
observations without disposing/refunding borrowed source ownership. No shared
context escapes into imported graphs or later eager Save. New shared refusals use
AggregateWork, AggregateDecodedBytes, AggregateDecodedPixels,
AggregateAccountedStorageBytes and AggregateScratchBytes at the actual import
operation; deadline uses Deadline. Implementation is verification deferred.
See [budget semantics](../../docs/guides/import-budgets.md).

## Incremental revisions — implemented, verification deferred

`PdfRevisionWriter.Save/SaveAsync` copy the complete original prefix into a fresh
destination and append a planned classic, stream or hybrid revision. Typed
`PdfRevisionChanges` select original page indices for rotation/removal and an
explicit complete supported-Info replacement or clearing. Compressed targets
receive ordinary overrides; source IDs require a caller-supplied changed second
identifier. The source is never edited. There is no in-place editor API.

`InspectSignatureImpact/InspectSignatureImpactAsync` inspect effective and
historical structural signature relationships. Signature presence or incomplete
relevant inspection refuses Save before output; this does not verify cryptography,
trust or authorization. No signed-change override exists. Ordinary unsupported
semantic structures remain unsupported despite original-byte preservation.

Source and revision limits share the tighter storage/work/deadline caps. Changes,
output size and copy work are admitted before writes; later I/O/cancellation faults
can leave invalid partial output to discard. Async and explicit caller scratch
retain ownership through awaited cleanup. Page removal and Info clearing preserve
old bytes and are not redaction, sanitization or space reclamation. See the
[revision recipes](../../docs/guides/incremental-revisions.md)
for bounded sync/async/scratch use, save reports, repeated revisions and remaining
verification. No output, interoperability or performance result is claimed.

## Explicit audited recovery — implemented, verification deferred

`PdfDocument.OpenRecovered/OpenRecoveredAsync` require one named
`PdfRecoveryOptions` case. Ordinary Open remains strict. The selected repairs are
an otherwise valid final startxref operand within 64 bytes and an exact
nineteen-byte classic in-use row missing one leading zero. Damaged candidates are
limited to the documented single-classic-revision profile, with finite scan,
candidate, repair, storage, work and deadline limits. Cases are never chained.

The immutable RecoveryReport records physical repair spans and interpretations.
Frozen descriptors retain that interpretation through later lazy reads, and page
text/search results carry its provenance. Reports remain readable after disposal;
copied strings alone cannot preserve provenance. Repaired readers support inspection
and extraction, while ordinary import refuses before staging. Explicit recovery
of a strictly valid source reports zero repairs and retains normal consumer use.

Candidate ambiguity, unapproved damage and detected or indeterminate signature
impact refuse publication. Recovery does not establish original conformance,
intended meaning, authenticity or cryptographic validity. Source bytes are never
rewritten. Async recovery uses awaited reads/cleanup and the existing explicitly
selected scratch policy for nonseekable input. See the fixed
[strict/recovery recipes](../../docs/guides/recovery.md), limits
and unsupported cases. Runtime correctness, ownership, parity and performance
verification remain deferred.

## Managed filters and declaration inspection — verification deferred

Selected RunLength and LZW decoding is integrated through sync/async content,
text/Form/CMap/font, xref/object-stream and PNG plane/mask consumers. LZW supports
EarlyChange0/1 and the documented packed TIFF2/PNG10–15 predictors. Ordered chains
retain stage/intermediate/work/storage limits and terminal framing validation.
Newly authored streams still use the existing None/Flate options. Import retains
admitted original encodings, including font programs and glyph maps; temporary
decoded font validation storage is released before publication.

`PdfDocument.InspectStreamFeatures/InspectStreamFeaturesAsync` expose bounded
effective stream-header and direct Catalog extension declarations without decoding
unknown ordinary payloads. Reports state completeness and uninspected counts;
RequireComplete refuses incomplete inspection. Raw names are immutable byte
snapshots, and parameter presence does not establish supported semantics. DCT is
structural JPEG support only; other declared undecoded codecs remain explicit.
Unknown vendor extensions are inspectable declarations and still refuse ordinary
semantic operations. These APIs add no PDF2 or vendor-profile implementation.
See [additional filter recipes](../../docs/guides/additional-filters.md)
for fixed consumer workflows, strict subset boundaries and deferred verification.

## Versions, compatibility sections and Unicode Info — verification deferred

`PdfDocument.InspectVersion` and `InspectVersionAsync` return immutable header,
latest Catalog and effective-version facts. An uninspected Catalog leaves the
effective version and extension presence unknown. `GetVersionInfo` exposes these
facts from an opened reader. Ordinary strict Open admits selected PDF1.4–1.7
constructs, including their actual minimum-edition checks. Fresh output remains
PDF1.7; typed incremental revisions retain the source prefix and declarations.
Damaged recovery retains its narrower PDF1.7 profile.

BX/EX sections balance across ordered page contents, with independent Form
boundaries and finite depth, operand and diagnostic limits. Known operators keep
their validation; ignored unknown operators produce immutable compatibility
reports and partial interpretation. Import and revision refuse those opaque
semantics before mutation or output. A compatibility section alone does not
grant permission to discard unsupported behavior.

`InspectDocumentInfo` and `InspectDocumentInfoAsync` separately inspect six Info
fields, including strict BOM UTF-8 under an effective PDF2 declaration. They
report metadata-stream presence without decoding XMP or choosing precedence.
Encoded bytes and returned UTF-16 storage have separate field-budget checks.
This read-only surface does not add ordinary PDF2 Open or a PDF2 writer.
See [version and preservation recipes](../../docs/guides/version-preservation.md)
for sync, awaited and explicit-scratch workflows, exact refusals and limits.
Implementation and sample integration are complete; verification remains deferred.

## Static OpenType and collection faces — verification deferred

`EmbedOpenTypeFont` / `EmbedOpenTypeFontAsync` register selected static sfnt
fonts. `EmbedOpenTypeCollectionFont` / `EmbedOpenTypeCollectionFontAsync` require
an explicit TTC/OTC face index and retain an independently owned reconstructed
program. Collection input and selected-program limits are separate; callers
can close registration sources before drawing or saving.

The selected CFF profile is name-keyed CFF1/Type2 with 1000 units per em and the
default-equivalent matrix, Full embedding only. It uses Type1/FontFile3 OpenType,
one-byte printable Basic Latin codes, explicit glyph names and ToUnicode, and
requires PDF1.6 semantics. Every glyph program is validated, including its exact
horizontal advance. CFF subsetting, CID-keyed CFF, CFF2, variable fonts and WOFF
remain unsupported. Selected static glyf collection faces retain the existing
Full/eligible Subset contract and two-byte text encoding.

The same font handles feed drawing, stamps, optional layout, repeated sync/async
Save, reading, import and typed revision preservation. Repeated reader/import
validation consumes work again; its runtime and allocation costs are unmeasured.
See [OpenType recipes](../../docs/guides/opentype-fonts.md) for
the selected structures, rights, ownership and quotas. Core and sample source
are integrated; no fixture admission, rendering or performance check has run.

## Latin and Arabic shaping — verification deferred

ShapeText returns an immutable owned run with original UTF16 source spans and
design-unit glyph metrics. MeasureShapedText and DrawShapedText consume that run;
committed draws retain independent snapshots after result disposal. Selected
static-glyf Latin LTR and Arabic RTL profiles include actual bounded OpenType
substitution/positioning and Arabic joining. No normalization or implicit fallback
is performed. Eligible legacy font handles receive temporary Unicode admission
without changing their ordinary ASCII metrics.

Shaped resources use explicit CID/GID maps, actual hmtx widths, truthful partial
ToUnicode and whole-run ActualText. Sync/async save/read/extraction/search and
eager import preserve logical text with conservative many-to-many geometry.
Full/Subset plans retain actual painted GIDs, composite closure and required
descriptor witnesses. Reusable opaque shaped stamps preserve color/layer/rotation,
snapshot lifetimes and logical mapping through page edits, removal, rewrite and
typed revisions. See
[shaping recipes](../../docs/guides/shaping.md).
These paths have not been built, executed, rendered or measured.

## Mixed bidi paragraphs and named horizontal CJK — verification deferred

ShapeParagraph uses Unicode17 bidi/grapheme data, explicit font/profile spans and
mandatory or caller-specified line ends. Owned results expose logical source spans,
scalar levels, visual run indices and final glyph origins in1000-em units.
MeasureShapedParagraph uses actual line metrics; DrawShapedParagraph commits the
complete multi-font snapshot atomically. Logical controls are preserved, including
controls-only paragraphs with no glyph/font resource. There is no implicit wrapping,
normalization, fallback or host-font lookup.

The selected Latin/Arabic, Japanese, Simplified Chinese and Korean profiles use
validated static-glyf programs. Generic Unicode Full/Subset plans, explicit CID maps
and whole-paragraph ActualText support sync/async save/read/search/import and
source disposal. The same [Typography sample](../../docs/guides/typography.md)
uses licensed fixed fonts and explicit Subset for CJK. Explicit FallbackFonts are
tried in caller order for entire shaping contexts, using one shared trial/work/storage
budget. Every candidate is admitted before trials; malformed fonts, rights failures,
cancellation, deadlines and limits abort. Only missing glyphs or unsupported required
font semantics permit trying the next candidate. Runs report actual selected fonts,
candidate indices, primary failure reasons and selected-font metrics. No base/mark or
joining context is split across fonts. GetParagraphLineBreaks returns detached
immutable UTF-16 opportunities and mandatory flags using Unicode17 UAX14 default
rules. It shares builder work/storage/input/lifetime/deadline limits and does not
perform wrapping, tailoring or hyphen insertion. ShapeParagraph separately enforces
grapheme/cluster/joining boundaries. AddShapedParagraphStamp retains the complete
multi-font snapshot for overlay/underlay, rotation and opaque solid-color stamping
on current original-page coordinates. Result disposal does not invalidate committed
stamps; repeated save/subset/read/import/removal and existing typed revisions use
those retained resources. Verification is deferred for all new paragraph behavior.

## Native color resources — verification deferred

I34-01 through I34-15 are implemented with their shared Web consumers. The
following APIs describe native PDF resources; they do not run a color-management
module or return converted pixels.

| Consumer need | API and selected scope |
| --- | --- |
| Device color | `GetDeviceColorSpace` returns same-owner Gray/RGB/CMYK handles; `SetFillColor`/`SetStrokeColor` select matching component values; CMYK convenience setters are also available |
| Calibrated descriptors | `AddCalGray`, `AddCalRgb` and `AddLab` retain explicit white point, gamma, matrix and component ranges |
| ICC profiles | `RegisterIccProfile[Async]` owns bounded bytes; `AddIccBased` binds the profile and a selected alternate; v2/v4 matrix/TRC, LUT8/LUT16 and selected v4 mAB/mBA models are admitted |
| Palettes and samples | `AddIndexed` owns an exact lookup; `AddSampledImage` owns packed rows and optional separate alpha; `WithImageColorSpace` adds a binding while sharing immutable image payloads |
| Spot and process inks | `AddSeparation` and `AddDeviceN` retain native tint functions; DeviceN attributes include NChannel Colorants, Process and MixingHints |
| Rendering state | `SetRenderingIntent` selects one of four PDF intent names; `SetOverprint` records stroke/fill flags and mode0/1 without resetting unrelated transparency |
| Lexical device defaults | `SetDefaultColorSpaces` atomically replaces a same-arity map before authored content; native source scopes and copied-page stamp defaults remain preserved |
| Groups and patterns | Explicit blending/shading color handles take precedence over legacy enums; masks own exact-arity backdrops; selected shading/mesh and uncolored-pattern bindings retain their native components |
| Output-intent declarations | `AddOutputIntent` appends an ordered `PdfX`, `PdfA1` or `PdfE1` declaration with an owned same-builder printer/destination profile; `PdfImportOptions.OutputIntents` explicitly selects `PreserveCompatible` or `Ignore` |

Color handles belong to one live builder. Component arrays must match the
selected arity and authored ranges; Indexed drawing values are integral indices.
Source values retain their original representation and native interpretation.
Profiles, palettes, names, function data and sampled rows have explicit finite
color/image/storage/work/lifetime budgets. Native save/import/removal paths retain
their ownership and source-close contracts. Every such path remains unverified.

ICC source-paint capability is distinct from destination/inverse capability.
Forward-only profiles do not establish a blending space or printer target.
Different ICCBased bindings retain distinct array objects; compatible stream
variants can share the same owned profile bytes. Optional alternates keep their
own native meaning. Registration never invokes an OS profile provider, registry,
network lookup, device calibration or local gamut/tint transform.

```csharp
var cmyk = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token);
page.SetFillColor(cmyk, new decimal[] { 0m, .7m, 0m, .2m }, token);
page.SetRenderingIntent(PdfRenderingIntent.RelativeColorimetric, token);
page.SetOverprint(new PdfOverprintOptions
{
    Stroking = true, Nonstroking = true, Mode = 1
}, token);
```

The snippet assumes an existing builder/page and cancellation token. It records
state for subsequent drawing. Mode1's special treatment of zero components
applies under PDF's device-CMYK conditions; it is not general ink simulation.
Uncolored pattern cells reject color-changing state. `DecodeImage` retains its
separate selected codec/color contract and does not convert these native bindings.

Output intents and the combined preservation journey are implemented with their
shared Web consumers; executable verification remains deferred.
Authored declarations require a nonblank identifier and Info. Import preserves
the ordered compatible list by default: an empty destination adopts it, while an
incompatible list refuses before publication. Explicit `Ignore` drops imported
catalog declarations while keeping profiles required by painting. Comparison uses
the admitted text, profile bytes and effective alternate, without a registry
lookup or color transform. Source external declarations can remain unresolved;
neither subtype names nor profiles establish whole-document standards compliance.
See the [native color guide](../../docs/guides/native-color.md)
for bounded examples and status ledger
for current delivery state. No print-conformance or rendered-fidelity claim is made.

## Alpha, blend states, groups and masks — verification deferred

Pages support selected stroke/fill alpha, AIS, text knockout, explicit Gray/RGB
colors and page blending space, plus all sixteen standard PDF blend modes.
SetTransparency replaces the selected state; null restores opaque Normal with
no graphics-state mask. q/Q restores it alongside colors. Sparse source ExtGState
entries update their declared values. Blend arrays select the first recognized
mode, with Normal when none is recognized; an unknown single mode is unsupported.
Opaque text stamps explicitly establish their state.

These paths include sync/async save, structural reading and extraction with
finite state/work/storage limits. They delegate compositing to the PDF consumer;
no pixel calculation, calibrated color or visibility guarantee is claimed.
Immutable reusable transparency groups support nesting, affine placement and all
isolation/knockout combinations. Alpha and Gray/RGB Luminosity group masks retain
captured CTM and backdrop semantics; mask-source text is validated but excluded
from page extraction. PNG image masks retain their precedence. Graph import,
copied opaque stamps, geometry edits and existing typed revisions preserve the
selected transparency resources. See
[transparency recipes](../../docs/guides/transparency.md).

## Native patterns, gradients and functions — verification deferred

Colored/uncolored tiling supports all three TilingTypes, explicit bounds/steps/
matrices and Gray/RGB components. Native functions0/2/3 support axial/radial,
multiple-stop, sampled/function-based, Gouraud and Coons/tensor shadings. Raw sample
and mesh data, source function arrays, native interpolation and extension semantics
are preserved. Functions are resources rather than a local evaluator; Core does
not enumerate tiles, tessellate meshes or allocate a raster.

Pattern matrices bind to lexical initial space; direct shading uses the current
CTM. q/Q retains brush/color state. Uncolored cells enforce transitive color-free
dependencies. Pattern-cell text is validated and suppressed from extraction;
pattern-painted page text remains page text. Selected source admission, sync/async
serialization and graph copies enforce finite resource/data/depth/work/storage
caps. These contracts are implemented in source and remain unverified.

The scope-preserving resize/stamp/revision journey is source-integrated. An
original-content Form retains lexical resources and pattern coordinates while
the enclosing scale covers both stamp layers. Bounded decoding, reachable-object
numbering and candidate geometry/resource admission are integrated in sync/async
paths. Runtime correctness and output fidelity remain unverified.
Calculator functions, other color spaces, stencil authoring and renderer budgets
remain explicit extensions. See [patterns and gradients](../../docs/guides/patterns-and-gradients.md).

## Image samples — verification deferred

`DecodeImage` and `DecodeImageAsync` stream canonical unsigned asset samples to a
caller destination. Baseline JPEG now performs actual entropy decoding, integer
IDCT and deterministic nearest-neighbour upsampling; existing sampled PNG planes
retain their selected alpha. Baseline JPEG registration remains structural-only.
Sample output is headerless, interleaved Gray/RGB with optional alpha last; it is
not a page renderer or a color-managed bitmap. Work, scratch, image/row/output
and lifetime limits share owner accounting; output failure may leave a prefix.
Other advanced codec integrations remain in progress. See
[codec consumers and sample format](../../docs/guides/image-codecs.md).

Selected progressive JPEG, native CCITT1-D/mixed/Group4 and classic TIFF
raw/PackBits/LZW/fax paths are also integrated with verification deferred.
`AddTiff`/`AddTiffAsync` require explicit pageIndex and decode selected strips,
tiles, planar samples, palette, orientation and unassociated alpha into ordinary
PDF image planes. Packed Gray and16-bit Gray/RGB source images retain actual
precision;16-bit PDF images require1.5. Authored BlackIs1 fax compensation uses
Decode[1,0]. JP2/JBIG2 and further codec profiles remain in progress.

## XMP packets — implemented, verification deferred

`SetXmpMetadata(ReadOnlyMemory<byte>?, token)` validates and owns a copy of the
packet. Null removes XMP; empty bytes are invalid XML. `GetXmpMetadata(token)` and
`GetXmpMetadataAsync(token)` return detached decoded packet bytes, or null when
absent. Admitted UTF-8/UTF-16 encodings, comments, whitespace, processing
instructions and unknown inert properties keep their exact bytes. The library
does not interpret RDF properties or execute stylesheets, entities or resolvers.

```csharp
byte[]? packet = await source.GetXmpMetadataAsync(token);
destination.SetXmpMetadata(packet, token);
```

The snippet assumes existing document/builder owners. Ordinary page import does
not merge document metadata; choose XMP and `PdfDocumentInfo` explicitly. Removing
XMP leaves Info independent. Metadata-date precedence is an application
interpretation rule; getters report their actual stores without reconciliation.

`MaxXmpBytes`, `MaxXmpCharacters`, `MaxXmpDepth`, `MaxXmpNodes` and
`MaxXmpAttributes` operate alongside storage, work, lifetime and deadline budgets.
DTD/entity admission is refused, and source/filter reads have true async paths.
Native save/revision preservation and refusal/cleanup behavior remain unverified.
See the [shared XMP demo and deferred checks](../../docs/guides/navigation-xmp.md).

## Destinations, labels, bookmarks and links — verification deferred

`SetNamedDestinations`, `SetPageLabels`, `SetBookmarks` and `SetPageLinks` stage
owned navigation values. `GetNavigation` on a builder or `GetNavigation`/`Async`
on a document returns detached read-only snapshots. Local page indices resolve
to stable page identities: reorder follows targets rather than their old indices.
Create named destinations before setting bookmarks/links that use their names.

Destinations cover XYZ, Fit, FitH, FitV, FitR, FitB, FitBH and FitBV with finite
coordinates and kind-specific null semantics. Explicit labels preserve their
displayed values across edits, with positive Int64 numbering. PDF letters repeat
one letter (`Z`, `AA`, `BB`), rather than spreadsheet numbering. Without explicit
labels, decimal labels follow current page positions.

Bookmarks support grouping, hierarchy, expanded state and RGB/bold/italic style.
Links admit local direct/named destinations and inert ASCII HTTP/HTTPS/mailto URI
values under the selected grammar. Reading, writing or creating targets never
executes an action. Native supported borders, highlights and appearance Forms
remain separate from semantic snapshots. ScaleContent transforms rectangles,
target coordinates and native QuadPoints atomically; null coordinates, fit modes
and zoom retain their meanings.

```csharp
var report = await destination.ImportPagesWithNavigationAsync(source,
    new[] { 1, 0, 1 },
    new PdfNavigationImportOptions { DestinationNamePrefix = "source/" },
    cancellationToken: token);
```

The snippet assumes existing source and destination owners. Prefixes concatenate
literally; collisions and missing selected targets refuse before publication.
Explicit `DropReferences` permits documented losses with bounded snapshot paths
and reasons. Reports preserve each page occurrence, actual name mappings and
requested omissions. A repeated page's self-links follow that occurrence;
document names/bookmarks and other-page references choose the first occurrence.
Page import does not merge document Info/XMP.

Default page removal refuses retained incoming references. The navigation-aware
removal overload can explicitly drop them and return a loss report; affected
bookmark containers retain their children. Incremental revision preserves native
untouched navigation and refuses affected removals it cannot remap before writing.
No new signed/encrypted editing permission is implied.

`MaxNavigationNodes`, `MaxNavigationDepth`, `MaxNavigationTextBytes` and
`MaxLinksPerPage` combine with storage, work, lifetime and cancellation/deadline
budgets, including both owners and reports during import. These APIs and the
[six shared web workflows](../../docs/guides/navigation-xmp.md)
are source-integrated; runtime correctness, native output, interoperability and
performance remain unverified.


Selected encrypted reading (I55-01/02/03) is implemented — verification deferred.
`PdfOpenOptions` accepts explicit credentials for the selected PDF 1.7 ADBE EL8
Standard Security V5/R6 AESV3 profile; absent credentials try only the empty user
password. Successful Open authenticates and owns a bounded decryption context
for ordinary strings, streams and object-stream containers. `GetSecurityInfo`
returns nonsecret security facts; document Info is acquired during Open and read
from its cache. Direct trailer Encrypt and bounded ordinary indirect crypt-filter
metadata are admitted. Key/permission integrity, finite password rounds, decrypted
bytes, storage, work, cancellation and secret cleanup remain binding. Identity/named Crypt,
clear/encrypted metadata, actual EF/EFF dispatch and keyed inspectors use the same
owned context. Descriptor binding precedes key reuse; it is not a document signature.
Opt-in historical R5/EL3 uses its actual single-SHA256 protocol and warning;
I55-04A adds authorized page/navigation/attachment imports with independently owned plaintext encoded streams and retained declared/effective permission intersections. GetAuthorizationInfo returns detached facts; payload exports remain guarded after source closure. I55-04B implements category-safe edits, current old-handle guards and staged alias-safe plaintext retirement. I55-04C permits explicit per-save clear rewrite only when every effective permission is unrestricted and attaches detached Security facts. Clear rewrite without consent and restricted clear output still refuse. See the [52 reader journeys/14 controls plus18 import journeys/10 controls](../../docs/guides/encrypted-reading.md).

I56-01 adds opt-in `PdfSaveOptions.Encryption` for ordinary R6/AESV3 AES-256 rewrite, including ordinary strings, streams, metadata and embedded files. Each save uses fresh secrets and IVs, finite crypto/resource limits, shared password preparation and a private generated Owner credential unless explicitly supplied. Actual encrypted saves attach detached `EncryptedSecurity` facts; clear and encrypted report branches are exclusive. I56-02 adds restricted/mixed-origin output with default retained declarations, normalized effective-rights subset checks, a private generated Owner and no known-Owner bypass; sticky authorization survives removal. Legacy/public-key writing and incremental encrypted save remain separate scope. Implemented — verification deferred; no cryptographic correctness, interoperability or performance claim. See the [35 encrypted-writing journeys/29 controls](../../docs/guides/security-writing.md).
No crypto, fixture construction, Open/render or automated verification ran.

## Sanitization integration

Sanitization is an optional package built on Core's bounded reader and rewrite
primitives; Core does not depend on PdfLibrary.Sanitization. Policy coverage,
resource limits, ownership, report semantics and refusal behavior are documented in
the [Sanitization package README](../OpenNetPdf.Sanitization/README.md). The shared
Web sample demonstrates this package at /features/PDF-054.

## Page preview and deferred validation

For sparse page access, the experimental [on-demand page reader](../../docs/guides/r1-guide.md#experimental-on-demand-page-geometry)
retains the index until disposal or validation. Pair `OpenLazyAsync` with
`GetPageInfoAsync`, or `OpenLazy` with `GetPageInfo`. Page counts and geometry
are provisional until a strict open succeeds. The same reader can
[extract page text](../../docs/guides/r1-guide.md#extract-or-render-one-page)
with `GetPageText` or `GetPageTextAsync`. See the
[page content benchmark](../../tests/integration/LazyContent/README.md) for measurements and test commands.

Use [PdfDocument.OpenPreview or OpenPreviewAsync](../../docs/guides/r1-guide.md#preview-page-geometry)
to inspect page count, boxes and rotation. The reader checks the index,
authenticates the source and walks the complete page tree. The resulting
`PdfDocumentPreview` exposes detached page geometry through `GetPageInfo`.
Content, resources, tagging and catalog features can still fail validation.

Keep the caller-owned readable, seekable stream open and unchanged from position
zero through validation and use of the resulting document. Use `LeaveOpen = true`.
The preview keeps no password. Supply credentials again if needed.
`Validate` or `ValidateAsync` rewinds the stream and runs a full open with the
same limits and fresh counters. Cancellation before the attempt leaves it
available. Once validation starts, even a failure consumes the attempt.
Use `Open` or `OpenAsync` directly when the full document is always needed.

Run these commands from the repository root with the pinned SDK.

```sh
dotnet build src/OpenNetPdf -c Release
dotnet test tests/OpenNetPdf.Tests.Core -c Release --filter FullyQualifiedName~DocumentPreviewTests
dotnet test OpenNetPdf.slnx -c Release
```

For repeated preview reads Core requests optimized JIT compilation for
frequently used reader methods. That adds first-call compilation cost to
applications using those paths. The synchronous preview for an exact
`FileStream` uses a dedicated operation budget. It checks cancellation and
work quotas on each charge, samples the deadline every 64 charges, and
checks the source and deadline around I/O and before publishing the
preview. Custom streams and asynchronous opens retain the general checks.
The preview still traverses the complete page tree.

Each thread that performs synchronous file previews can retain one 4 KiB
lexer buffer. The parser clears the buffer after success or failure and
removes it from the thread-local slot while a preview is using it.

## Experimental forward-only text output

The [SQLite report experiment](../../tests/integration/DatabaseReports/README.md)
uses a separate non-packable Core build with the internal forward text writer
enabled. Its fixed ASCII paragraph layout and font template are experimental.
Build and exercise it using the linked integration instructions. Normal Core
builds exclude the prototype and its test assembly access.
