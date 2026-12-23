# Navigation and XMP fixed web consumers

State: **I35-01..06 implemented — verification deferred**. All six selected
Core workflows and their consumers are integrated in the existing shared web
sample. Current selected R2 acceptance work and actual build/test results are in
the execution ledger; no general release-readiness claim follows.

Visit `/navigation` for links. Each `/navigation/{recipe}` offers synchronous and
awaited asynchronous JSON reports and a fixed PDF download. Only fixed selectors
are accepted; no uploads, arbitrary filenames, user PDF data or URI execution.
Responses use `no-store` and `nosniff`; request cancellation is propagated.

| Ticket and route | Real public API consumer and declared expectations |
| --- | --- |
| I35-01 `/navigation/xmp` | `SetXmpMetadata`, `GetXmpMetadata`/`Async`, independent `SetDocumentInfo`/`GetDocumentInfo`, explicit chosen packet copy, import without metadata, null removal, source-close/save/reopen. The original UTF-8 literal contains Portuguese/Japanese text, a comment, xpacket PIs, whitespace and an inert unknown property. Caller input is overwritten after admission. Reports show actual decoded bytes as base64, plus the separate expected literal. DTD, entity and depth controls preserve a previously admitted packet after refusal. |
| I35-02 `/navigation/destinations` | All eight `PdfDestinationKind` values, a Unicode name and page links using named targets; reverse pages and inspect remapped target indices. XYZ zoom0 and null coordinates retain their native semantics. The `native-source` preset reads both legacy `/Dests` and a UTF-16BE name tree with direct/dictionary destinations, imports reversed pages, disposes its source and saves twice. Duplicate and nonpage-target controls are fixed originals. |
| I35-03 `/navigation/page-labels` | All six styles with explicit prefix/start values. Literal original labels are `Cover, Cover, Part-9, Part-10, IV, V, ix, x, Z, AA, zz, aaa`. Alphabetic output repeats the same letter. Reverse page identity, insert an unlabeled page at index1 (expected decimal label2), capture its snapshot, then remove that new page. Original explicit labels keep their displayed values. Number-tree controls cover missing initial0 and unsorted keys. |
| I35-04 `/navigation/bookmarks` | Unicode nested grouping, empty title, local direct/shared named target, collapsed children, bold/italic and RGB bookmark color, inert HTTPS/mailto targets. Save/reopen semantic topology before and after copy. Source controls contain cyclic sibling pointers and an unsupported JavaScript action. No action is invoked. |
| I35-05 `/navigation/links` | Create and read direct, named and URI links. `ResizePage(..., ScaleContent)` changes300×400 to600×200, applying factors2/0.5: `[20,40,120,80]` becomes `[40,20,240,40]`; direct XYZ `[20,360,null]` becomes `[40,180,null]`; named FitR `[20,40,260,360]` becomes `[40,20,520,180]`. Reorder follows identity. `native-source` preserves a source border/highlight/normal appearance Form through typed copy, not semantic reauthoring. Zero-area rectangle, Launch and chained-action controls are fixed originals. |
| I35-06 `/navigation/assembly` | `ImportPagesWithNavigation`/`Async` reports occurrences/names/losses for selection `[1,0,1]`, explicit prefixes `A/`, `B/`, and `DropReferences`. Repeated source1 occurrences become distinct builder0/2 with their own self-links; source0 becomes builder1. Import a second namespace, split a subset with explicit bookmark/label omission, reorder, scale and explicitly remove a referenced page with an edit report. Sources close before final save. Separate Info-only incremental revision exposes actual preserved XMP/navigation snapshots. Narrow controls cover missing targets, namespace collision, default referenced removal and affected incremental revision refusal. |

The normal navigation lifecycle snapshots authored/edited navigation, saves twice,
reopens, imports all pages in reverse into a separate owner, closes the source and
its stream, then saves/reopens the copy. Distinct drawn bars identify original
pages without introducing a font dependency. Labels additionally expose the
intermediate insertion snapshot. Reports serialize actual public models/reports;
the declared literals are independent expectations, not calculated oracles or
executed assertions.

The approved assembly report has `PageMappings`, `NameMappings` and `Changes`;
the removal report has `Changes`. All are detached read-only snapshots. Mapping
indices describe the successful import at publication and do not follow later
edits. `Occurrence` counts each source page separately from zero: selection
`[1,0,1]` yields occurrences `[0,0,1]`, preserving all three mapping entries.
Names report the actual accepted source/destination pair, including the explicit
prefix, with no hidden separator or normalization.

Change reasons are the exact strings `MissingTarget`, `RemovedPageTarget`,
`BookmarksOmitted` and `PageLabelsOmitted`. Paths identify the pre-edit navigation
snapshot, such as `/NamedDestinations/0`, `/Bookmarks/0/Children/1` or
`/PageLinks/2/Links/0`; they contain indices rather than document text. A reference
change's `SourcePageIndex` identifies its original target page. Explicit omission
of an actual bookmark or label tree reports one whole-tree change with a null
page index. Failed transactions return no successful import/edit report. These
are integrated API contracts; executable verification remains deferred.

Document XMP/Info are never automatically merged by navigation import. The XMP
consumer deliberately chooses one source packet and Info; the assembly consumer
leaves merged document metadata absent and separately demonstrates preservation in
an Info-only revision. XMP metadata-date versus Info modification-date precedence
is a consumer interpretation rule, not permission to synthesize/rewrite either
store. Getters report their actual stores. Packet bytes retain declaration,
encoding, comments, whitespace and unknown inert properties; there is no schema
validation, network/file resolver, XInclude or stylesheet execution.

URI data is serialized as encoded JSON text or Razor-encoded prose and is never
made into an external HTML hyperlink. Permitted action data does not authorize
opening browsers, launching programs or sending email. The PDF download itself
contains deliberate link annotations for a consumer to inspect.

Every owner has finite metadata/navigation, source bytes, pages, storage, work,
lifetime and deadline limits. The sample uses at most24 pages,1024 indirect
objects,2048 navigation nodes,16 depth,32768 navigation text bytes,16 links/page,
16384 XMP bytes/characters,512 nodes,128 attributes,32 depth (3 in the depth
control),32MiB accounted storage,20M operation work/100M lifetime work,30-second
operation deadlines and a120-second request deadline. PDF saves use one-MiB
nonexpanding buffers and `MaxOutputBytes`; the sample can return multiple
independently bounded snapshots/buffers, so oneMiB is not a total-memory claim.

Controls return422 only for their precise expected typed diagnostic. Unexpected
success or unrelated failures propagate. A refusal response reports code/operation/
feature/limit, never hostile packet contents. Unsupported action policy must not
be bypassed by `DropReferences`; only missing valid local targets outside a chosen
selection can be dropped. Native AP/border fidelity cannot be proved by semantic
link snapshots, because those snapshots intentionally omit source style data.

The native-link source also retains one QuadPoints quadrilateral:
`[20,40,120,40,120,80,20,80]`. Its positive scalar border retains the exact
`I45-link-nonuniform-border-scaling` refusal for the original 2/0.5 request;
the report exposes before/after snapshots. Successful native preservation then
uses uniform factor2, with hit region `[40,80,240,80,240,160,40,160]` and Rect
`[40,80,240,160]`. The authored invisible-border recipe keeps its separate
nonuniform transform. Public annotation inventory can observe native styles/AP
presence/quads after reopening; semantic navigation alone cannot prove these
facts or independent visual fidelity. Source and other occurrences retain their
own geometry.

The parent integrated `Fixtures/I35/*.pdf` as
`sample-navigation/%(Filename)%(Extension)` and linked `/navigation` from the shared
home/index and README. All six recipes now state implemented after full Core
handovers, with executable verification deferred.
The four assembly refusal controls use the Architect's exact operation-specific
UnsupportedFeature boundaries: PDF-022 for import/removal and PDF-004 for revision.
They expose before/after snapshots or revision output length as observations,
not executed atomicity assertions. Unexpected outcomes propagate.
Fixture generation is original offline authoring only; no product calls occur.

R2 public-boundary tests exercise packet ownership, native navigation, literal
labels/coordinates, import/loss reports, atomic refusals, revision preservation,
limits, cancellation and HTTP/download behavior. The ledger records actual
execution and remaining gaps; test existence alone is not acceptance. Independent
rendering/extraction oracles, broad corpus/fuzz, measurement and release checks
remain deferred. Selected train acceptance does not establish full roadmap or
release readiness.
