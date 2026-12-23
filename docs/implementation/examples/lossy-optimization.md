# Explicit image downsampling sample

Status: **implemented — verification deferred**. I53-01/02 consumers are
authored; no source construction, Save/Open/import, rendering, HTTP request,
automated check or measurement has run. Core, shared navigation and usage docs
are integrated. This is selected implementation,
not full I53 acceptance or release readiness.

The existing Web app route is `/optimization/lossy`. Allowlisted `Report`,
`Download` and `Control` handlers accept fixed names; `asynchronous=false`
selects sync APIs. Downloads choose `variant=baseline|first|second|restored`.
Responses use no-store/nosniff, fixed attachment names and awaited writes. The
existing single-operation admission gate returns429 instead of queuing.

Trials use the existing selected Flate encoder/runtime profile. An unavailable
profile refuses with UnsupportedFeature/PDF-061 and OptimizationReason
I53-FlateRuntime; no alternate encoder or unchanged-success fallback is implied.

```csharp
var report = await builder.SaveAsync(destination, new PdfSaveOptions {
    LossyImages = new PdfLossyImageOptimizationOptions {
        MaxPixelWidth = 8,
        MaxPixelHeight = 8,
        Limits = new PdfOptimizationLimits {
            MaxOptimizationDecodedBytes = 16777216,
            MaxOptimizationEncodedBytes = 16777216,
            MaxOptimizationAccountedStorageBytes = 33554432,
            MaxOptimizationWork = 50000000,
            MaxOptimizationDiagnostics = 64
        }
    }
}, token);
var reduction = report.LossyImages;
```

Null `LossyImages` is the default and requests no lossy change. Positive width
and height bounds explicitly consent to resolution loss in eligible reachable
authored opaque8-bit DeviceGray/DeviceRGB sampled/PNG/JPEG images. Target
dimensions use the smaller axis ratio and floor each result, with a minimum1
pixel and no upscale. Integer source boxes partition each axis; native component
averages round to nearest with halves upward. This is sample-space averaging,
without gamma correction, color conversion or a perceptual quality guarantee.
JPEG is decoded and reduced to ordinary Flate samples; no JPEG encoder or
percentage-quality control is implied.

Only a strictly smaller complete emitted image stream-object body is retained.
No-gain trials leave the original dimensions and lossy-pass representation.
Separately selected I52 lossless recompression may change that payload's encoded
bytes; OutputEncodedBytes reports its actual final extent, including selected
encryption expansion. The lossy reason and ImagesChanged still describe resolution
changes only. Shared image references all
receive one replacement without changing placement matrices; bounds are not an
effective-DPI policy. Masks/alpha, nondefault Decode, unsupported precision/color/
codec, explicit optional membership and tagged-image identity are held unchanged.
Existing permission, signed-input, encryption and clear-output consent rules apply.
The option does not grant permission to strip security or invalidate signatures.

There are **17 journeys**: gray-grid, rgb-grid, nondivisible, tall-bound,
single-axis, jpeg-gray, jpeg-rgb, jpeg-no-gain, png-rgb, png-alpha, decode-hold,
calgray-hold, optional-hold, tagged-hold, shared-placement, combined-dedup and
within-bounds. Grids are original deterministic teaching pixels. Existing licensed
64×64 JPEG assets retain their notices; original4×2 PNG cards retain their I15
CC0 notice. No new binary source or dependency is introduced.

Ordinary bounds are8×8; tall-bound uses8×5, single-axis128×8, PNG1×1,
jpeg-no-gain63×63 and within-bounds128×128. Nondivisible starts65×31; tall-bound
starts17×65; single-axis64×16. A named no-gain journey records the actual report
decision without claiming its unexecuted result. Combined-dedup selects exact
lossless resource sharing after actual reduction of two separate registrations.

Each journey makes four actual saves of the same graph: baseline ordinary,
first optimized, second optimized and restored ordinary. This permits honest
whole-file length comparisons before the sample reuses the old image handle.
Only tagged-hold omits the extra unassociated rendering occurrence. Original
handle dimensions and actual builder content facts are captured before/after.
The builder closes, each saved result opens and imports into a fresh inspection
builder, and the opened source closes before public content dimensions are read.
This exposes saved pixel metadata without pretending the PdfDocument API has an
image-content inventory getter or invoking a renderer.

`PdfSaveReport.LossyImages` is detached. Entries expose per-save image index,
reason, original/output dimensions and encoded payload lengths. Considered/
changed counts and baseline/output physical encoded-stream totals describe actual
planning; encoded stream totals exclude dictionaries/xref/other syntax and are
not whole-file sizes. `fileBytes` separately gives actual saved lengths. No
fidelity, PSNR/SSIM, timing, allocations or peak-memory metric is synthesized.

There are **18 controls**: objects-cap, edges-cap, decoded-cap, encoded-cap,
stream-cap, storage-cap, work-cap, diagnostics-cap, output-cap, row-cap,
deadline-cap, pre-cancel, destination-open, destination-close,
destination-dispose, invalid-bounds, consent-required and restricted-output.
Setup completes before the narrow Save refusal catch. Cleanup-only failure
requires a complete report with CleanupFailed; destination ownership/prefixes
are recorded before sample cleanup. A subsequent ordinary save/reopen observes
recovery unless restricted origin rights deny output. Fixed encrypted teaching
source authentication/import is reused without disclosing credentials.

Each output slab is1MiB, four per journey; image acquisition is64KiB. Builder
limits include image dimensions128, pixels16,384, row bytes1,024 (row control32),
decoded bytes65,536, image codec scratch16MiB, total accounted storage128MiB,
300million work/operation,2billion lifetime work and60-second deadline. A linked
90-second token bounds the whole request. Optimization additionally caps objects
4,096, edges16,384, depth64, compared/decoded/encoded bytes16MiB each, per-stream
bytes4MiB, storage32MiB, work50million and diagnostics64. Named controls reduce
the selected ceiling to1 (storage512, output16, row32, deadline one tick), or
select fixed ownership/failure behavior. Parent limits remain binding.

Async owned memory views reject sync reads/disposal and read at most37 bytes
per await. Embedded acquisition and caller destination operations await their
actual async methods. Source buffers clear after registration/import, outputs
clear after response completion. Cleanup preserves primary errors; clearing
buffers is lifetime behavior, not secure erasure. Inputs accept no uploads,
URLs, paths, host codecs/fonts or network resources.

Inline promotion, mask/color/advanced-codec reduction, JPEG/JPX re-encoding,
perceptual quality and minimum effective DPI remain scope for later decisions/
deliveries. Eventual verification includes independent
sample arithmetic/rounding, saved decoded pixels and placement semantics,
strict no-gain/body-size decisions, shared identities/report/census/dedup,
repeat/ordinary-restore saves, async-only streams and source closure, exact
quota/cancel/cleanup/security diagnostics, fidelity/bytes/CPU/memory corpus
measurements. These checks remain deferred.

## Copied-image extension

I53-02 status: **implemented — verification deferred**. I53-01/02 and their
shared navigation/docs are integrated. The same route has **38 journeys and30 controls**:
the original17/18 plus **21 copied journeys and12 copied controls**.
No copied-source construction, save/reopen/reimport, HTTP or check has executed.

The21 new journeys are copied-raw, copied-asciihex, copied-ascii85,
copied-runlength, copied-lzw, copied-flate, copied-lzw-predictor,
copied-flate-predictor, copied-jpeg, copied-jpeg-hex, copied-jpeg-flate,
copied-shared-scopes, copied-mask-and-paint, copied-optional-hold,
copied-unknown-null, copied-jpx-hold, copied-inline, copied-all-options,
copied-protected, copied-calgray-hold and copied-decode-hold.

Original32×32 Gray source programs use ordinary samples or actual declared
lossless wrappers. LZW emits a clear before each literal to keep nine-bit codes;
its predictor2 case explicitly sets EarlyChange0 and preserves the native
horizontal differences. Flate prediction uses actual PNG Up rows/Predictor12.
ASCII85 and RunLength sources intentionally decode to zero samples. Fixed64×64
RGB JPEG source bytes retain their existing license; direct, ASCIIHex and Flate
wrappers use real DCT parameters rather than pretending an encoded program is
raw RGB. The JPX hold reuses the existing CodecRenderSample source producer and
its actual registered native JPEG2000 payload. No new binary asset is introduced.

The native shared-scopes graph paints one image directly and through nested
Forms, a native annotation normal appearance and a colored tiling cell. Actual
resource bindings retain an unused sibling image. All-options/protected import
two independent copies, then request all three I52 passes alongside reduction:
RemoveUnusedResources, RecompressStreams and DeduplicateResources. Reports keep
those pass counts distinct from changed image identities and shared references.
One imported identity receives one candidate and one report entry, even when
several programs paint it. An original4×2 PNG handle on the first page stays
within8×8 and supplies post-save old-handle use; copied candidates supply the
new reduction behavior rather than an unrelated authored image.

Mask-and-paint paints a Gray image also referenced as another image's SMask.
The reverse dependency excludes that mask from independent reduction and retains
the parent's mask policy. OC membership, CalGray, Decode and JPX exercise their
specific unchanged profiles. Unknown-null contains `/AMUnknown null`, which the
actual generalized source-image admission permits and the optimizer's closed
dictionary policy holds. This is an admitted Save candidate, not an import
failure relabelled as optimization. The separate content inventory is narrower
for this extra entry and inline image programs: those two journeys skip that
walker and disclose actual report/Open/import/semantic facts instead of invented
pixel facts. Nothing executes a renderer to work around an inventory limitation.

Copied-inline retains actual binary BI bytes alongside normal XObjects; it
requests lossy-only saves and does not promote/rewrite inline data. The
copied-inline-unused control requests I52 removal and expects the existing
UnsupportedFeature/PDF-060, OptimizationReason I52-resource-use-profile before
output. Its retry uses an ordinary save, not another unsupported removal request.

Copied-protected selects R6/AESV3 on every baseline/optimized/restored output.
The fixed teaching user password is `lossy-teaching-user`, documented for opening
these downloads. Credentials are private erasable caller arrays, never query
parameters or report fields. Output descriptors/keys/IVs come from existing
production security code; no home-made crypto or clear fallback is selected.
All four actual opens use that password and import into fresh inspection builders
before their source closes. Stream census/entry byte lengths and smaller-body
decisions include selected encryption length expansion; whole-file lengths are
shown separately. A restored ordinary save still uses protection and requests
neither lossy nor lossless optimization. No cryptographic correctness or timing
claim accompanies this unexecuted consumer.

Twelve added controls are copied-decoded-cap, copied-encoded-cap,
copied-stream-cap, copied-edges-cap, copied-storage-cap, copied-work-cap,
copied-diagnostics-cap, copied-output-cap, copied-pre-cancel,
copied-destination-open, copied-destination-close and copied-inline-unused.
They reuse the existing exact quota/cancel/destination controls against actual
imported candidates. Setup/close happens outside the expected Save catch.

Source PDFs and embedded acquisitions have64KiB ceilings; output remains four
1MiB slabs. Independent duplicate source graphs are held only for their bounded
imports and cleared afterward. All-options/protected use three pages; other
copied journeys use two. Existing builder/optimization/token/admission/async
limits above apply. Selected encryption additionally caps values4,096, string
bytes65,536, stream bytes1MiB, aggregate encrypted bytes4MiB, random bytes65,536,
encryption storage16MiB and work200million. The parent limits remain binding.

Deferred checks additionally include actual copied predictor/DCT decoded samples,
native/header/mask/OC/identity preservation, shared Form/AP/pattern resources,
inline byte retention, all-pass counts/census/dedup/reachability, encrypted body
sizes and source-close/reimport/repeat/restore behavior. No check or review gate
is added; these outcomes remain unverified selected implementation.
