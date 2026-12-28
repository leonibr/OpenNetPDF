# Managed page rendering

I47-01/02/03/04A/05/06, I48-01A/01B/01C/01D/02A/02B/02C/03/04 and I49-01/02 are implemented — verification deferred. The managed path rasterizer,
selected TrueType glyph rendering, owned pixel API, sync/async PNG and shared Web consumers are
connected. No render, handler, browser or automated check has run; this is not
verified fidelity or release readiness.

The optional Rendering package consumes Core source interpretation and actual
Text/Graphics algorithms. Core has no package dependencies. Rendering uses the
original live document under its exclusive operation guard; it does not render
extracted text or a rewritten approximation of the source PDF.

```csharp
using PdfRenderedPage pixels = await PdfRasterizer.RenderAsync(document, 0,
    new PdfRenderOptions
    {
        Dpi = 96,
        Background = new PdfRgba32(255, 255, 255, 255),
        Limits = new PdfRenderLimits
        {
            MaxWidth = 512,
            MaxHeight = 512,
            MaxPixels = 262144,
            MaxOutputBytes = 1048576,
            MaxAccountedStorageBytes = 67108864
        }
    }, token);

byte[] row = new byte[pixels.Stride];
pixels.CopyRow(0, row);
// Consume row as tightly packed, straight-alpha sRGB R,G,B,A bytes.
```

Successful pixels are owned by the returned object and stay usable after the
document closes. Dispose clears/releases them; subsequent copies fail. Metadata
and the detached report remain readable. No borrowed byte-array or Memory getter
can outlive ownership accidentally. Copy operations use the retained cumulative
MaxWork allowance, including render work, and charge copied bytes before changing
the destination. Additional copies can exhaust it. They do not consult the old
render token/deadline after publication; disposal always releases storage.

Page boxes and regions use unrotated PDF points. Source rotation and the explicit
additional rotation are applied before output sizing. Output has a top-left
origin, checked positive dimensions, tightly packed rows and explicit background
alpha. Dpi, dimensions, pixels, output bytes, decoded bytes, paths, glyphs,
resources, working storage, cumulative work and deadlines all have finite limits.
Limits do not silently resize the requested image. Rendering must complete all
required paint before returning pixels; failures return no partial image.

The initial01 scope includes actual Gray/RGB fills, strokes, clipping, caps,
joins, dashes and transforms, plus simple embedded TrueType glyph fills. Visible
glyphs use source GIDs and PDF positioning, without Unicode reshaping or font
bytecode. Unhinted rendering has a low-DPI fidelity limitation. I47-03 extends
this to composites, metric roles, all text modes and explicit bindings below.
Other visible font profiles retain their explicit admission holds.
I47-06 executes original-source Form invocations and native transparency groups.
Legal selected inline images and I37-backed optional-content state are now
integrated; see [31 layer journeys/nine controls](layer-rendering.md). Normal ordinary/widget AP execution is integrated; see [51 appearance journeys/eight controls](appearance-rendering.md). A preserved resource is not proof
that it renders.
Selected native shadings1–7, shading patterns, calculator functions and advanced
codec rendering are integrated; see the [shading](shading-rendering.md) and
[codec](codec-rendering.md) guides for exact profiles and remaining holds.
Colored/uncolored native tiling is also integrated; see its [grid/replay contract and24 journeys](tiling-rendering.md).
Unsupported visible semantics must fail rather than produce missing artwork.
The initial stroke implementation explicitly refuses singular final transforms,
including hairlines, with UnsupportedFeature/PDF-040 and
SingularRenderStrokeTransform. It does not label valid finite input malformed
or guess at a stroke. This is a remaining rendering profile, not a claim of
support for every finite CTM; its follow-through remains required for I47.
No host fonts, files, downloads, external resources or actions are implicit.

The [transparency guide](transparency-rendering.md) documents23 integrated Web
journeys/two controls for all16 blend modes, alpha/shape, isolated/nonisolated
knockout groups, declared-space/B2A color conversion, Alpha/Luminosity masks,
captured coordinates/BC/TR0/2/3, text knockout and combined fill/stroke. Group
planes retain native components rather than flatten all intermediate groups to
sRGB. Source interpretation and cleanup remain under the existing guard/async
dispatcher. Unprofiled CMYK, unavailable color inverses, overprint and unsupported
visible families still fail. No independent pixel or lifetime check has run.

Twelve fixed consumers are integrated at `/render/paths`: combined paths/text, fill
rules, stroke styles, clipping, curves, transforms, nonzero origins/crop boxes,
rotation, transparent background, embedded text, thin/flat fills and degenerate
stroke/dash geometry. Flat/zero-width rectangles and coincident points remain
distinct from a lone move; no source is an executed pixel oracle.
Four narrow refusal consumers
cover width/pixel/output-byte caps and pre-cancellation, with valid source
acquisition outside the rendering catch. None runs automatically. The supplied font is the
sample's licensed ABeeZee program. Inputs/options are server-owned; no upload,
arbitrary DPI or external font path is accepted. One sample operation runs per
application instance; an overlapping request receives429 without a waiting queue.

The canvas uses actual raw RGBA bytes. The source closes before pixel copying;
the endpoint copies one row per awaited response write and disposes the result
afterward. A failed or cancelled response can contain a prefix; the browser
requires matching dimensions/format/length before displaying it. Reports execute
separately and remain observations, not independent pixel comparisons. Source-PDF
downloads are separate. Sync/async PNG RGBA8/RGB8 output is now available separately
at `/render/png`; raw pixel downloads do not themselves contain an encoded image.

Deferred checks include independent path/glyph pixels, cap/join/dash and
anisotropic transforms, clip intersections, page origins/rotations, transparent
alpha, true async-only reads, budgets, cancellation, cleanup/disposal, source
lifetime, copy quota failures and shared Web admission. Allocation/peak-memory,
throughput, visual fidelity and host compatibility remain unmeasured.

## Selected text rendering

I47-03 is **implemented — verification deferred**. Nineteen original sources and handlers are integrated at
`/render/text`: modes0..7, spacing/quote/TJ operators, text/graphics matrices,
accented ABeeZee glyphs and explicit binding. They share the existing admission
gate, finite server-owned limits and row-copy canvas flow. No recipe has run.
The PDF's declared widths deliberately
remain600 units rather than being replaced with the font's advances.

The binding recipe omits FontFile2 and obtains the same document's font asset
at object5/generation0 before supplying the licensed program explicitly. It
does not search host fonts. The source closes before owned pixel copying.
The actual Text consumer resolves original contour and all four phantom roles,
selects last USE_MY_METRICS and normalizes the complete top-level outline once.
Vertical metrics validate lazily when consumed; synthetic OS/2/hhea fallback is
reported once per font when used. Legacy vertical and undefined selected metric
transforms explicitly refuse. No bytecode, hinting or Unicode reshaping runs.
Text clipping unions glyph coverage and intersects the current clip at ET.
Structural Open admission of Tr4..7 does not enable unsupported clip observations
in extraction/import/edit/asset consumers. Independent metric/visual evidence,
binding errors, async behavior and all budget/cleanup checks remain deferred.

Seven of those sources use an original six-glyph AM font for horizontal/vertical
phantom anchors, nonzero origins, empty loca metrics, nested components, last
USE_MY_METRICS and supplied vmtx. Reports expose fixed construction facts and
PDF-width pen guides. Synthetic vertical cases use signed OS/2 values, distinct
from hhea; hhea-only fallback is undemonstrated under required OS/2 admission.
Five unexecuted controls cover unbound/foreign/disposed/duplicate/embedded binding
failures. Current selected bindings use exact indirect identities and explicit
source width/descriptor facts; direct identity and bare Standard14 metric support
remain required full-I47 compatibility extensions, with explicit refusals today.

## PNG output

I49-01/02 are **implemented — verification deferred**. `/render/png` has nine integrated fixed consumers for combined
paths/text, transparent RGBA, opaque RGB, white/dark matte and async-only output,
using actual I47-01 pixels after document closure. The bounded sync/async
writers retain selected color/alpha and sRGB/DPI metadata. Stored-DEFLATE with None
row filters produces larger output without an unmeasured compressor workspace.
The sample publishes an in-memory PNG only after success; general output streams
may retain a prefix on failure. RGB requires fully opaque pixels unless an
explicit opaque matte is supplied. RGBA rejects a matte; a translucent matte is
invalid. No encoder, decode, request or comparison has run.

The synchronous consumer uses the following contract after rendering:

```csharp
PdfPngWriteReport report = pixels.WritePng(destination,
    new PdfPngWriteOptions
    {
        LeaveOpen = true,
        PixelMode = PdfPngPixelMode.Rgba8,
        MaxOutputBytes = 2097152,
        MaxAccountedStorageBytes = 2097152,
        MaxWork = 50000000,
        Deadline = TimeSpan.FromSeconds(30)
    }, token);
```

The report records bytes, dimensions, selected pixel mode, integer pixels/metre
and DPI rounding. Output never rescales the image. Encoding holds the result's
operation guard, charges its retained pixel-access allowance and also enforces
the encoder's own work/storage/deadline limits. A new encoder token/deadline
applies; the expired render token/deadline is not reused. Disposing the result
or starting another copy/write concurrently refuses under the same ownership
contract. Seven unexecuted controls isolate PNG output/storage/work caps,
pre-cancellation and invalid RGB/alpha/matte combinations after source acquisition
and rasterization have completed. Async writes await real destination operations
and matching DisposeAsync when LeaveOpen=false, accepting async-only streams.
The async-only demo reports disposal state before its own cleanup; it does not
assert a historical successful run.

```csharp
PdfPngWriteReport report = await pixels.WritePngAsync(destination,
    new PdfPngWriteOptions
    {
        PixelMode = PdfPngPixelMode.Rgb8,
        Matte = new PdfRgba32(255, 255, 255, 255),
        LeaveOpen = true
    }, token);
```

Matte conversion uses encoded sRGB byte channels with integer rounding:
`(source * alpha + matte * (255 - alpha) + 127) / 255`. This explicit output
conversion does not claim linear-light scene compositing. Fixed accounted encoder
storage is33,943 bytes synchronously and38,039 asynchronously, excluding owned
pixels/caller stream/runtime overhead; these are source accounting values, not
measured peak memory. Independent PNG decode, alpha/matte/DPI comparisons,
async-only stream behavior, cleanup/prefix failures and performance stay deferred.

## Selected image rendering

I47-02 is **implemented — verification deferred**. Thirty-two fixed sources and raw/report/source handlers
are integrated at `/render/images`. They cover raw Gray/RGB, packed2-bit/16-bit gray,
Decode inversion, Flate/JPEG, interpolation, transforms and clipping. Three
actual fixed PNGs go through public AddPng/AddPngAsync before saving the source
PDF, demonstrating normalized RGBA/gray alpha/color-key paths. Source PDFs remain
bounded and original inputs to rendering; no rewritten interpretation is used.

Mask sources distinguish current-color stencils, reversed stencil Decode,
pre-Decode color keys, independent-grid explicit/soft masks and SMask overriding
Mask. Matte requires matching parent/mask grids. Restore each native decoded
color texel before parent nearest/bilinear filtering; final alpha uses its own
sampling flag. At exact zero alpha, hidden source colors are irrecoverable and
the selected reconstruction uses the matte color. No epsilon cutoff or universal
interpolated pixel equivalence is claimed. These input construction facts are
unexecuted; actual acquisition, sampling and owned-plane cleanup are connected.

Matte sources separate all four parent/mask interpolation combinations, reversed
soft-mask Decode, alpha bytes1/2/4 without an epsilon and strictly positive varying
alpha. The last source distinguishes native restoration from filtered inversion
without relying on irrecoverable zero-alpha colors. These are unrun source
construction facts, not evidence of successful pixel restoration.

Four further sources use packed1/2/4-bit and16-bit native soft masks; ordinary
8-bit cases remain separate. Three unexecuted controls isolate cumulative decoded
bytes, SingularRenderImageTransform and pre-cancellation after valid source
acquisition. Singular image transforms explicitly refuse with PDF-040; no
all-finite-transform compatibility claim follows this selected renderer.

Core acquires native planes through the existing raw/Flate/predictor/JPEG
decoders under the original document guard, then releases them after the actual
image callback. Native soft-mask depths1/2/4/8/16 are admitted by structural Open
and Render; existing unsupported copy/edit/import profiles remain closed. Image
SMask overrides Mask and graphics-state soft masking; other alpha/blend/overprint
state still needs its later real compositor and refuses when unsupported.
Later delivered Form/inline-image/codec/color/transparency slices extend that
initial image subset; their remaining named profiles still refuse explicitly.
Aggregate decoded bytes include canonical plane
production and source stream production. No partial pixels publish on failure.
Independent sampling/Decode/mask/Matte/row-orientation pixels, decoder parity,
async/source-close/limits/cleanup and CPU/peak-memory measurements remain deferred.

The PNG sample also includes image-alpha, image-jpeg and image-matte workflows:
render actual source images, close the document, then encode owned pixels through
the same bounded PNG API. These extend its six earlier journeys to nine, without
recounting a PNG ticket. None has run.

## Selected calibrated color

I47-04A is **implemented — verification deferred**. Twenty-six fixed original sources and two narrow profile
controls are integrated at `/render/color`: CalGray gamma/black point, CalRGB gamma/
matrix columns, Lab domains, relative/absolute white, calibrated intent mapping,
DefaultGray/DefaultRGB and Indexed string/stream/Lab/image lookup. Reports expose
source construction facts. Sources are bounded to one240x180 page and262144 bytes.
The same shared admission gate, original-source execution, source-close boundary
and owned row-copy flow apply. No source or handler has run.

This foundation implements the selected mathematical sRGB mapping rather than a
physical color proof. Calibrated Perceptual/Saturation use a reported relative
mapping. [I47-05 ICC/tint rendering](icc-rendering.md) now supplies actual
ICC-backed defaults/Indexed bases, explicit profiled CMYK and Indexed Matte,
completing04's converter follow-through without another parent count.
Unprofiled CMYK and degenerate calibrated endpoint maps
have explicit refusal sources. A refusal does not establish CMYK pixel support.

Five added image/stencil sources distinguish native CalGray/CalRGB/Lab sampling,
DefaultRGB on images and current calibrated stencil fill. Nearest/bilinear pairs
share their source samples. Lab Decode explicitly maps to the declared component
domains. These are integrated, unrun consumer inputs rather than pixel comparisons.

Three calibrated/default Matte sources use explicit white preblends and alpha
bytes64/128/192/255. They exercise native recovery before gamma/matrix conversion,
with paired nearest/bilinear image flags. Inputs remain ungenerated/unrun.

Core retains funded native descriptors and reacquires actual calibrated/lookup
payloads under the source guard with matching sync/async reads. Color state and
intent survive q/Q. Conversion/notices occur at actual path/glyph/stencil/image
paint; palette expansion precedes image filtering in its base domains. Fixed
converter scratch is2048 accounted bytes, not measured peak memory. Named
I47-cmyk-profile-required and CalibratedMappingDegenerate remain explicit holds.
The old ICC/tint/Indexed-Matte integration holds are replaced by actual05
conversion; unsupported other profiles and resource/arithmetic failures still fail.
Independent color/intent/default/palette/Matte pixels, async/reacquisition/lifetime
and quota/cleanup failures, CPU and peak-memory measurements stay deferred.
