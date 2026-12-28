# Incremental revisions in the shared Web sample

Seat: **Implementer**. **Core and shared sample integrated; verification
deferred.** This consumer targets the exact
current I23 dispatch.
I23-01–05 have matching Core and demo/docs delivery recorded in the ledger.
No build, test, output inspection, HTTP/browser/render, benchmark or
other automated check ran. It does not accept I22 or a release.

The same-app route is `/features/PDF-004/revisions`. Its source is
`samples/OpenNetPdf.Samples.Web/RevisionSample.cs`, its fixed original synthetic fixture
partial is `RevisionSample.Fixtures.cs`, and its Razor page/handlers are
`Pages/Revisions.cshtml` and `.cshtml.cs`. The shared feature catalog and consumer
guide index link this pending recipe. No new packages, resources, config or
provider defaults are required.

## Fixed recipes and ticket coverage

All successful recipes have `Describe` and `Download` handlers, and accept only
`workflow=sync`, `async` or `scratch`. For example:
`/features/PDF-004/revisions?handler=Describe&preset=classic&workflow=sync`.
Descriptions contain detached requested changes, actual before/latest geometry,
Info and page count, each save report, combined byte length and bounded prefix
comparison results. Download returns the completed detached PDF with a fixed name.

| Ticket | Fixed presets | Authored observable behavior |
|---|---|---|
| I23-01 | `classic`, `classic-repeat` | Rotate original page 0 to -450/270, set complete supported Info, append/reopen/download; repeat consumes that existing classic revision and sets 180/second Info |
| I23-02 | `remove` | Remove original page 0, detach its now-empty intermediate Pages branch, clear Info, expose freed counts and one surviving page from the latest reader |
| I23-03 | `signed`, `historical-signed`, `indeterminate` | Public structural inspection then independent Save preflight; exact policy refusal with zero destination bytes |
| I23-04 | `stream`, `hybrid`, `stream-remove`, `hybrid-remove`, `repeat`, `hybrid-repeat` | Compressed page/Info targets overridden by ordinary definitions; deletion/free entries on each representation; IDs and repeated stream/hybrid revisions |
| I23-05 | Every preset with `async` and `scratch` | Awaited inspection/Save/Open and async disposal; nonseekable short reads compose with explicit caller scratch |

`classic-repeat`, `repeat` and `hybrid-repeat` append twice. They compare the first
source prefix, then the entire first combined file against the second output.
Latest metadata is reopened after completion. The comparisons are authored demo
behavior, not executed proof, independent latest resolution, or a free-list oracle.
Descriptions expose report OriginalBytes, AppendedBytes, LatestCrossReferenceOffset,
ReplacedObjects, AddedObjects, FreedObjects, PageCount, SignatureImpact and
CleanupFailed directly, rather than inventing successful observations.

The fixed nested tree is root 2 → branch 7 → page 3, followed by page 4 under root
2. Root geometry/resources are inherited. Page 3 is initially 612 × 792; page 4
overrides its MediaBox to 420 × 595. Both are blank and start at rotation zero.
Info is object 6, with a title explicitly describing its retention in the prefix.
Its fixed title/author use direct BOM UTF-16BE hexadecimal strings, matching the
reader's admitted Info profile in ordinary and compressed object representations.
Deletion selects original index 0, leaving page 4 and the Pages root. It requests
no raw object deletion. Core decides liveness and emits actual free entries;
content/resources are not automatically freed.

Stream variants place page 3 and Info 6 in object stream 8. Xref object 9 has
unfiltered W `[1 8 2]` rows, with type-2 indices 0 and 1 for those members. Hybrid
has a primary sparse table that omits compressed member numbers and points at
that supplemental stream. Its duplicate ordinary rows have identical meanings.
Object 5 is a retired generation-65535 free entry outside the zero-terminated free
chain. Classic sources use the same fixed tree/Info and ordinary object bodies.
Offsets and lengths are calculated from actual positions in a fixed slab during
fixture construction, never from guessed constants. Fixtures are source code;
none was generated or executed as part of this delivery.

Variant ID is a direct array of two byte strings initially containing
`AM-fixed-source`. The first is preserved by Core; the second is changed using a
fixed ASCII value identifying the selected synthetic preset and content version.
For example, `AM-fixed-repeat-rotate270-info-v1` then
`AM-fixed-repeat-rotate180-info-v2` for the repeated stream recipe. These
constants describe this sample's fixed content changes only. Applications must
supply their appropriate changing content-based identifier; the library selects
no clock, randomness, location or hashing policy. No-ID classic sources receive
no UpdatedFileIdentifier.

## Public API usage

The actual helper supplies the finite limits described below; abbreviated usage:

```csharp
var changes = new PdfRevisionChanges
{
    PageRotations = new[] { new PdfPageRotationUpdate(0, -450) },
    ReplaceDocumentInfo = true,
    DocumentInfo = new PdfDocumentInfo { Title = "First appended revision" }
};
var report = PdfRevisionWriter.Save(source, emptyDestination, changes,
    sourceOptions, revisionOptions, cancellationToken);
// Or await PdfRevisionWriter.SaveAsync(...).
```

`ReplaceDocumentInfo=true` with null clears Info; otherwise the value replaces the
complete supported Info. It does not merge unspecified fields. DocumentInfo with
the flag false is an argument error. Rotation/removal indices refer to the
current source's original order. Duplicates, rotate/remove overlap, removal of
every page and no effective change are refused. Callers must not mutate copied
collections/Info/identifier bytes during admission.

Source starts at zero and is never written/truncated. Destination is fresh,
writable and empty; the sample uses separate slabs with no aliases. Do not
overlap operations on one stream, mutate its bytes, or share hidden backing
storage between source, destination and scratch lease. Final source position is
unspecified. No long-lived editor/source ownership model is introduced.

Structural/policy/capability/size admission precedes destination writes. Later
I/O, cancellation, source mutation or cleanup faults may leave partial invalid
output, which must be discarded. The sample detaches/publishes only a completed
result after operation cleanup; external output is not transactional. Source
length checks do not guarantee a snapshot against same-length hostile mutation.

## Structural signatures, including history

Use `handler=Policy&preset=signed&workflow=async` and the corresponding historical
or indeterminate presets. The helper first calls
`PdfRevisionWriter.InspectSignatureImpact` or its awaited Async equivalent, then
rewinds and independently calls Save/SaveAsync. It catches only:

```text
Code      SignatureImpactRequiresPolicy
FeatureId PDF-004
Operation SaveRevision (sync) or SaveRevisionAsync (async/scratch)
```

It additionally requires destination length zero, and returns that detached
inspection/context as expected HTTP 422. Unexpected errors and cancellation
propagate; there is no generic PDF-error-to-422 mapping or signed-change override.

The signed fixture has Catalog AcroForm 8, Fields `[9 0 R]`, field 9 with `/FT /Sig`
and non-null `/V 10 0 R`, and signature dictionary 10. Its Contents are empty and
ByteRange is `[0 0 0 0]`: this is structural input, not valid CMS evidence.
Historical-signed adds a new Catalog 1 without AcroForm and a sparse classic xref
with Prev pointing to the original primary section. Signature presence must still
be detected in the historical Catalog/field/value definitions. The indeterminate
fixture declares this syntactically valid unknown vendor extension on Catalog:

```text
/Extensions << /AM << /BaseVersion /1.7 /ExtensionLevel 1 >> >>
```

Inspection reports NoSignatureDetected, PolicyRequired or Indeterminate and a
bounded unique-definition count (a lower bound when incomplete). It makes no CMS,
ByteRange integrity, authorization, trust or signature-preservation claim. It is
reachable for signed sources ordinary Open correctly refuses. NoSignatureDetected
is bounded absence in inspected structures/revisions, not authenticity or proof
about arbitrary unreferenced bytes. Forms/annotations/actions/tags/layers remain
outside this editable semantic profile.

## Async and explicit scratch composition

`async` wraps seekable input with a stream that refuses synchronous reads, and
output with a wrapper refusing synchronous writes and flushes. SaveAsync and
InspectSignatureImpactAsync await actual async byte I/O; output metadata and
ordinary Seek/Position remain permitted. Reopening uses OpenAsync on the same
async-only read wrapper. GetPageInfo/GetDocumentInfo then visit detached metadata
already admitted by Open; they do not trigger source reads. No Task.Run or
blocking async waits are used.

`scratch` additionally hides seekability and limits individual reads to 1024
bytes through existing `AsyncScratchSample.CreateImportInput`. It explicitly sets
AsyncScratchFactory to `CreateImportFactory()` with MaxScratchBytes 65,536. That
sample-only provider returns one nonexpanding in-memory lease under its existing
bounded policy. The full scratch grant stays live through planning, source copy,
append and cleanup. The original source remains caller-owned; wrappers and leases
are disposed through their async paths. Repeated sources have an explicit 64 KiB
admission guard before entering this provider. It is no default storage policy.

## Resource and publication envelopes

- Fixture construction: one fixed 65,536-byte slab, fixed 16-entry offset array,
  at most 110 xref-row bytes and small fixed-body ASCII/string temporaries. No
  request data enters raw object construction. No unbounded fixture growth.
- Reader: 1 MiB input, eight pages, 128 objects, nesting 16, traversal 32, token
  4096, collection 256, Info 4096, content-stream 65,536, lifetime content 262,144,
  operators/page 256, graphics depth 16; finite filter/predictor/image limits even
  though the fixtures contain no images or content streams.
- Revision: combined original plus appended output <=1 MiB, 64 changed objects,
  eight primary revisions, 16 MiB shared accounted storage and 4,000,000 operation
  work units. Source storage/work use the same caps; reader lifetime work is
  16,000,000. Deadline is 15 seconds, with RequestAborted throughout.
- Output slabs: one 1 MiB slab for normal/refusal paths, two for repeat paths,
  each nonexpanding. At most one detached 1 MiB response array is produced. The
  original 64 KiB fixture, optional full 64 KiB scratch lease, fixed identifier
  copies, arrays, wrappers and bounded before/latest metadata may coexist.
- Reopen is sequential with Save; completed owners are disposed. Prior library
  state pending GC can overlap later state; these accounting caps are logical
  operation limits and are not measured physical peaks. JSON serialization and
  HTTP hosting have additional bounded-result/framework allocations.

The sample sets no-store/nosniff, uses fixed `fixed-incremental-revision.pdf`, and
disposes every reached stream/document. Sources/downloads contain no user content.
No uploads, free text, arbitrary objects, filesystem/network inputs, native
renderer or request-time cryptographic validation is exposed.

Every prefix, including earlier EOFs/page/Info/resource bytes, remains. Page
deletion and Info clearing are neither redaction nor sanitization, secure erasure
or space reclamation. Every revision copies the complete original into a fresh
destination; there is no constant-time append or measured performance claim.

Deferred evidence: build/API compatibility, exact prefix/offsets/Prev/Size/ID,
independent latest resolution/type-2 overrides, page deletion/no resurrection and
free chains, historical policy refusal before writing, aliases/source mutation,
fault/cancellation/cleanup/ownership/quota behavior, async/scratch/short-read/output
parity, HTTP/interoperability/rendering, and full copy+append/read CPU/time,
allocation/managed/native/scratch peak measurements. Integrated Core plus these
sources remains implementation with verification deferred, not acceptance.
