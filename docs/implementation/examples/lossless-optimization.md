# Lossless resource optimization sample

Status: **implemented — verification deferred**. The source consumers below
have been authored; no PDF construction, save, reopen, HTTP request or automated
check has been executed.

I52-01/02/03 are integrated with45 journeys/18 controls, including fifteen
recompression journeys and replacement/additional quota controls. All remain
**implemented — verification deferred**; source consumers are not passing results.

The shared sample route is `/optimization/lossless`. `Report`, `Download` and
`Control` are allowlisted handlers. `asynchronous=false` selects synchronous
library APIs. Downloads select `variant=baseline|first|second`, use fixed attachment
names and carry `no-store`/`nosniff` headers. One shared admission gate returns 429
instead of queuing concurrent sample operations.

## Explicit API

```csharp
var options = new PdfSaveOptions {
    Optimization = new PdfLosslessOptimizationOptions {
        DeduplicateResources = true,
        RemoveUnusedResources = true,
        RecompressStreams = true,
        Limits = new PdfOptimizationLimits {
            MaxOptimizationObjects = 4096,
            MaxOptimizationComparedBytes = 16777216,
            MaxOptimizationAccountedStorageBytes = 33554432,
            MaxOptimizationWork = 50000000
        }
    }
};
PdfSaveReport report = await builder.SaveAsync(destination, options, token);
PdfOptimizationReport? physicalPlan = report.Optimization;
```

Null optimization or all pass flags false leaves optimization disabled.
`RemoveUnusedResources=true` works alone or with `DeduplicateResources=true`.
It removes proven-unused resource bindings and then newly unreachable objects;
it is distinct from the builder's pre-existing whole-dictionary marker.
`RecompressStreams=true` actually decodes eligible copied lossless stream filters
and predictors, then considers Flate replacement before exact deduplication.
Existing authored-stream compression remains a separate save setting.

## Fixed journeys

There are **45 journeys**. The original16 remain: `jpeg-equal`, `png-alpha-equal`, `font-full-equal`,
`font-subset-equal`, `copied-rgb-equal`, `decode-unequal`, `mask-decode-unequal`,
`palette-equal`, `icc-equal`, `copied-font-equal`, `encoding-unequal`, `tagged-image`,
`optional-image`, `annotation-artwork`, `pattern-artwork`, and `encrypted-consent`.

Fourteen removal journeys are `unused-layer`, `unused-combined`,
`unused-hidden-image`, `unused-hidden-form`, `unused-hidden-pattern`, `unused-mask`,
`unused-ap-states`, `unused-ap-hidden`, `unused-ap-nested`, `unused-default-colors`,
`unused-form-dr`, `unused-nested-pattern`, `unused-pattern-mask` and
`unused-old-handle`. The combined and old-handle journeys select both passes;
the other twelve select removal alone. Existing dedup journeys keep their options.

Fifteen recompression journeys are `recompress-raw`, `recompress-asciihex`,
`recompress-ascii85`, `recompress-runlength`, `recompress-lzw`,
`recompress-lzw-predictor`, `recompress-flate-predictor`, `recompress-no-gain`,
`recompress-jpeg-wrapper`, `recompress-jpx-wrapper`, `recompress-fax-wrapper`,
`recompress-jbig2-wrapper`, `recompress-terminal-unchanged`,
`recompress-all-options` and `recompress-census`. All-options selects all three
passes; the other fourteen select recompression alone. Fixed native samples use
32×32 Gray pixels, a 1×1 no-gain candidate, existing original JPEG/JP2/fax/JBIG2
programs and actual declared filter parameters. LZW emits a clear before each
literal, keeping the fixed source codes at nine bits; this is not a public encoder.
TIFF predictor2 and PNG Up predictor12 have explicit native row programs. Fixture
authoring source is unexecuted. No arbitrary file, URL or host codec is used.

The four terminal-wrapper journeys encode unchanged existing native programs in
ASCIIHex. Only that lossless outer layer is decoded and replaced. DCT, JPX, fax
and JBIG2 terminal payloads, DecodeParms and globals remain exact owned source
data. Terminal-only programs remain unchanged with a report reason. Unknown
filters are retained with a reason rather than guessed or discarded. The strict
gain comparison includes the actual serialized stream dictionary and delimiters,
not only the compressed payload. Equal/larger candidates retain their original
stream body and report `RecompressionNotSmaller`; no predetermined counter or
file-size improvement is asserted.

Recompress-census combines an actual authored subset font and PNG alpha with an
imported ICC-bearing source. It uses the original registered font after the first
optimized save. All-options also imports an existing layer source containing
actual unused siblings. These are bounded consumers, not exhaustive family proof.

These reuse actual `LayerRenderSample.Source`, native `AppearanceRenderSample.Source`,
`RasterColorSample.Source` and `TilingRenderSample.Source` inputs. Layer page
dictionaries already contain real unused XObject/Pattern/ExtGState/Properties
siblings, while native AP dictionaries contain unused Nested/Im/Opacity bindings.
The combined journey imports two independent font-bearing layer sources, which
include real unused siblings as well as actual used font closures. No new PDF
interpreter or generated resource-use claim substitutes for the library observer.
The exact report, rather than a prewritten expected number, describes removals.

Scope cases include OC-hidden image/Form/pattern/mask uses, every retained normal
AP state and rollover/down artwork, hidden annotation APs, nested Forms, implicit
DefaultRGB, AcroForm DA/DR defaults and existing form appearances, nested patterns
and soft-mask/group resources. Optional-content visibility cannot authorize resource
deletion. All AP states and independently meaningful DR/default roots must remain
accounted even if current visible painting does not select them. These are selected
bounded consumers, not exhaustive semantic/visual proof.

Registrations are independent. Imports use independent readers, select page zero,
close the source and clear sample-owned source bytes before saving. Licensed
ABeeZee and existing original image/ICC/palette/tiling inputs are reused unchanged;
the small encoding fixture contains the unchanged licensed program and explicitly
different WinAnsi/MacRoman dictionaries. No host font lookup or external source
access is performed.

Each request performs a baseline save and two optimized saves. Removal/recompression requests
also perform a fourth **unoptimized** save after both optimized saves and any
handle reuse. The fourth report/output length and public reopen facts are exposed
in JSON; baseline/first/second download selections remain unchanged. This exercises
the output-only projection lifetime without pretending unrun equivalence checks.
Authored image/font
cases draw through an original handle after the first optimized save (except the
tagged case, whose association is intentionally kept unchanged). The second result
therefore contains an additional occurrence and is not a same-input byte comparison.
All outputs reopen only after builder disposal. Reports contain detached before/after
content and annotation facts, reopen page/annotation counts, original-handle reuse,
source closure, form/structure/OC snapshots and actual destination ownership facts.
`unused-old-handle` reuses an authored page and registered image after pruning;
the added painting intentionally changes the later result. No public resource-
binding getter exists, so the sample does not invent before/after dictionary facts.
They do not retain source
objects, builder handles or live backend callbacks.

The exact pass may share eligible leaves of otherwise distinct graphs. Different
Decode/mask/encoding or semantic metadata must not be interpreted as a requirement
that *no* child can deduplicate. Whole font plan equality includes encoding, maps,
widths, subset plans and programs; equal source files alone are insufficient.
Tag/OC identity and executable AP/pattern boundaries remain meaningful. No promise
is made that any particular unexecuted journey will reduce object count.

`encrypted-consent` uses a fixed original R6 teaching source with all eight
effective rights. Every save explicitly selects
`CleartextOutput=AllowUnrestrictedEncryptedOrigin`; output is clear, never an
encrypted rewrite. Source credentials and secret byte material are not reported.
The separate default-consent and restricted-rights controls exercise the actual
security guard. This sample is not a public encryption writer.

## Report interpretation

`BaselineIndirectObjects`, `OutputIndirectObjects` and `DeduplicatedObjects` are
actual physical-plan in-use object counts. Freed duplicate xref slots may remain
allocated as linked free entries; trailer Size is not OutputIndirectObjects.
Reason entries disclose retained identity/cycle/executable/codec profiles.
`BaselineEncodedStreamBytes` and `OutputEncodedStreamBytes` are now populated for
actual optimized saves by a complete prepared physical-stream census, including
unchanged streams. They exclude dictionaries, xrefs, trailers and other PDF syntax.
Legacy caller-constructed reports can still have null totals. Ordinary authored
content, font programs/maps/CMaps, image/alpha/globals, copied streams, scale frames,
page scopes, groups, tiling/mesh/function payloads, ICC/output-intent, XMP and
attachment payloads are counted where emitted. Deduplicated and newly unreachable
physical streams do not contribute to output totals. Per-stream numeric extents
remain in the private save plan, allowing the selected output encryption profile
to project each physical IV/padding extent separately while all equality and
recompression decisions remain plaintext. `UnusedResourcesRequested`,
`RemovedResourceBindings` and `AdditionalUnreachableObjects` now describe actual
removal planning. Newly unreachable counts exclude ordinary existing omissions;
dedup counts remain separate. `RecompressedStreams` counts retained rewritten
physical outputs after aliases/reachability, rather than every attempted candidate. A requested pass
may truthfully find no eligible change. Actual PDF lengths are observations, not a guarantee of
whole-file shrinkage, CPU improvement, memory improvement or visual fidelity.

## Bounded controls and ownership

The **18 controls** retain optimization objects/compared bytes/work/storage, parent output
bytes, original-token pre-cancellation,
destination failure with LeaveOpen true/false, missing clear-output consent, and
restricted clear output. The old unused-unavailable selection is replaced by
`unused-inline`, an actual source with inline BI whose resource proof is outside
the selected removal profile. `unused-opaque` uses the existing known-only BX/EX
Version factory through a narrow owned-byte bridge. It is ordinarily importable,
then removal explicitly refuses `I52-resource-use-profile`. Unknown ignored
operators instead retain their existing earlier import refusal; the control does
not relabel that as optimization support. Opaque/inline controls avoid an unrelated
content inventory before Save; they inspect actual authorization/form/annotation/
OC facts instead, so the intended operation owns resource-proof admission.

`unused-decoded-cap`, `unused-stream-cap` and `unused-edges-cap` set actual
MaxOptimizationDecodedBytes/MaxOptimizationStreamBytes/MaxOptimizationEdges to1.
Valid source Open/import setup is outside the narrow Save catch. Quotas match
PDF-080 and exact limit name. Resource-profile refusals
match PDF-060 and the exact fixed reason. `recompress-decoded-cap` replaces the
obsolete unavailable control; `recompress-encoded-cap` and `recompress-stream-cap`
add one-byte cumulative encoded and per-stream caps. All three acquire/import the
valid ASCIIHex image before the expected Save catch, then match actual PDF-080
limit names. The encoded/stream cap may fire during the full baseline census
before a rewrite is attempted; the decoded cap is consumed during actual decode.
Eligible default security refusal matches PDF-050 /
CleartextOutputConsentRequired; restricted output matches PermissionDenied /
UnrestrictedClearOutput. A normal retry follows the refusal where rights permit.

New optimization profile/comparison/alias/limit failures preflight before first
write. Ordinary Save remains streaming: aggregate parent work/lifetime/output,
cancellation/deadline and I/O errors can leave a prefix. There is no transactional
destination promise. Destination failure identity and actual closure/prefix bytes
are observed, rather than inferred. Library cleanup-only failures remain visible
through the ordinary save report.

Source and each output are capped at 1MiB. Three fixed output slabs (four for
removal/recompression journeys) remain owned
through response completion and are cleared afterward. Builder/source storage is
capped at 128MiB, operation work at 300 million, builder lifetime work at 2 billion,
pages at 6, fonts/images at 8 each, indirect objects at 1024 (reader 2048), content
at 8192 commands/page, with 60-second operation deadlines. Optimization has 4096
objects, 16384 edges, depth 64, 16MiB compared/decoded/encoded bytes, 4MiB per
stream, 32MiB accounted storage and 50 million work. These additional limits never
raise the parent limits. Sources use existing helpers with their own finite input
limits; some author fixed PDFs using existing source serializers before import.

Async library source input is a strict seekable owned memory view, with real awaits
and at most37 bytes/read; it rejects synchronous reads/disposal. Seeking changes
only its bounded memory position and performs no source I/O. This corrects the
earlier nonseekable setup, which had no configured scratch factory and would have
refused at Open. Output is still nonseekable; writes and disposal are awaited. The sample destination rejects
synchronous writes/disposal in async mode. HTTP response writes finish before
owned byte arrays are cleared. Buffer clearing, handle lifetime, pruning and
deduplication do not establish secure erasure of source data or old outputs.

I52-01/02/03 consumers are **implemented — verification deferred**. No source
factory, imported resource observation, optimization, save/reopen, request, crypto,
build/test/render or measurement ran. Whole-family scope/lookup unions, hidden/AP/
default/DR preservation, exact counters, repeated optimized/unoptimized output,
old-handle validity, prefix/failure cleanup and async/quota behavior still require
verification. The actual new source implements recompression and complete encoded
stream totals; unexecuted consumers do not establish correctness, full optimization
acceptance or release readiness.
