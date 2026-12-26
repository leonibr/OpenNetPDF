# Explicit audited recovery

**Core and shared sample integrated; verification deferred.** This guide
and the shared Web route `/features/PDF-005/recovery` consume the settled I24-01–03
contract. They are not implementation acceptance, execution evidence or a claim
of general damaged-PDF support. Automated checks remain deferred.

Keep strict `PdfDocument.Open/OpenAsync` as the normal path. Explicit recovery
selects exactly one named heuristic; it never chains cases or silently retries
another parser:

```csharp
var recovery = new PdfRecoveryOptions(PdfRecoveryCase.StartXrefWithin64Bytes)
{
    MaxScanBytes = 65_536,
    MaxCandidates = 16,
    MaxRepairs = 8,
    Deadline = TimeSpan.FromSeconds(15)
};
await using var document = await PdfDocument.OpenRecoveredAsync(
    source, recovery, boundedOpenOptions, cancellationToken);
var text = await document.GetPageTextAsync(0, boundedTextOptions, cancellationToken);
var audit = text.RecoveryReport; // Same detached interpretation as document.RecoveryReport.
```

`boundedOpenOptions` and `boundedTextOptions` above are caller-supplied, finite
policies. The full fixed sample policy is in
[RecoverySample.cs](../../samples/OpenNetPdf.Samples.Web/RecoverySample.cs). Sync uses
`OpenRecovered` and `GetPageText`; it never blocks on asynchronous methods.
Nonseekable async input requires an explicitly selected scratch factory and
finite `MaxScratchBytes`. The sample uses the existing private in-memory provider
with a 64 KiB grant, not a default or production provider.

`PdfRecoveryCase.StartXrefWithin64Bytes` (R1) admits an otherwise valid final
unsigned startxref operand within inclusive ±64 of the actual final classic xref.
`ClassicInUseOffsetMissingLeadingZero` (R2) admits only the exact 19-byte in-use
row: nine ASCII offset digits, space, five generation digits, space, n, CR LF.
Its numeric offset is unchanged. There is no virtual insertion or shifted source
model. Each defective row requires its own retained audit record.

The damaged profile is single-primary-classic PDF-1.7 with intact final framing,
direct valid stream Length values and the already supported graph/content/resource
profile. Revision chains, xref/hybrid/object streams, indirect stream Length,
free-row damage and unrelated deviations remain outside these repairs. A candidate
must be structurally anchored outside comments, strings and stream payloads, fully
validated and uniquely admissible. Exhausting a scan or candidate cap cannot prove
uniqueness. Raising scan limits never widens R1's fixed radius.

The detached immutable `PdfRecoveryReport` contains RequestedCase,
AppliedRepairs, ScannedBytes and CandidateCount. Records contain only the permitted
case, physical spans, optional object/generation and declared/interpreted integer
values. It survives owner disposal and accompanies `PdfPageText` and each
`PdfTextMatch`. Ordinary strict readers/results have null reports; explicit
recovery of a strictly valid document has a nonnull zero-repair report and performs
no recovery scan. Lazy reparse retains exactly the originally admitted descriptors;
it does not choose a new repair. Copying just a string/scalar cannot force callers
to retain this provenance.

A heuristic interpretation is not original conformance, intended meaning,
authenticity or signature validation. Before publishing any repaired reader,
candidate-aware structural signature inspection must be complete and detect no
signature. Presence or incomplete inspection refuses
`SignatureImpactRequiresPolicy/PDF-005`, with `SignaturePolicy` recovery reason.
No signed override, crypto/ByteRange verification, network trust lookup,
decryption bypass or repaired-file output API exists.

Unknown non-null Catalog Extensions retain the integrated capability boundary:
`OpenRecovered/OpenRecoveredAsync` refuse `UnsupportedFeature/PDF-006` before
signature inspection, with no recovery failure reason. This is distinct from
`SignatureImpactRequiresPolicy/PDF-005`; recovery does not bypass unknown semantics.

If AppliedRepairs is nonempty, the reader is **inspection/extraction only**.
`ImportPages/ImportPagesAsync` refuse `UnsupportedFeature/PDF-005` before destination
staging, preserving the actual import operation. Zero-repair strict-success readers
remain ordinarily usable. The ordinary revision writer remains strict; callers
must not silently reopen malformed originals through recovery to rewrite them.
No repair acknowledgement switch or provenance-stripping import is selected.

The fixed two-page vector sources are independently written from PDF framing,
not generated through the production PDF writer. Object offsets follow actual
physical slab positions. Page 0 has vector drawing; page 1 inherits resources and
has its own box and rotation. Neither has text operators. The sample explicitly
extracts both pages, repeats lazy extraction, retains post-disposal reports and
calls bounded FindText for A. Their empty text/matches do not establish blankness.
The separate `r1-text` preset reuses the independent I12 `simple-truetype-basic.pdf`
fixture already embedded as `sample-text-literal.pdf`, containing one page of
H A! text and the unchanged SIL OFL ABeeZee font. Its authoring source is
`tests/fixtures/I12/author-literal-pdfs.py`; no fixture generator is rerun. Fixed
resource preparation changes only the final startxref integer to actual+1,
retaining digit width and physical offsets. The selected damaged bytes become
the read-only comparison baseline; the embedded asset is never modified.

JSON exposes SearchQuery=A, page text/glyph counts and both page/match recovery
reports after reader disposal. This makes nonempty provenance observable through
all three public workflows; no execution or correctness result is claimed. The
bounded assembly-resource preparation uses synchronous reads before the public
sync/async/scratch workflows; it is not part of the async library-I/O demonstration.
Geometry, Info, strict/recovery outcomes, audit spans,
scan/candidate counts, downstream import result and original-byte comparison are
shown as JSON. No original/repaired PDF is offered for download.

| Preset | Explicit behavior |
| --- | --- |
| clean-r1 / clean-r2 | Strict success and explicit recovery with zero repairs; ordinary import allowed |
| r1 | Declared startxref = actual +1; one R1 operand audit |
| r1-text | Existing licensed H A! source, actual+1 operand, lazy text and A match provenance |
| r1-plus64 / r1-minus64 | Actual xref = declared +64 / -64; inclusive boundaries |
| r2 / r2-multiple | One / two exact 19-byte in-use rows, separate per-row audits |
| r1-too-far | Distance 65; expected refusal, no radius widening |
| r2-eight-digits | Eight-digit offset is unapproved damage |
| combined | Wrong operand plus short row cannot chain repairs |
| history | Damaged latest operand with Prev is unsupported |
| signature | Reachable synthetic FT Sig/V dictionary triggers policy refusal |
| indeterminate | Historically named preset: unknown Catalog extension refuses UnsupportedFeature/PDF-006, with no recovery failure reason |

Every preset has `sync`, `async` and `scratch` links via `?handler=Describe`.
The helper first performs a separate strict comparison call, then explicit
recovery. Within the recovery call, Core owns its own same-budget strict attempt
and candidate workflow. These are not hidden caller retries. Wrappers throw on
synchronous byte reads in both asynchronous variants; seek metadata remains
legal. Scratch hides seekability and retains the explicit owned lease through
reader disposal. Reader, import target and original source close before JSON
publication; detached reports remain available. Original streams are read-only;
positions are unspecified. The byte comparison is sample behavior, not independent
validation or an authenticity digest.

All fixture sources fit 64 KiB (well under the one-MiB/eight-page route ceiling).
The vector fixture slab cannot expand and is disposed before parsing. The text
preset loads only the selected embedded resource after admitting its <=64 KiB
length, with no additional source slab. Source and
comparison arrays are each ≤64 KiB. Scratch's full 64 KiB grant has the existing
sample logical reservation ≤67,648 bytes. Reader/target each cap logical storage
at 16 MiB and may overlap during import. Bounded audit/text/JSON allocations are
additional host costs; these figures are not measured process-memory peaks.
The sample opens at most eight pages/64 objects, with 4 KiB tokens, 64 KiB content
streams (including the fixed font), 128 collection entries, 256 KiB lifetime content,
64 operators/page, graphics depth
eight, 4,000,000 operation work units and 16,000,000 lifetime units. Recovery caps
examined scan bytes at 65,536, candidates at 16 and records at eight. Deadlines are
15 seconds; cancellation uses RequestAborted. Other nesting/image/filter/target
limits are explicitly finite in the helper. Request input is fixed preset names,
never uploads, raw object syntax, paths or remote addresses.

Expected recovery refusals use safe 422 JSON containing bounded machine fields
only. Unknown failures, resource exhaustion, cancellation and I/O propagate;
the handler never treats them as a successful recovery or expected refusal.
The route sets no-store/nosniff and runs no native renderer. No raw failure bytes,
arbitrary exception text or automatic document logging are exposed.

Deferred evidence includes strict/recovered literal pairs, independent semantic
oracles, false lexical anchors and multiple admissible interpretations, exact
audit offsets, historical/signature/encrypted/unknown relationships, quotas and
accounting, lazy source mutation, cancellation/fault/cleanup/ownership, nonempty
text-match provenance, sync/async/scratch/HTTP parity, corpus regressions and
representative CPU/time/allocation/process/scratch observations. Nothing in this
guide establishes release readiness.
