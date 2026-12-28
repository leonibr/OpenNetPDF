# Content occurrence inventory and editing

The `/content/inspect` shared Web consumer integrates I38-01 occurrence inventory.
Inventory and I38-02/03/04 root text/image/path edits are implemented — verification
deferred. Nested edits and broader lifecycle combinations remain separate outcomes.

One snapshot describes ordinary Text, Image and Path painting occurrences in
expanded execution order. It includes repeated/nested ordinary Form invocations,
invisible text and hidden branches. Shading, state and clipping-only operators
are retained effects rather than selectable paint. A reachable pattern cell,
soft-mask definition or annotation appearance is not an ordinary page occurrence.

The approved inventory API shape is:

```csharp
var snapshot = builder.GetPageContent(0, token);
foreach (var element in snapshot.Elements)
    Console.WriteLine($"{element.Index}: {element.Kind}, {element.Operator}");
```

Each library-created selection privately belongs to its original builder, stable
page and content generation. InvocationPath describes enclosing Form Do operator
ordinals followed by the selected operator ordinal; it is not a writable edit
token. Index belongs to that snapshot. PageIndex records the page index at
inspection. Detached scalar metadata remains readable after mutation/disposal;
that does not make a stale selection usable. Later editing outcomes must enforce
foreign/stale/kind validation at their actual consuming boundaries.

Text is the decoded painted characters for one text-show operation, without
ActualText substitution. Image dimensions are pixel dimensions; other nullable
fields are null. This is neither reading order nor visible-only extraction, OCR
or an editable rendering display list. One TJ array is one text-show occurrence.

The fixed `authored` recipe records text, a PNG, complete painting paths and an
initially hidden branch. It inspects owned memory, saves twice and reopens for
logical-text/graph observations. The `copied` recipe imports an original PDF,
closes its source, then inspects owned content. Its source includes show/quote
operators, invisible text, painted content inside ActualText, images, curves,
multiple subpaths, clipping, repeated/nested Forms and a Contents array with
state continuity. It also imports the reopened ordinary output into another
owner for an inventory. All owners close before metadata is projected.

Original fixtures embed the unchanged licensed ABeeZee font; retain its SIL OFL
notice in `samples/OpenNetPdf.Samples.Web/wwwroot/fonts/abeezee-OFL.txt`. The separate
`inventory-hidden.pdf` source now has an integrated `copied-hidden` journey using
the actual import API. Every inventory recipe also reimports its saved output,
including authored hidden content. These assembly paths are implemented with
verification deferred; the original authored inventory needs no source import.
No Replace/Remove API or fabricated foreign/stale edit control is invoked here.

The consumer uses at most 2 pages, 256 objects, 32 MiB accounted storage per owner,
32M work per operation, 180M lifetime work and 30-second operation deadlines.
Whole requests have 180-second deadlines. Two nonexpanding 1 MiB slabs and one
response array of at most 1 MiB bound output buffers. Imports allow one page,
262,144 copied bytes, 128 closure objects and depth 32. Content decoding and graph,
font/image, Form, glyph, command and lifetime limits remain explicit.

Approved edit limits are 100,000 occurrences, 64 Form levels, 10,000 expanded Form
invocations, 100,000 path segments and 16,777,216 replacement bytes. These do not waive
generic storage/work/output limits. Nested copy-on-write edits and broader
lifecycle combinations remain later I38 outcomes.

Reports contain observations without equality assertions or independent oracles.
Ordinary paint removal is not secure erasure; reusable resources and old revisions
can retain old data. Only offline original byte authoring ran. Compilation, Razor
binding, native occurrence/provenance correctness, selection lifetime, source
independence, quotas/cancellation/cleanup, interoperability and performance checks
remain deferred. No acceptance or broad feature completion is claimed.

## Whole text-show edits

`/content/text` integrates I38-02, implemented — verification deferred.
It selects one complete root-page show, not a substring or reflow region:

```csharp
var snapshot = builder.GetPageContent(0, token);
var show = snapshot.Elements.First(element => element.Kind == PdfContentElementKind.Text);
var report = builder.ReplaceText(show, "Replacement", token);
// Inspect again before another edit; successful publication invalidates old selections.
```

`RemoveText(show, token)` removes selected paint while retaining subsequent text
advancement and state. An empty replacement follows removal semantics. Replacement
uses uniquely mapped existing selected-font printable ASCII codes and actual retained
glyph coverage; it does not embed a new font, guess an encoding or promise arbitrary
Unicode. Different-length replacement must preserve later text positioning. This is
an implementation contract awaiting verification, not a measured result.

The fixed authored and copied Tj/TJ/quote/double-quote/removal journeys import or
embed with actual sync/async APIs, close inputs, edit owned memory synchronously,
save and reopen for text/glyph observations. Before/after snapshots and reopened
glyph coordinates are displayed without assertions. Native source ActualText has
a narrow unsupported control; nested Forms have their own positive journeys below. Foreign selections fail with
ArgumentException(element); successful edits make old same-page selections stale
with InvalidOperationException. Unmapped replacements refuse UnsupportedFeature/
PDF-024 at ReplaceText. Setup stays outside diagnostic catches; unrelated failures,
cancellation and unexpected success propagate.

The one-byte replacement-cap control expects ResourceLimitExceeded/PDF-080,
operation ReplaceText and limit MaxContentEditReplacementBytes. Input import occurs
outside the catch. Empty replacement has its own fixed recipe; neither control
nor recipe has run. Text-clipping source admission is a pending demo boundary,
not a setup failure relabeled as a successful edit refusal.

The same finite builder/reader/import/save limits apply. This journey uses one
nonexpanding 1 MiB output slab plus a response array; requests have 180-second deadlines.
The demo is unexecuted and does not establish reflow or secure erasure.

### Text edits on structure pages

The `/content/text?handler=TaggedStructure` journey demonstrates the narrow
PDF-055 extensions. On a page containing structure content or object associations,
`ReplaceText` and `RemoveText` may edit a current root-page text selection in either
of two proven profiles:

- The selected show is inside exactly one page MCID with exactly one matching
  structure MCR owner, and no ActualText scope. Only that show operand changes;
  the MCID, MCR owner and ParentTree relationship remain in place.
- The selected show is outside every MCID and ActualText scope. Replacement text
  remains untagged and is not added to the structure tree.

The existing bounded rewrite traversal stages the full candidate before
publication. ActualText, nested or ambiguous content, stamps, non-text edits,
missing or duplicate MCR ownership, and any profile whose association cannot be
proven remain refused in these page-root profiles. Tagged ordinary Form streams
use the separate bounded profile in [tagged-form-content-edits.md](tagged-form-content-edits.md).
The sample replaces and removes both associated and unassociated text, saves/reopens each output, compares structure relationships,
and checks that structure inspection reports no ParentTree issues. This does not
promise reflow, semantic suitability of replacement wording, or accessibility
conformance. An edit that cannot establish the association must fail before
publishing a candidate.

The fixed demo builds a tagged page with one page MCID, one ActualText-protected
show, an unassociated root show and a nested Form show. It imports with
closed-component structure preservation, replaces and removes the MCID-associated
and unassociated shows, then reopens and reports unchanged MCR ownership and
ParentTree inspection. Separate controls confirm ActualText and page-root
nested-text refusals. The output is illustrative and has not been rendered or checked against
an independent PDF implementation.

Native edits stage a new independently owned content stream and replace only the
selected page's Contents reference; other stream uses remain intact. Authored edits
stage a new basic text run and serialize the retained show rewrite through the
existing sync/awaited async/compressed paths. Publication follows all candidate
checks. Quote spacing/line movement and original post-show matrix positioning are
preserved by contract; nonfinite or unrepresentable compensation refuses explicitly.
ActualText, MCID-associated, shaped, clipping and unsupported mappings remain named
refusals. These implementation facts still need interoperability, atomicity,
ownership, quota/cancel, repeated-edit and positioning verification.

## Image occurrence edits

`/content/images` integrates I38-03, implemented — verification deferred.
The API changes one selected Image XObject Do:

```csharp
var selected = builder.GetPageContent(0, token).Elements
    .First(element => element.Kind == PdfContentElementKind.Image);
var report = builder.ReplaceImage(selected, replacement, token);
```

RemoveImage removes only that invocation. Existing same-owner PdfImage replacement
handles supply their own admitted dimensions/color/filter/mask data; selected
placement and surrounding graphics/marked-content state remain by contract. No
pixel re-encoding or replacement of every use of a shared resource is implied.
An unbound replacement inherits the selected object-level membership. A different
explicit membership fails ArgumentException(image). Nested Form edits use I38-05's
occurrence-specific private ancestry described below.

The original inventory-images input has two root Do calls and repeated nested uses
of one shared image. Authored inputs use one registered PNG twice at different
placements. Recipes replace with an alpha PNG or remove one occurrence, save twice,
and expose detached before/after/reopened inventories. A bound authored recipe
reports a new-owner reimport/inventory alongside its saved layer graph;
that assembly extension is implemented with verification deferred.
No byte, pixel, geometry or shared-use comparison has run.

Two copied-bound recipes explicitly bind replacement images to the current imported
OCG/OCMD ID obtained from the destination's inventory, after source closure. This
exercises compatibility across native and authored representations of the same
binding. A third recipe performs an unbound replacement first, obtains a fresh
selection and then applies an explicitly compatible handle through the edit overlay.
A refusal control imports that fixed source twice and selects the second
import's membership for the first page; those identities remain different despite
equal source spelling. These recipes are remediation consumers, not executed tests.
Their setup uses one additional fixed 1 MiB source slab and closes it before edits;
the two output slabs remain bounded independently.

Controls isolate foreign image/selection, stale selection, nested edits, incompatible
membership and one-byte replacement cap with exact operation diagnostics. Setup is
outside catches; unexpected success, unrelated errors and cancellation propagate.
The same finite builder/reader/import/image limits apply. Output uses two fixed
1 MiB slabs plus one response array; request deadline is 180 seconds. Source/owners
close before detached projection. No executable verification or fidelity/footprint
claim follows this unexecuted consumer; ordinary paint removal is not secure erasure.

Native edits publish only the selected root Do rewrite and a scoped fixed image
resource overlay. Authored removals retain their q/cm/Q state wrapper. Private
binding aliases preserve selected optional-content conditions without changing
public image handles; copied native binding roots remain typed/reachable. Final
page removal retires private aliases before related metadata refunds. Resource
declarations can remain unused and finite. Repeated edits, shared use, binding
identity, failure atomicity, cleanup and all output/fidelity checks remain deferred.

## Path edits

`/content/paths` integrates I38-04, implemented — verification deferred.
ReplacePath accepts a defensive PdfPathGeometry of selected move/line/
curve/close segments. It changes one complete root painting path, retaining the
paint operator, fill rule, implicit closing and surrounding style/state. Multiple
subpaths remain one occurrence; this does not rewrite a pattern definition.

Replacement coordinates use the exact paint-time local CTM. Original construction
spans are replaced immediately before the original paint operator; interleaved cm
and other state operators retain their order. Caller Close segments determine
explicit closure; original s/b/b* operators preserve their implicit close behavior.
Original h/re closure belongs to replaced geometry, not a guessed mapping to new
subpaths. Derived unrepresentable numeric transforms refuse before publication.

RemovePath suppresses paint. When a selected path also clips through W/W*, removal
retains construction and terminates with n, preserving needed subsequent clipping.
Path coordinates remain present. ReplacePath on combined paint/clip refuses
UnsupportedFeature/PDF-024 until the separate sequencing extension is settled.
Clipping-only n is not selectable paint, and removal is not redaction.

The original inventory-paths input adds a rectangle followed by W/S to the ordinary
fixture. Fixed authored/native replacements use curves and multiple subpaths;
removal and clip-preserving removal expose before/after/save/reopen inventories.
Controls isolate combined replacement, foreign/stale selections
and replacement bytes. Setup stays outside narrow catches. The same finite
inventory/build/import/save caps and 180-second request deadline apply. No geometry,
pixel, output, atomicity, quota/cancel or interoperability observations have run.

Caller geometry must have a nonempty valid current-point/subpath order and selected
coordinates within ±1,000,000 with at most six decimal places; invalid geometry
names the geometry parameter. Transformed points must remain representable.
Authored candidates replace a staged command chain while sharing untouched payloads;
native candidates publish one owned stream with disjoint construction-span edits.
Only the affected page generation changes after final admission. Existing output
paths serialize the normal commands/streams; no rendering claim follows.

## Nested occurrence edits

I38-05 is **implemented — verification deferred**, integrated at `/content/forms`.
Twelve authored/native journeys replace or remove text, image or complete path
paint in one selected nested invocation. A child Form is invoked twice inside a
parent invoked twice on the page; occurrence=0..3 selects one full lexical path.
The native variant saves/opens/imports that fixed authored source, then closes it
before editing. The authored variant edits owned reusable group commands directly.

Only selected ancestry is copied privately. Native Form matrix/BBox/group/OC,
stream dictionaries, lexical resources and dependencies remain owned; private
resource keys cannot capture sibling bindings. Authored shared groups likewise
get private affected ancestry. Other invocations retain original paint by contract.
The sample exposes a hidden marker and image-level OC, original path style/fill
rule and text after the selected show. Replacement text uses mapped EDITED ASCII;
it does not introduce a font, reflow text or promise arbitrary encodings. Existing
ActualText/text-clip, membership and combined clip replacement boundaries remain.

Before/after and new-owner reimport inventories expose paths without comparisons.
Every journey saves twice; stale-selection and replacement-cap controls retain
narrow operation diagnostics with setup outside catches. Successful edits require
fresh selections; failures must publish no candidate or stale the previous one.
Native replacement images can be selected/edited again through their typed owned
serializer identities, without duplicating the emitted program resource.

Finite edit Form depth/invocations/elements/segments/replacement bytes and existing
content/font/image/resource/work/storage/deadline limits remain binding. Generated
leaf and ancestor programs are admitted before publication; cloned authored and
native program bytes count against per-stream and aggregate replacement ceilings.
Old snapshot/native resource storage may remain conservatively charged for the
builder lifetime. Removal is not secure erasure or resource deduplication.
Native source preparation adds a bounded slab; no input/output/render checks or
measurements ran. I38-06 page/catalog/lifecycle integration is described below.

## Assembly and lifecycle

I38-06 is **implemented — verification deferred**, integrated at `/content/assembly`.
The catalog journey combines authored nested groups with reversed/repeated native
page selections [1,0,1] and a separate [0]. A native selection is retained before
the unrelated second import and lazy optional-content snapshot, then used after
reorder. Its original snapshot page index remains descriptive; the edit report
names the actual current page. Explicit SetOptionalContent still invalidates
selections. Resize and stamp mutation use the existing geometry/stamp validity
guards; removed pages cannot be edited through old selections.

The same journey changes an authored nested image, removes an unrelated imported
page, then saves/reopens/reimports. Private image aliases retained by registered
groups/patterns remain owned even when page-level image lists do not mention them.
This does not promise automatic cleanup or deduplication of old resources.

Info/XMP adoption and attachment/portfolio import are explicit consumer operations;
ordinary page import does not adopt those stores implicitly. Navigation-aware
import handles named destinations/bookmarks/labels/links with separate prefixes;
page removal deliberately uses DropReferences and reports affected references.
Layers and compatible native output-intent resources use their existing import
contracts. The synthetic profile and declaration do not claim PDF/X conformance.
Reports show detached catalog metadata and content from a fresh owned builder.

Four additional recipes replace/remove one basic ASCII underlay/overlay stamp
show. Stamp edits use actual font mapping/metrics and compensated TJ advancement,
copy only selected stamp-list ancestry, retain style/order/transform/reset and
stale earlier selections after publication. Inventory describes the edited TJ/text.
Shaped, paragraph and ActualText stamp editing remains a named extended refusal.
Old stamp payloads and registered resource owners remain conservatively accounted.

Every journey saves twice, observes the rewrite, appends only the existing typed
Info/rotation revision and observes again. No revision content-edit field is added;
full rewrite represents edits, while the incremental operation preserves untouched
graphs. The unmapped rollback control follows refusal with a valid edit through
the old selection; graph replacement/removal controls exercise stale lifetime.
Setup remains outside narrow catches; these are unexecuted consumers, not checks.

The combined sample admits eight pages, sixteen fonts, thirty-two images,
4096 objects, bounded edit/content/catalog/resource/attachment limits, 128MiB
accounted owner storage, 100M operation work and 1B lifetime work, 30-second
operations and240-second journeys. Fixed1MiB output/revision slabs overlap with
snapshots and source preparation. These are finite caps, not measured memory/CPU
results. No tests/builds/requests/output/render/byte checks or measurements ran.
All six initial I38 outcomes are delivered; named text/image/path/structure-aware
extensions and independent release evidence remain, so this is not full family
acceptance or secure erasure.
