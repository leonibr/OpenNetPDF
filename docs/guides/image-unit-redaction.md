# Whole image-unit redaction

`/redaction/images` consumes `RedactionImageSample.Run` and `Control` in the same
shared Web application. Whole-image removal includes simple ImageMask stencils and
valid DeviceGray/DeviceRGB/DeviceCMYK color-key images; sample replacement includes
unmasked and color-key masked XObject/inline images plus selected same-grid grayscale
soft-mask XObject cells; separate stencil erasure includes
simple normal/reversed-Decode XObject and inline stencils; permanent crop rewrites
sampled XObject/inline image data and placement — verification deferred; broader I64
remains in progress.
No generator, codec, PDF, Redact, reopen, HTTP request, build, render or check was
executed while authoring this consumer.

The 209 journeys, each with sync/async report and PDF-download links, are `xobject`,
`inline`, `reflection`, `shear`, `nonuniform`, `boundary`, `negative-origin`,
`rotation`, `outside-crop`, `shared-image`, `shared-pages`, `independent-pages`,
`sample-replacement`, `sample-inline`, `sample-shared`, `sample-cmyk`,
`sample-cmyk-inline`, `sample-cmyk16`, `sample-cmyk16-inline`,
`sample-cmyk-reverse`, `sample-cmyk-inline-reverse`, `sample-cmyk16-reverse`,
`sample-cmyk16-inline-reverse`, `sample-gray-reverse`, `sample-gray-inline-reverse`,
`sample-gray16-reverse`, `sample-gray16-inline-reverse`, `sample-rgb-reverse`,
`sample-rgb-inline-reverse`, `sample-rgb16-reverse`, `sample-rgb16-inline-reverse`,
`sample-low-gray1`, `sample-low-gray1-inline`, `sample-low-gray2`,
`sample-low-gray2-inline`, `sample-low-gray4`, `sample-low-gray4-inline`,
`sample-low-rgb1`, `sample-low-rgb1-inline`, `sample-low-rgb2`,
`sample-low-rgb2-inline`, `sample-low-rgb4`, `sample-low-rgb4-inline`,
`sample-low-cmyk1`, `sample-low-cmyk1-inline`, `sample-low-cmyk2`,
`sample-low-cmyk2-inline`, `sample-low-cmyk4`, `sample-low-cmyk4-inline`,
`color-key-sample-low-gray1`, `color-key-sample-low-gray1-inline`,
`color-key-sample-low-gray2`, `color-key-sample-low-gray2-inline`,
`color-key-sample-low-gray4`, `color-key-sample-low-gray4-inline`,
`color-key-sample-low-rgb1`, `color-key-sample-low-rgb1-inline`,
`color-key-sample-low-rgb2`, `color-key-sample-low-rgb2-inline`,
`color-key-sample-low-rgb4`, `color-key-sample-low-rgb4-inline`,
`color-key-sample-low-cmyk1`, `color-key-sample-low-cmyk1-inline`,
`color-key-sample-low-cmyk2`, `color-key-sample-low-cmyk2-inline`,
`color-key-sample-low-cmyk4`, `color-key-sample-low-cmyk4-inline`,
`sample-decode-gray`, `sample-decode-gray-inline`, `sample-decode-rgb`,
`sample-decode-rgb-inline`, `sample-decode-cmyk`, `sample-decode-cmyk-inline`,
`color-key-sample-decode-gray`, `color-key-sample-decode-gray-inline`,
`color-key-sample-decode-rgb`, `color-key-sample-decode-rgb-inline`,
`color-key-sample-decode-cmyk`, `color-key-sample-decode-cmyk-inline`,
`stencil-erase-xobject`, `stencil-erase-inline`,
`stencil-erase-xobject-reversed`, `stencil-erase-inline-reversed`,
`stencil-erase-shared`, `crop-xobject`, `crop-inline`, `crop-shear`, `crop-shared`,
`crop-sample`, `softmask-crop`, `softmask-crop-sample`, `form-image-shared`,
`form-inline-shared`, `nested-form-image-shared`, `nested-form-inline-shared`,
`hardmask-remove`, `softmask-remove`, `softmask-remove-shared`,
`jpx-alpha-page`, and `jpx-alpha-form-shared`,
`stencil-xobject`, `stencil-inline`, `color-key-xobject`, `color-key-inline`,
`color-key-cmyk-xobject`, `color-key-cmyk-inline`,
`color-key-sample-gray`, `color-key-sample-gray-inline`,
`color-key-sample-gray16`, `color-key-sample-gray16-inline`,
`color-key-sample-rgb`, `color-key-sample-rgb-inline`,
`color-key-sample-rgb16`, `color-key-sample-rgb16-inline`,
`color-key-sample-cmyk`, `color-key-sample-cmyk-inline`,
`color-key-sample-cmyk16`, `color-key-sample-cmyk16-inline`,
`cmyk-remove-xobject`, `cmyk-remove-inline`,
`no-match`, `leave-open`, `nonseekable`, `gray1`, `gray2`, `gray4`, `gray8`, `gray16`,
`rgb1`, `rgb2`, `rgb4`, `rgb16`, `hardmask-gray8-sample`,
`hardmask-gray8-sample-reversed`, `hardmask-gray8-crop-transformed`,
`hardmask-gray8-crop-sample`, `hardmask-gray8-shared-parent`,
`hardmask-gray8-nested-form`, `hardmask-gray8-remove-precedence`,
`hardmask-rgb8-sample`, `hardmask-rgb8-sample-reversed`,
`hardmask-rgb8-crop-transformed`, `hardmask-rgb8-crop-sample`,
`hardmask-rgb8-shared-parent`, `hardmask-rgb8-nested-form`,
`hardmask-rgb8-remove-precedence`, `hardmask-cmyk8-sample`,
`hardmask-cmyk8-sample-reversed`, `hardmask-cmyk8-crop-transformed`,
`hardmask-cmyk8-crop-sample`, `hardmask-cmyk8-shared-parent`,
`hardmask-cmyk8-nested-form`, `hardmask-cmyk8-remove-precedence`,
`pattern-cell-touching`, `pattern-cell-non-touching`,
`pattern-cell-boundary-contact`, `pattern-cell-multiple-paints`, and
`pattern-cell-cross-page`, `stamp-ap-matching`, `stamp-ap-nonmatching`,
`stamp-ap-boundary-contact`, `stamp-ap-shared-across-pages`,
`stamp-group-ap-matching`, `stamp-group-ap-nonmatching`,
`stamp-group-ap-boundary-contact`, `stamp-group-ap-shared-across-pages`,
`widget-ap-matching`, `widget-ap-nonmatching`, `widget-ap-boundary-contact`,
`widget-ap-shared-form`, and `widget-ap-shared-image`,
`checkbox-ap-off-state-image`, `checkbox-ap-on-state-image`,
`checkbox-ap-inactive-state-image`, `checkbox-ap-matching`,
`checkbox-ap-nonmatching`, `checkbox-ap-boundary-contact`,
`checkbox-ap-blank-state-preserved`, `checkbox-ap-shared-state-form`,
and `checkbox-ap-shared-image`,
`widget-group-ap-matching`, `widget-group-ap-nonmatching`,
`widget-group-ap-boundary-contact`, and `widget-group-ap-shared-across-pages`,
`group-softmask-matching`, `group-softmask-nonmatching`,
`group-softmask-boundary-contact`, `group-softmask-transformed`,
and `group-softmask-shared-cross-page`,
`group-image-matching`, `group-image-nonmatching`, `group-image-transformed`, and
`group-image-shared-cross-page`.
The fixed low-bit sources contain row-aligned packed samples; decoder output is
expanded to native sample values and rewritten with row alignment and zeroed
padding bits. These journeys demonstrate the API without claiming pixel/visual
verification.

I64-03X adds whole-unit removal for one DeviceRGB8 Image XObject that is the sole
paint in a direct page-rooted colored PatternType 1, PaintType 1, TilingType 1
pattern with a 1 by 1 box, unit steps, identity Matrix, and explicit indirect
resources. Page uses must select that pattern explicitly and fill one positive
rectangle with `re f` under identity CTM. Five fixed journeys cover touching,
non-touching, boundary contact, multiple fills and cross-page reuse. The four
pattern controls cover `RefuseShared`, an image also painted directly, extra cell
content and a Form-owned pattern alias. Selection uses the painted rectangle and
does not enumerate tiles; one cell rewrite therefore affects every actual paint
use of the pattern. `ImagePatternUses` reports physical image/pattern identities,
affected and collateral paint operations/pages, rewritten pattern count, and
reason/scope. The sample retains the 1 by 1 pattern geometry and reports resource
inventories; these are not tile-count or visual claims. Nested, uncolored, clipped,
transformed, transparency-bearing, non-page-owned and multi-paint cells remain
refused. The controls are `pattern-cell-refuse-shared`,
`pattern-cell-direct-image-refusal`, `pattern-cell-nested-content-refusal`, and
`pattern-cell-ownership-refusal`; they expect `I64-image-pattern-shared` for the
sharing policy and `I64-image-pattern-closure` for unsupported ownership/cell
structure. Verification remains deferred.

Whole-unit requests use `PdfRedactionOptions.ImageRemovalRegions`; sample requests
use `ImageSampleReplacementRegions`; `ImageCropRegions` specifies image area to keep;
existing `Regions` remains path-only. Bounds are finite positive rectangles in
unrotated page-default user space. The normal teaching region is `[10,10,80,80]`,
negative-origin uses `[-100,-80,-20,0]`, and no-match uses `[100,70,110,80]`.
Selection conservatively encloses the actual transformed image unit square,
including boundary contact. Rotation and CropBox do not convert these coordinates.
Conservative bounds may overselect a complete image; no per-pixel precision or
minimal removal is promised.

Whole-unit removal removes a complete image invocation. Crop journeys keep the
largest rectangular block of complete source-cell footprints inside the requested
page-space rectangle. The four transformed cell corners must be contained; uncertain
arithmetic excludes the cell. A linear-time histogram scan selects the maximum-area
cell rectangle with O(width) scratch. A temporary graphics-state transform maps the
rewritten unit image back onto the retained source rectangle, preserving cell page
locations. Source dimensions and row-aligned bodies are rewritten; no clip, /BBox,
overlay or page rasterization is used. Shared aliases receive the same crop transform,
and collateral uses/pages are reported. Crop can compose with selected-sample edits.
Whole-unit removal supersedes crop for the same invocation. Same-grid 8-bit
DeviceGray `/SMask` XObjects can be cropped with the parent and can receive selected
sample replacement: crop uses the exact parent cell rectangle, and selected parent
cells are replaced with black while matching mask cells are set to the opaque Decode
endpoint. The detached `ImageSoftMasks` report contains rewritten resource identities,
dimensions and selected/rewritten cells without exposing samples. A mask stream must
have one unambiguous parent and no independent image use. `Interpolate true`, empty
retained geometry, singular/overflowing transforms, other independent masks, inline
soft masks, intrinsic alpha, Matte and unproved closures are refused. The report exposes original
and retained dimensions, discarded cells and retained source-cell bounds. These are
implementation claims with runtime/output verification deferred.

`form-image-shared` places an XObject image, and `form-inline-shared` places an
inline image, in an explicitly resourced Form XObject; both invoke that Form twice
under different page transforms. `nested-form-image-shared` and
`nested-form-inline-shared` put the image in an explicitly resourced child Form,
inside a shared parent Form invoked twice under different transforms. Direct and
nested page-rooted Forms use the composed page/Form/image transform. Each physical
Form stream is rewritten at most once, and selected edits propagate through every
classified invocation path. `ImageFormUses` reports affected/collateral invocation
paths and pages using the full ancestor path. `RefuseShared` returns
`I64-image-form-shared` for a shared changed Form or image. The `form` control uses
a nested child whose `/Resources` depends on its parent and expects
`I64-image-form-profile`. Inherited or context-dependent resources, non-page Form
owners, appearances, patterns, transparency or optional-content groups, and
marked-content Forms remain refused.

`hardmask-remove` removes an admitted parent image together with its exclusively
owned indirect `/Mask` ImageMask XObject. The detached `ImageHardMasks` report
identifies parent/mask resources and affected paint uses. A mask shared by another
parent, painted independently, or referenced through another owner refuses with
`I64-image-mask-shared`. Sample replacement, stencil erasure and crop remain
unsupported for hard-masked parent images; inline hard masks are unsupported too.

`softmask-remove` removes a whole parent image and its exclusively owned indirect
soft mask when the mask is a same-grid 8-bit DeviceGray Image XObject with finite
Decode `[0 1]` or `[1 0]`, `/Interpolate false`, and an admitted filter/
DecodeParms profile. Whole-unit removal validates stream framing and metadata but
does not decode image samples or require decoded-row completion; codec defects only
detectable by decoding remain uninspected because both streams are retired.
The parent must otherwise match an admitted whole-unit removal profile. The mask
cannot have another parent, alias, resource role or paint use. The operation works
for ordinary page images and explicit-resource, page-rooted direct or nested Forms.
`RemoveAllAffectedUses` retires all classified parent/mask paints and reports
collateral paths; `RefuseShared` refuses another parent paint or a changed shared
Form before output. The detached `ImageSoftMaskRemovals` report identifies retired
mask resources and parent/mask paint-use totals without exposing image samples or
storage locations. A shared or independently painted mask refuses with
`I64-image-mask-shared`.

Inline masks, other hard-mask combinations, associated or unsupported intrinsic-alpha
profiles, `/Matte`, other soft-mask profiles, unsupported image profiles,
incomplete or non-page mask ownership,
inherited/context-dependent Forms, non-page Form owners, and unsupported
semantic/transparency/optional-content cases remain refused. Reopened inventories
and reports are observations, not pixel, visual, security, interoperability or
release proof.

The `jpx-intrinsic-alpha-remove` journeys remove a whole JPX Image XObject whose
metadata explicitly declares `/SMaskInData 1` (unassociated alpha), positive
`/Width` and `/Height`, DeviceGray or DeviceRGB, and an admitted `/JPXDecode`
filter/DecodeParms profile. The selected image is retired as a complete unit,
including its codestream alpha plane. Admission uses dictionary metadata and stream
framing only; it does not decode the codestream, verify actual alpha/channel facts,
or prove the fixture's alpha pixels. Page and explicit-resource nested-Form uses
retain the established shared-content policy. `/SMaskInData 2`, missing dimensions
or color space, inline JPX, other channel/color profiles, and any mask/`/Matte`
combination remain refused. Crop and intrinsic-alpha sample replacement outside
the precise I64-03S/T RGB8 profile below remain refused.

The `jpx-intrinsic-alpha-sample` journeys use the decoder-confirmed unassociated
RGB8 subset of that JPX profile for selected-cell replacement. The operation fully
decodes matching color and alpha planes, writes selected color cells as native RGB
black, and sets only their matching alpha samples to 255 so they cannot reveal
covered content. Unselected decoded RGB and alpha samples are preserved. Output is
a fresh Flate DeviceRGB parent plus a same-grid 8-bit DeviceGray `/SMask`; the
source JPX filter/codestream, ignored `/Decode`, and `/SMaskInData` are removed.
The detached `ImageIntrinsicAlpha` fact reports each rewritten physical parent,
original dimensions, materialized masks, affected pages/paint uses and selected
alpha samples made opaque (counted once per physical alpha plane); it contains no
image bytes or storage locations. Decoder mismatch, truncation,
incomplete rows, missing alpha, cancellation and resource-limit failures remain
errors, never successful refusal results. Only actual decoder-confirmed unassociated
RGB8 alpha is rewritten; DeviceGray/RGB16, associated alpha, inline JPX, Matte,
external-mask combinations, other profiles and unsupported semantic or non-page
ownership remain refused. Reopened inventories and report values are observations,
not pixel, visual, security, interoperability or release proof.

The `jpx-intrinsic-alpha-crop` journeys permanently crop the same decoder-confirmed
RGB8 unassociated JPX profile. Crop selection keeps the largest nonempty rectangle
of complete transformed source cells inside the requested region; it may discard
additional cells to preserve rectangular output. A fresh DeviceRGB8 parent and
same-grid DeviceGray8 `/SMask` contain identically cropped, fully decoded planes,
and placement wrappers preserve the original appearance geometry. The
`jpx-intrinsic-alpha-crop-sample` journey applies selected black/opaque-alpha
replacement in original source coordinates before slicing both planes. Nested
shared-Form uses follow the existing shared-content policy; divergent crop windows,
`RefuseShared`, empty crops and uncertain geometry refuse before output. Crop
reports reuse `ImageCrops` for retained bounds, dimensions, discarded cells and
collateral uses; `ImageIntrinsicAlpha` reports the materialized mask and aggregate
affected pages/uses. Other alpha/color profiles, interpolation, inline JPX, Matte,
external masks and non-page ownership remain refused. Reopened inventories and
reports are observations, not pixel, visual, security, interoperability or release
proof.

The `hardmask-*` journeys edit the exact DeviceGray8 plus same-grid one-bit
ImageMask XObject profile. Admission requires full decode, identity parent Decode,
the existing one-bit mask Decode polarities, and proven exclusive ownership of the
mask through the parent `/Mask` edge. Selected gray cells become zero; the mask bit
is set to whichever raw endpoint the source Decode renders fully opaque. Crop
selects and slices identical cells from both planes, and the composed journey
applies selected replacement before cropping. New parent and packed mask streams
are row-aligned with unused mask padding cleared. `ImageHardMaskRewrites` reports
the physical pair once; `ImageCrops` reports retained bounds and collateral use;
`ImageHardMasks` retains whole-unit removal facts when removal supersedes edits.
Shared parent edits follow the selected policy, but independently painted/shared
mask ownership refuses. Inline pairs, soft masks, color-key arrays, interpolation,
unsupported parent profiles and non-page ownership remain refused. Reopened
inventories and report values are observations, not pixel, visual, security,
interoperability or release proof.

The `jpx-gray-alpha-*` journeys use a separate offline-authored 16×16 JP2 with
one Gray8 channel and one unassociated 8-bit alpha channel; the existing RGB
fixture is not relabeled as grayscale. The fixed DeviceGray8 XObject must pass
the same decoder-confirmed `/SMaskInData 1`, matching-dimension, no-interpolation,
no-external-mask profile. Selected gray cells become zero and corresponding alpha
cells become 255; crop slices both planes to the same retained bounds, and the
combined journey edits source coordinates before slicing. Output materializes a
fresh DeviceGray8 parent plus a same-grid DeviceGray8 `/SMask`. Direct and nested
Form journeys cover shared propagation, with fixed controls for divergent windows,
`RefuseShared`, associated alpha and unsupported profile facts. The fixture README
records its offline authoring and literal sample facts. These are documented
capabilities with verification deferred; no pixel, visual, security,
interoperability or release proof is claimed.

Sample-replacement journeys
select unmasked or valid color-key masked DeviceGray/DeviceRGB/DeviceCMYK 1/2/4/8/16-bit
XObjects and inline images.
Each space accepts finite component Decode pairs when a native endpoint maps
exactly to process black (an omitted array defaults to `[0 1]`). Color-key masked
journeys are admitted only when the mask does not hide the replacement-black
endpoint. Selected Gray/RGB
cells become black (zero after Decode); CMYK cells become process black
(C=M=Y=0, K=1 after Decode). The matching encoded endpoint is written and the
Decode mapping is preserved. Pairs without an exact black endpoint remain refused.
If the source codec ignored Decode (JPX), its now-inapplicable dictionary entry is
dropped from the unfiltered output so it cannot become active after rewriting.
For 1/2/4-bit images, output
rows are packed most-significant-sample first and independently byte-aligned,
with unused low bits zero. They read native rows using existing
sampled/JPEG decoders when those decoders report matching profile facts and require
exact completion. The fixed CMYK journeys use ASCIIHex; other DeviceCMYK filters
are admitted only when the existing reader reports matching facts and completes.
A conservative inverse-transformed rectangle selects source
cells, expanded for bilinear interpolation support and edge clamping; cell footprints
are treated as closed, so boundary contact can select adjacent cells. The replacement
is a fresh unfiltered lossless stream. Selected and collateral cells are reported;
all aliases of that physical XObject share the replacement. Inline replacements use
a fresh canonical BI/ID body with ASCIIHex framing, so sample bytes cannot be read
as an `EI` terminator. No original compressed
body is retained in the output. This is a new full rewrite, not an annotation,
overlay, clipping trick, ordinary content-edit erasure claim or page rasterization.
Actual shared physical image identities propagate to every surviving use, including
shared root-program occurrences. Independent duplicates remain independent even
when their original bytes match. `RefuseShared` rejects instead of leaving an old
selected original behind a private replacement.

The whole-removal profile is clear, untagged ordinary page images: unmasked
DeviceGray/DeviceRGB/DeviceCMYK with explicit BPC 1/2/4/8/16 and actual admitted filters,
valid color-key `/Mask` arrays for DeviceGray/DeviceRGB/DeviceCMYK with two bounded
integer sample limits per component. Sample replacement preserves valid color-key
arrays while changing only selected decoded samples; it refuses before output if
the replacement black value would itself be transparent under every component
range. The whole-unit profile also has
simple `/ImageMask true` stencil XObjects/inline images with one-bit samples, no
ColorSpace, `/Mask` or `/SMask`, and no explicit BPC other than 1. Whole-image
requests remove their complete paint invocation. Separate stencil-erasure requests
set selected native samples to the transparent endpoint under `[0 1]` or `[1 0]`,
preserving polarity and propagating selected cells to all shared XObject aliases.
Inline samples use their source stream/offset identity. This does not erase other
copies of a shape or content elsewhere in the document.
Exact inline images use existing bounded binary/filter/codec end-state grammar;
no EI substring scan is used. Retained inline payloads pass through typed binary
emission rather than an ASCII text conversion. Canonical containing-program
rewriting and private resource-root pruning remove selected invocations and
obsolete bindings. The actual final serializer inventory must pass the mandatory
runtime retirement audit before caller output. That invariant is not a deferred
workflow check and is not replaced by a public inventory or plaintext scan.

Other soft-mask profiles,
unsupported
semantic/alternate resource closure, inherited/context-dependent Form resources,
and non-page-rooted Form uses remain explicit refusals. Legal JPX headers omitting
ColorSpace/BPC are explicitly held rather than guessed or decoded solely for
deletion. Existing rendering/codec support is not weakened. Finer cell selection,
masks/alpha/Matte, additional color/codec profiles, appearances, patterns, tiling,
and broader semantic repair remain required later I64 outcomes. This example does
not complete full I64 or claim text/path secrets have been removed by image-only
requests. A path-region hit on an unremoved image retains I63-image-required.

Each journey obtains actual source image/path inventories, performs two independent
redactions against one immutable caller-owned source, observes that source again,
and reopens both outputs. Source/scratch close before the result or download is
returned. The first output is downloadable; other owned bytes retire. Public
reopened inventories are observations, not an independent security audit, decoded
pixel comparison, visual proof, interoperability evidence or release acceptance.

The 155 controls include `soft-mask`, `shared-soft-mask`, `softmask-remove`,
`softmask-remove-shared`, `softmask-remove-refuse-shared`,
`softmask-remove-shared-mask`, `jpx-alpha-refuse-shared`,
`jpx-alpha-sample-refusal`, `jpx-alpha-crop-refusal`,
`jpx-alpha-associated-refusal`, `shared-hard-mask`,
`hard-mask-sample`, `form`, `form-refuse-shared`, `singular`, `refuse-shared`,
`unremoved-image`, `images-cap`, `pixels-cap`, `samples-cap`, `dimension-cap`,
`row-cap`, `image-bytes-cap`, `decoded-cap`, `rewritten-cap`, `output-cap`,
`scratch-cap`, `work-cap`, `missing-factory`, `nonempty-scratch`,
`invalid-region`, `pre-cancel`, `destination-prefix`, `destination-dispose`,
`nested-form-refuse-shared`, `stamp-ap-refuse-shared`,
`stamp-ap-direct-image-refusal`, `stamp-ap-rollover-refusal`,
`stamp-ap-down-refusal`, `stamp-ap-state-dictionary-refusal`, and
`stamp-ap-semantic-owner-refusal`, `group-image-refuse-shared`,
`group-image-non-isolated`, `group-image-knockout`, `group-image-extra-content`,
`group-image-nested-owner`, `group-image-appearance-owner`,
`group-image-pattern-owner`, and `group-image-masked-image`. I64-04B adds
`pattern-group-refuse-shared`, `pattern-group-direct-image-alias`,
`pattern-group-direct-group-alias`, `pattern-group-extra-cell-content`,
`pattern-group-extra-group-content`, `pattern-group-non-isolated`,
`pattern-group-knockout`, `pattern-group-masked-image`, and
`pattern-group-non-page-owner`. I64-04C adds
`stamp-group-ap-refuse-shared`, `stamp-group-ap-direct-image-alias`,
`stamp-group-ap-rollover-refusal`, `stamp-group-ap-down-refusal`,
`stamp-group-ap-state-dictionary-refusal`,
`stamp-group-ap-semantic-owner-refusal`,
`stamp-group-ap-extra-content-refusal`,
`stamp-group-ap-non-isolated-refusal`, `stamp-group-ap-knockout-refusal`,
`stamp-group-ap-masked-image-refusal`, `stamp-group-ap-transform-refusal`,
`stamp-group-ap-rect-refusal`, `stamp-group-ap-form-profile-refusal`, and
`stamp-group-ap-group-profile-refusal`. I64-04D adds
`widget-ap-refuse-shared`, `widget-ap-state-map`, `widget-ap-rollover`,
`widget-ap-down`, `widget-ap-as`, `widget-ap-value`,
`widget-ap-default-value`, `widget-ap-hierarchy`,
`widget-ap-multiple-widgets`, `widget-ap-need-appearances`,
`widget-ap-mk-icon`, `widget-ap-action`, `widget-ap-tagged-objr`,
`widget-ap-direct-image-alias`, and `widget-ap-other-resource-alias`.
I64-04E adds `checkbox-ap-refuse-shared`, `checkbox-ap-extra-state-key`,
`checkbox-ap-as-v-mismatch`, `checkbox-ap-invalid-as`,
`checkbox-ap-invalid-v`, `checkbox-ap-invalid-dv`, `checkbox-ap-rollover`,
`checkbox-ap-down`, `checkbox-ap-action`, `checkbox-ap-need-appearances`,
`checkbox-ap-multiple-widgets`, `checkbox-ap-tagged-objr`,
`checkbox-ap-direct-image-alias`, and `checkbox-ap-other-resource-alias`.
I64-04F adds `widget-group-ap-refuse-shared`, `widget-group-ap-masked-image`,
`widget-group-ap-rollover-refusal`, `widget-group-ap-down-refusal`,
`widget-group-ap-as-refusal`, `widget-group-ap-state-dictionary-refusal`,
`widget-group-ap-extra-content-refusal`,
`widget-group-ap-non-isolated-refusal`, `widget-group-ap-knockout-refusal`,
`widget-group-ap-direct-image-alias`, `widget-group-ap-need-appearances`,
`widget-group-ap-action`, `widget-group-ap-tagged-objr`,
`widget-group-ap-transform-refusal`, and `widget-group-ap-rect-refusal`.
I64-04G adds `group-softmask-refuse-shared`,
`group-softmask-independent-mask`, `group-softmask-second-parent`,
`group-softmask-matte`, `group-softmask-combined-mask`,
`group-softmask-non-page-group-owner`, `group-softmask-pattern-owner`,
and `group-softmask-mask-alias`.
They retain narrow actual PDF-053 reason, PDF-080 Max-property, argument,
original-token cancellation and teaching destination-failure handling. Setup and
unrelated source/codec/I/O errors propagate. Destination-only disposal failure is
reported as CleanupFailed. Pre-output refusal cannot return successful removal;
final transport failure may leave a prefix of an audited candidate.

Teaching source, per-output and scratch capacities are 64 KiB. Image limits are
MaxImages64, MaxImagePixels1,048,576, MaxImageSamples4,194,304,
MaxImageDimension4,096, MaxImageRowBytes16,384 and MaxImageEncodedBytes262,144.
They compose with positive limits for requests4, pages2, program objects64,
invocations128, edges4,096, depth16, paint units256, path segments4,096,
decoded/rewrite bytes256KiB each, accounted storage32MiB, work100million and
diagnostics256. Controls reduce the chosen cap to1. Existing reader limits stay
binding. Operation deadlines are cooperative30seconds and request deadlines180seconds;
these settings are not measured memory or throughput promises.

The page uses immediate shared admission with429/no queue, fixed allowlists and
no-store/nosniff. No uploads, arbitrary removal text, URLs, network, credentials or
host paths are accepted. Strict async source/scratch/output and disposal behavior
is reused from the actual sample transports. HTTP writes are awaited before the
IDisposable result clears its output. Reports are detached from the closed source.

The guarantee concerns the new resulting artifact and the selected approved
content/resource scope. Original files, caller buffers, earlier downloads, backups
and external storage remain outside it. Identical secrets in independent images,
metadata or attachments are not selected by resemblance. I65 sanitization and a
global forensic absence claim are not silently implied. Independent adversarial,
encoded/decoded closure and release verification remain deferred.

I64-03Y adds whole-image removal from one untagged page-owned Stamp annotation
whose explicit `/AP /N` is a direct Form reference. The normal appearance Form
must have explicit resources, a `[0 0 w h]` BBox, omitted or identity Matrix,
and a content stream containing only balanced `q`, `[w 0 0 h 0 0] cm`, one image
`Do`, and `Q`. The admitted image remains the existing unmasked DeviceRGB8
identity-Decode, non-interpolated whole-unit profile. The annotation Rect must
match the Form dimensions, so the mapping is translation-only; closed rectangle
contact selects the complete image using `ImageRemovalRegions`.

The operation preserves the annotation and explicit `/AP /N`, redirects it to a
fresh empty Form, and retires the old image and appearance Form. If several
enumerated untagged Stamp annotations share the same physical Form,
`RemoveAllAffectedUses` rewrites it once and reports propagated and collateral
owners/pages. `RefuseShared` refuses before output if the changed image or Form
has additional uses. The detached `ImageAppearanceUses` facts identify source
objects and owner/page counts without exposing annotation strings or image bytes.
The demo's reopened inventories and bounded refusal reasons are observations;
they do not prove visual appearance, pixels, global security, interoperability,
or release readiness. Widgets, tagged or semantic/reply annotations, `/R` and
`/D` appearances, state dictionaries, inherited or non-page owners, and complex
appearance programs remain outside this exact profile. Verification remains
deferred.

I64-04A adds whole-image removal when one unmasked DeviceRGB8 image is the sole
paint in a direct page-rooted isolated transparency-group Form. Require explicit
Form resources, `/BBox [0 0 w h]`, omitted or identity Matrix, and exactly one
balanced `q`, finite invertible `cm`, image `Do`, and `Q` mapping the unit square
onto the complete BBox. The group dictionary must be exactly an isolated,
non-knockout `/DeviceRGB` transparency group; the image retains the existing
unmasked identity-Decode, non-interpolated profile. Selection uses the transformed
image envelope in page-default space; the complete image fills the group box.

One physical group is rewritten to an empty isolated Form and shared direct
page-rooted invocations follow `RemoveAllAffectedUses` or refuse under
`RefuseShared`; affected and collateral invocations/pages appear in detached
`ImageGroupUses`. The four fixed journeys cover matching and nonmatching regions,
a transformed invocation, and cross-page sharing. Eight controls cover sharing,
non-isolated/knockout groups, extra content, nested/appearance/pattern owners, and
masked-image refusal (`I64-image-mask`). The sample reports inventories and
bounded outcomes without proving pixels, appearance, security, interoperability,
or release readiness. Pattern-cell, Stamp-appearance, nested-group, alternate
blend-space, optional-content and multi-paint group profiles remain refused.
Verification remains deferred.

I64-04B adds the exact I64-03X colored 1×1 tiling-pattern cell → I64-04A
isolated DeviceRGB group → unmasked DeviceRGB8 image chain. The cell contains
only balanced `q`, a finite invertible matrix mapping the unit cell to the full
group BBox, one group `Do`, and `Q`. Selection uses the page-space pattern fill;
the library does not enumerate tiles. It empties the physical group once while
preserving the pattern cell and reports actual affected/collateral pattern paint
operations and pages through detached `ImagePatternGroupUses`. Sharing propagates
to all actual page-rooted pattern paints under `RemoveAllAffectedUses`; `RefuseShared`
fails before output when another paint depends on the changed group/pattern.

The six fixed journeys cover touching, non-touching, boundary contact, transformed
cell placement, multiple paints, and cross-page reuse. Nine controls cover shared
refusal, direct image/group aliases, extra cell/group content, non-isolated and
knockout groups, masked-image refusal (`I64-image-mask`), and a non-page owner.
Inventories and retained geometry are sample observations only; they are not tile,
pixel, visual, security, interoperability, or release proof. Other pattern/group
profiles and owners remain refused. Verification remains deferred.

I64-04C adds whole-image removal for one untagged page-owned Stamp annotation
whose direct `/AP /N` Form is itself the isolated, non-knockout DeviceRGB
transparency group. The sole unmasked DeviceRGB8 image fills the Form BBox, whose
dimensions match the annotation `/Rect`; placement is translation-only. Closed
rectangle contact selects the whole appearance image. The Form remains as an
empty isolated group and every annotation retains its `/AP /N` reference.

The four journeys cover matching, nonmatching, boundary contact and a shared AP
across pages under `RemoveAllAffectedUses`. Fourteen controls cover
`RefuseShared`, direct image aliases, rollover/down/state alternatives, semantic
ownership, extra content, group-profile and image-mask refusals, and mismatched
transform/Rect profiles. Shared eligible AP use propagates to every referring
Stamp; affected and collateral annotation/page facts appear in detached
`ImageAppearanceGroupUses`. These inventories and reopened outputs are sample
observations, not visual, pixel, security, interoperability or release proof.
Widgets, tagged or semantic annotations, alternate appearance states, indirect
or shared unclassified owners, nested content, other group/color/image profiles,
and non-translation placement remain refused. Verification remains deferred.

I64-04D adds whole-image removal from one untagged merged root pushbutton
field/Widget whose direct `/AP /N` is one image-only Form. The same indirect
dictionary remains both the root `/AcroForm /Fields` entry and page `/Annots`
entry in output; no separate child Widget is synthesized. Selection uses the
Widget `/Rect`, which maps exactly to the Form BBox. The five journeys cover
matching, nonmatching, boundary contact, multiple Widgets sharing one eligible
Form, and distinct eligible Forms sharing one image. Fifteen refusal controls
cover shared-policy refusal, state/rollover/down appearances, field values,
hierarchy and extra Widgets, `NeedAppearances`, icon/action metadata, tagged
OBJR ownership, and direct or other-resource aliases. Shared eligible AP/image
use propagates under `RemoveAllAffectedUses`; detached
`ImageWidgetAppearanceUses` report selected, propagated and collateral Widgets
and pages. Any source structure tree or I46 OBJR association is refused because
this candidate path does not preserve structure. Checkbox state maps and group
appearance Forms are separate profiles. Verification remains deferred.

I64-04E adds whole-image removal from one untagged merged root Checkbox
field/Widget whose `/AP /N` is exactly a two-key `/Off` plus one on-state map.
Each state points directly to an image-only Form or an explicitly empty Form.
The Widget's `/AS` must agree with effective `/V`; `/V`, `/DV`, `/AS`, state
keys and key presence remain unchanged. A selected image removes every
image-bearing state Form for that physical image, including an inactive state,
while empty Forms and both map entries remain. Nine journeys cover Off/on and
inactive image states, matching/nonmatching/boundary selection, empty-state
preservation, and shared Form/image use. Fourteen controls cover invalid state
maps/values, `/R`/`/D`, actions, NeedAppearances, multi-Widget hierarchy, tagged
OBJR and resource aliases. Detached `ImageWidgetStateAppearanceUses` reports
resource and Widget counts/pages without exposing field or state names. Checkbox
state values are never cleared or remapped. Verification remains deferred.

I64-04F composes the exact 04D merged pushbutton Widget profile with one 04A
isolated, non-knockout DeviceRGB transparency-group normal appearance. Its sole
image is an unmasked DeviceRGB8 resource filling the group BBox; the BBox matches
the Widget Rect dimensions and placement is translation-only. Selection uses
the Widget Rect. Each affected physical AP group is emptied once while retaining
the Widget, page slot, `/AP /N`, and group metadata; the image resource and source
image/Form bodies are retired. Eligible shared AP groups propagate under
`RemoveAllAffectedUses`; `RefuseShared` rejects additional actual use. Detached
`ImageWidgetGroupAppearanceUses` reports physical resources and selected,
propagated and collateral Widgets/pages. Four Web journeys cover matching,
nonmatching, boundary contact and shared AP propagation across pages; fifteen
controls cover `RefuseShared`, mask/alternate appearance/group profile/alias,
tagged-owner and transformed-Rect refusals. Checkbox/radio states, Stamp owners, nested groups,
patterns, non-RGB profiles and unsupported group content remain outside this
profile. Verification remains deferred.

I64-04G extends the direct page-rooted 04A isolated group with one exact 03Q
same-grid 8-bit DeviceGray soft-mask pair. The group binds exactly the RGB parent
and its independent mask but paints only the parent. Removal is metadata-only:
the parent and exclusively owned mask are both retired without decoding samples;
the group remains as an empty isolated group with its page invocation and
unrelated resources preserved. Selection uses 04A transformed image-unit
geometry. Shared physical uses propagate under `RemoveAllAffectedUses`, while
`RefuseShared` rejects other group/resource uses. `ImageGroupSoftMaskUses`
reports parent/mask/group identities, group invocations and affected/collateral
pages; image and mask retirement remain distinct. The Web sample covers
selection, transformed use, sharing, independent mask paint/second-parent,
Matte/combined-mask and non-page-owner refusals. Hard masks, intrinsic alpha,
inline images, nested/pattern/AP groups and sample/crop rewrites remain outside
this profile. Verification remains deferred.

I64-04H composes the direct 04A isolated group with one exclusive 03O one-bit
ImageMask resource. The DeviceRGB8 parent points to the mask with `/Mask`, while
the group explicitly binds both resources and paints only the parent. Neither
stream is decoded for whole-unit removal. For a selected group use, the sole
parent `Do` and both bindings are removed, and the parent and mask are retired;
the empty group and page invocation remain. Sharing follows the existing
policies; detached `ImageGroupHardMaskUses` reports parent/mask/group identities,
invocations and pages, with mask retirement distinct from image totals. The Web
sample covers selection, transform and sharing plus independent mask paint,
second-parent, combined soft-mask/Matte and AP/pattern/other-Form refusals.
It adds five journeys and eight refusal controls, bringing the shared route to
214 journeys and 163 controls.
Soft masks, intrinsic alpha, color-key, inline/nested owners and sample/crop
rewrites remain excluded. Verification remains deferred.

I64-04I extends the same direct page-rooted group profile to an I64-03R
DeviceRGB JPX image declaring `/SMaskInData 1`. Admission and selection use
metadata only; codestream decoding and channel discovery are outside this
whole-unit removal. The JPX image fills the group BBox, so boundary contact
selects conservatively. Removal empties the group, preserves its page invocation,
and retires the whole JPX stream. `ImageGroupIntrinsicAlphaUses` reports image
and group identities with affected/collateral invocations and pages. Associated
alpha, masks/Matte, unsupported filter or color profiles, aliases, and non-page
owners remain refused. The shared sample adds five journeys and fourteen refusal
controls, bringing `/redaction/images` to 219 journeys and 177 controls.
Verification remains deferred.

I64-04J extends the I64-03Y image-only normal-appearance profile to one inert,
untagged, page-owned Square annotation. The Rect must map exactly to the admitted
Form BBox; only `/AP /N` is allowed. Selection preserves the annotation and AP
reference while replacing each eligible shared Form with an empty Form and
retiring the old Form/image bodies. Style or alternate appearances, contents,
tagged/OBJR ownership, non-page owners, and unsupported image or AP structures
remain refused. `ImageSquareAppearanceUses` reports selected, propagated, and
collateral Squares and pages. The shared sample adds four journeys and fourteen
controls, bringing `/redaction/images` to 223 journeys and 191 controls.
Verification remains deferred.
