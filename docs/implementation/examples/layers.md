# Optional-content layer inventory

The selected I37-01..06 profile has R2 public-boundary coverage; actual build/test
results and acceptance state are in the status ledger. Independent
interoperability, visuals and measurements remain deferred. The `/layers` and
`/layers/evaluate` sections integrate I37-01/02, using fixed PDF 1.7 inputs and graphs,
not uploads. The fixture contains two distinct OCGs with equal display names,
default and alternate configurations, an indirect OCMD with P and VE, lexical
Properties references, labeled Order, radio/locked hints and usage metadata.
An additional native dictionary is inert extension data, not an action hook.
Three usage applications contain omitted, empty and one-member OCGs respectively.
The first two both project no affected groups under Table103; no catalog-group
expansion or inferred application is performed. Native presence remains a separate
preservation fact, while this inventory exposes effective group lists.

The public usage shape is:

```csharp
var graph = await document.GetOptionalContentAsync(token);
await document.DisposeAsync();
foreach (var group in graph.Groups)
    Console.WriteLine($"{group.Id}: {group.Name}");
```

IDs identify graph objects independently of display names. They are opaque,
snapshot-local identities, not stable cross-revision keys or raw PDF object IDs.
The sample consumes the detached snapshot after source closure and projects
expression and group/folder Order variants explicitly so reports retain their
shapes and distinguish unlabeled folders from empty labels. Configuration
and usage metadata describe hints; inspecting them does not compute visibility
or launch files, scripts, links, viewer actions or external resources. The public
projection does not expose every native extension field.

Fixed negative controls omit one required OCG Name or use the valid two-group
fixture with MaxOptionalContentGroups=1. They accept only the intended
MalformedInput/PDF-023 or ResourceLimitExceeded/PDF-080 diagnostic respectively,
with the exact quota name. Unrelated errors and unexpected success propagate.
The consumer permits at most65536 input bytes,2pages,64objects,8groups/8memberships,
4configurations,256nodes,depth16,8192retained text bytes,8MiB accounted storage and
finite per-operation/lifetime work and deadlines. It accepts no arbitrary input
paths, names or uploaded data. JSON responses use no-store/nosniff headers.

The integrated `/layers/evaluate` consumer covers the separate pure-evaluation
outcome. Fixed immutable graphs report all four
two-group input combinations for AnyOn/AllOn/AnyOff/AllOff, an Or/Not visibility
expression, empty membership and an intent-excluded negated group. No report
compares results to a truth-table oracle. Configuration recipes cover initial
defaults, Unchanged with an explicit previous state, empty intent and All intent.

For an admitted detached graph, the public evaluation shape is:

```csharp
var initial = graph.Evaluate(cancellationToken: token);
var visibility = graph.Memberships.Select(membership => new
{
    membership.Id,
    Visible = graph.IsVisible(membership.Id, initial, token)
}).ToArray();
```

The result is a visibility decision, not painted pixels or removed content.
Detached operations use copied evaluation options and bound graph structural/text
caps; they do not retain a disposed source owner's mutable budget. Evaluation
inside a future active document/builder operation must also join that owner's
generic and lifetime budgets. Relevant tests exercise this public operation;
the standalone snippet is illustrative.

Interactive recipes supply literal zoom1/2 endpoints, en-US/EN-us/en-GB language
and Ashley/AM user values, then print/export events. Recommendations and manual overrides are
separate returned lists. No OS/browser/account/printer state is inferred. Empty
application target lists affect no groups. Initial mode ignores usage applications
and refuses supplied environment facts. Zoom's minimum is inclusive and maximum
exclusive. Language exact matching is ordinal case-insensitive; preferred partial
matching compares the primary language before the first hyphen only when no exact
match exists across the application's targets. It does not rewrite tags or use
arbitrary character prefixes. Missing applicable caller facts uses
ArgumentException(options); absent usage creates no recommendation or fact demand.
Independent evaluation and interoperability checks remain deferred.

State identity is the exact immutable graph version, independent of equal display
names or ID spelling. Plain override records target current group IDs and have no
origin token; current-ID validation cannot prove where equal spelling came from.
Fixed controls accept only the intended foreign-state, duplicate/unknown override,
initial/missing-environment and positive one-unit MaxWork diagnostics. Options default to
1M work units,16MiB accounted storage and30seconds; a linked30-second request token
bounds each fixed recipe. Inputs/selectors and output row counts are fixed.
Consumer reports are accompanied by independent literal public-API/HTTP
expectations. This does not establish a viewer or rendering oracle.

Three original future-category inputs exercise scoped refusal after document/source
closure. The first has an unknown category on a specific-group View application;
initial mode, Print and another configuration remain separate observed operations,
while applicable interactive View accepts only UnsupportedFeature/PDF-023 from
Evaluate. The second places the unknown category on an empty-target application,
which cannot trigger that refusal. Private per-application markers must survive
snapshot detachment; an aggregate whole-graph flag cannot supply these semantics.
The third adds a Design-intent alternate configuration targeting only a View-only
group with an unknown category; those wholly intent-excluded targets cannot cause
the refusal. Closed selectors choose the three fixed inputs, not arbitrary paths.
Selected HTTP tests exercise these reports and their exact scoped refusals.

Assembly/lifecycle is demonstrated in the assembly consumer below. No rasterization or permanent
removal follows from layer inventory. Hidden content remains present and
inspectable; layer hiding is not redaction.
Ordinary page import of active OCProperties now remaps and preserves its graph
under the selected assembly contract. Ambiguous initial states, incompatible
merge intents and implicit activation of formerly inert bindings still refuse.
Untouched native revisions preserve the original source graph and bytes.

## Authoring consumer

The `/layers/create` section integrates I37-03; implementation is complete with
verification deferred. Its fixed `markers` recipe uses all four
membership policies and a visibility expression around text, path and image
commands. The `programs` recipe adds separately balanced Form and tiling-pattern
programs inside enclosing page contexts. Graphics-state Save/Restore does not
balance optional-content markers. Each recording must close its own markers.

The approved public usage shape is:

```csharp
var graph = new PdfOptionalContent(
    [new("layer", "Notes", ["View"])],
    [new("notes", ["layer"], PdfOptionalContentPolicy.AnyOn)],
    new("default"), []);
builder.SetOptionalContent(graph, token);
page.BeginOptionalContent("notes", token);
// Add ordinary text, image or path commands here.
page.EndOptionalContent(token);
```

The builder owns a defensive graph copy. Markers reference membership IDs, not
display names. Replacing graph data must retain identities already referenced by
recorded commands. Unknown membership IDs use ArgumentException(membershipId);
an unmatched End, unfinished marker at Save or deletion of a referenced identity
uses InvalidOperationException. These are contracts, not observed test results.

Both sync and async journeys use two nonexpanding 1 MiB output slabs, repeat Save,
reopen inventory and default AllContent text, then consume detached graph metadata
and evaluate membership decisions after closing owners. Each owner permits at
most4pages,512objects,8groups,16memberships,4configurations,1024graph nodes,
depth16,16384graph text bytes,512commands per page and32MiB accounted storage.
Font/image/program sizes, work, lifetime work and30-second owner deadlines are
also bounded; the whole request has a120-second deadline. Downloads have a
constant filename and no-store/nosniff headers.

CreatorSubtype, PrintSubtype and retained unknown usage-category names follow
the native PDF-name byte profile: empty names are allowed; each character must
be U+0001 through U+00FF. NUL or a larger character is rejected before publication.
Labels, creators, languages and user names remain Unicode text. This restriction
does not promise a general Unicode PDF-name facade.

Activating a graph over reachable, formerly inert copied optional-content
bindings requires an explicit remap; the current setter refuses with
InvalidOperationException. Unrelated copied content and neutral properties do
not trigger a blanket refusal. Broader assembly uses the I37-06 consumer below.
No authoring recipe or snippet has been built or run.

Declared memberships are document-level data even when no command uses them.
The save contract retains otherwise unreachable memberships as ordinary
Properties references on the first emitted page. Page removal or reordering
moves those references at the next save; saving does not create drawing commands
or reserve a user resource-name prefix. These references do not make an unused
membership impossible to remove by a valid graph replacement. A zero-page
builder can retain the graph for later page creation, but Save still refuses
zero-page output. This representation is implemented with verification deferred.

Two additional authoring controls use an original source with no OCProperties
and no link OC entry, but with an inert OC binding on its appearance Form.
One imports the link before attempting SetOptionalContent; the other imports
into an already active builder. Both accept only InvalidOperationException from
the attempted activation. Navigation-aware import retains the appearance and
its fixed URI as inert metadata; nothing opens that URI. Selected HTTP tests
exercise both atomic activation refusals, including import before publication.

## Extraction consumer

The `/layers/extract` section integrates I37-04; implementation is complete with
selected public-API/HTTP coverage. Five fixed PDFs embed the licensed AMLayerSans
ASCII derivative of ABeeZee using the supported composite Unicode text profile.
The original glyph outlines, metrics, IDs and full closure remain; copyright and
license names are retained and the source OFL notice is in wwwroot/fonts.
The bounded fixture generator requires fontTools 4.61.1. Subsetting keeps these
inputs inside the existing work limits; it does not raise a Core/sample ceiling.
Fixed recipes cover nested contexts, AllOn membership, text state changed
inside a hidden span, a marker spanning concatenated page streams, q/Q-independent
markers, lexical Forms and uniformly visible/hidden ActualText replacements.

The approved API selects visibility explicitly:

```csharp
var graph = await document.GetOptionalContentAsync(token);
var state = graph.Evaluate(cancellationToken: token);
var text = await document.GetPageTextAsync(0, new PdfTextExtractionOptions
{
    OptionalContentMode = PdfOptionalContentMode.VisibleOnly,
    OptionalContentState = state
}, token);
```

AllContent is the default. Supplying an all-OFF state with AllContent still keeps
hidden logical text; VisibleOnly without a state uses initial default evaluation.
Every supplied state must belong to this source graph, even in AllContent mode.
A foreign state fails ArgumentException(options). The demo searches each detached
extraction result for a fixed word after closing the reader and source; search
reflects that chosen result rather than a viewer or rasterization process.

Hidden content still executes state and advances. The sample reports glyph
baselines and advances without comparing coordinates or asserting correctness.
ActualText replacements are indivisible: uniformly visible/hidden replacements
are emitted/omitted as a whole. Mixed visibility refuses with
UnsupportedFeature/PDF-023 at GetPageText[/Async], no limit name. The mixed input
also has a separate all-ON recipe where the replacement is uniformly visible;
AllContent remains available before and after the refusal. Nested ActualText
support is not implied.

Inputs are fixed and limited to65536bytes,1page,64objects,8groups,8memberships,
4configurations,1024graph nodes,depth16 and8192graph text bytes. The owner allows
2048content operators,65536decoded bytes per stream,2MiB lifetime content bytes,
16MiB accounted storage,10M work per operation and80M lifetime work. Extraction
also bounds glyphs, text/CMap sizes,8Form levels,32Form invocations and20-second
deadlines. Whole requests have120-second deadlines; detached search has its own
query/match/work/storage/time caps. Selected public and HTTP tests exercise the
fixed text/geometry and exact refusal expectations; independent rendering stays deferred.

## Object membership consumer

The `/layers/objects` section integrates I37-05; implementation is complete with
verification deferred. The image-binding shape is:

```csharp
var bound = builder.WithImageOptionalContent(image, "b", token);
page.DrawImage(image, 20, 20, 40, 40, token);
page.DrawImage(bound, 80, 20, 40, 40, token);
```

The returned handle captures an admitted graph identity and shares the owned
payload/codec state. It does not mutate the original image. Main-image OC does
not become an OC entry on its alpha mask or JBIG2 globals. Actual allocation and
output behavior still need verification; sharing is a contract, not a measurement.

Form recording options and link values have nullable OptionalContentMembershipId
init properties. Null means no object-level membership. Source navigation uses
full semantic admission to keep opaque link membership IDs consistent with layer
inventory, including memberships discovered in lexical resources. Bound object visibility
combines with every enclosing marker context using AND. Link display/print flags
still apply independently; membership does not override them. A fixed local page
target or example.invalid URI stays inert metadata and is never opened.

The fixed recipe draws base and bound PNG handles, repeats a bound Form under
unconditional and nested page contexts, and records links with distinct Print
flags and memberships. It saves twice to nonexpanding1MiB slabs, reopens graph,
navigation and default AllContent text, then closes owners before detached reports.
Pure graph decisions are reported separately from declared bindings; no native
object-binding or pixel result is fabricated from those decisions.

Narrow controls cover a foreign image, unknown image/Form/link membership and
referenced binding deletion. Exact diagnostic handling is coordinated with Core;
unexpected success, unrelated errors and cancellation propagate. Setup is outside
the narrow catch. Active optional-content page import is not attempted here.

Owners allow at most 2 pages, 512 objects, 8 image handles/resources, 4 transparency
groups, 8 links per page, 8 OCGs, 16 memberships, 4 configurations, 2,048 graph nodes,
depth 16 and 16,384 graph text bytes. Command/text/image decoded and lifetime limits,
32 MiB accounted storage, 20M operation work, 150M lifetime work and 30-second owner
deadlines remain explicit. Requests have 120-second deadlines. Only existing licensed fonts and original PNG
assets are used. Selected HTTP tests exercise this consumer.

Selected checks include compilation/Razor binding, exact graph/native inventory,
source-close ownership, async I/O, required-name/shape/cycle/refusal diagnostics
and quota/cancellation/cleanup. Selected public API and HTTP coverage now exercises
these behaviors. Independent interoperability, browser/render validation and
CPU/allocation/peak-memory measurements remain deferred.

## Assembly consumer

`/layers/assembly` integrates I37-06 with selected public API and HTTP coverage.
Nine fixed journeys use the public ImportPages
and ImportPagesAsync APIs: first OFF-state adoption, repeated selections within
one transaction, separate imports, nonempty-destination lifecycle and a rotation
revision, plus explicit known-field replacement with SetOptionalContent. They retain distinct IDs with equal display names; names never merge
independent groups. An empty first import adopts source state, while merging
preserves destination state and scopes source alternate configurations.
The OFF-based input is an original path-only PDF with inert extension metadata
and omitted AS target spelling; it is not authored through a setter that requires
an ON-based default. Its logical text is empty; selected tests exercise its
actual imported graph and reopened content.
The inline-membership source invokes one original Form twice; its literal OCMD
operand references source OCGs. Assembly relocates that selected operand through
a scoped resource alias while retaining membership identity across invocations.
This profile has its own Architect contract, not a blanket inline-object refusal.
The prune-unused journey removes five unpainted membership declarations while
retaining the two groups and the expression membership actually used by this fixed
source. Exact native usage, resource pruning and rejection of used-ID deletion
remain Core contracts and are exercised by the selected coverage.
The empty-catalog journey retains an original native catalog's default name/creator
despite zero groups. Actual native catalog presence is independent of graph counts.
Explicit canonical-empty Set is a deliberate removal operation subject to the
retained-binding guard, not an automatic optimization during import/save.
The recipe's first save/download retains the native catalog; before its second
save it deliberately sets the canonical empty graph. Separate reopened snapshots
report both outcomes without comparing bytes or asserting correctness.

The lifecycle closes its source before reorder, scale, unconditional stamp and
page removal, then saves twice to separate buffers. Graphs remain document-level
after removal. Reports evaluate merged alternate Unchanged configurations
interactively against their own graph's initial state, then report reopened
AllContent and VisibleOnly text. Neither hidden content nor removal of a page
promises secure erasure. Native object/template and metadata preservation follow
the I37 contract. Selected tests compare public snapshots and retained metadata;
independent visual/interoperability qualification remains deferred.

Controls isolate a source Design alternate against the destination View intent
and an import graph-node cap. The source default remains authored View,
with source preparation outside narrow operation/feature/limit catches. Unknown
catalog metadata conflicts also refuse atomically under the Core contract; no
first/last-wins merge is promised. No source hashes or byte-equality checks run.

The consumer uses at most four pages, 1,024 objects, 32 groups, 64 memberships,
32 configurations, 16,384 graph nodes/depth32 and 64 KiB graph text. Imports cap
two selected pages, 512 closure objects, 512 KiB copied bytes and depth64. Owners
have 64 MiB accounted storage, 32M operation work, 240M lifetime work and 30-second
deadlines; requests are bounded to180seconds. Fixed 1 MiB PDF slabs and detached
response/source arrays are bounded separately. Licensed ABeeZee inputs are reused.
Actual build/test scope is recorded in the ledger. Independent rendering and
performance measurements remain deferred.
