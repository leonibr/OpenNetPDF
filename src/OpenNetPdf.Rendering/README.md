# OpenNetPdf.Rendering

Managed page rendering for .NET 10. I47-01 is **implemented — verification
deferred**: Gray/RGB paths, strokes and clips, simple embedded TrueType glyph
fills, page geometry and owned straight-alpha RGBA pixels. `PdfRasterizer.Render`
and `RenderAsync` execute the original document under its operation guard.
Dispose `PdfRenderedPage` to clear its storage; row/pixel copies have a finite
cumulative work allowance and remain available after the source closes.

I47-03 adds composite metrics/phantom attachment, all eight text modes and exact
indirect source-font bindings with explicit PDF width/descriptor facts. Direct
binding identity, bare Standard14 metrics and named encoding/metric profiles
retain explicit refusals. Unsupported visible semantics fail explicitly.
I47-02 adds actual Gray/RGB raw/Flate/normalized-PNG/JPEG image sampling with
Decode, stencils, color keys, explicit/soft masks, all native soft-mask depths
and native Matte recovery before filtering. I47-04A adds real CalGray/CalRGB/Lab,
non-ICC defaults and Indexed conversion on paths/glyphs/stencils/images, with
source intent, explicit endpoint/adaptation policy and bounded color notices.
I47-05 adds actual selected ICC Gray/RGB/CMYK model/LUT conversion, intent/PCS
mapping, tint0/2/3 functions and expanded-base Indexed Matte. CMYK requires an
explicit supported ICC resource; no unprofiled formula is supplied. These paths
also complete04's ICC-backed defaults/Indexed follow-through without a second
parent count. XYZ LUT8 reports its declared compatibility policy. None/all-None
discard paint; other spot/NChannel colors use the actual selected screen mapping.
See the [ICC guide](../../docs/guides/icc-rendering.md).
I47-06 adds original-source Form/group execution, all16 blend modes, independent
alpha/shape, isolated/nonisolated knockout groups, actual declared group color
and B2A/model inverses, Alpha/Luminosity masks with BC/TR0/2/3 and captured
coordinates, text knockout and combined fill/stroke grouping. The shared
[/render/transparency guide](../../docs/guides/transparency-rendering.md)
has23 journeys/two controls. No consumer or pixel check has run.
Overprint retains an explicit refusal. Singular stroke/image transforms
refuse. No implicit host fonts or native backend are used. No performance or
visual fidelity measurements have run.

See [usage, limits and shared Web demo](../../docs/guides/rendering.md).

I49-01 adds synchronous `PdfRenderedPage.WritePng` RGBA8 output with sRGB/DPI
metadata and finite work/storage/output limits. It uses bounded stored-DEFLATE,
producing larger files; no compressor workspace is asserted measured. A failed
destination may retain a prefix. I49-02 adds RGB8 opaque-only or explicit opaque
matte conversion, plus WritePngAsync with real writes and matching async disposal.
Both paths hold the result guard and enforce finite access/encoder budgets.
No encoder/output check has run. The `/render/png` demo includes nine journeys,
an async-only destination, reports and seven narrow refusal consumers.

I48-01A adds bounded native calculator functions to actual tint and soft-mask
transfer consumers, including stitching children. Core validates the closed
syntax and quotas; Graphics evaluates typed forward instructions with a reusable
operation-owned operand buffer. Four PdfOpenOptions calculator caps accompany
aggregate render work/function/storage limits. The shared `/render/functions`
page has12 journeys/13 controls; all verification remains deferred. See the
[calculator guide](../../docs/guides/calculator-rendering.md).

I48-01B connects direct sh and colored shading patterns1–3, actual functions and
component arrays, Domain/Matrix/BBox/Background/Extend, radial family selection
and native color/transparency. Inner pattern and outer object state stay separate,
including actual pattern mask-Form replay. Actual covered4×4 samples drive color;
pattern group arithmetic is pixel-local without an extra full-page surface.
The shared `/render/shadings` has26 journeys/four controls. Finite binary64 and
existing degeneracy profiles remain explicit. Meshes and tiling are integrated by01C/01D below; complete SVG
preview remain separate pending scope. See the [shading guide](../../docs/guides/shading-rendering.md).

I48-02A connects the existing selected CCITT/JBIG2 decoders and globals to actual
native image planes. Fax visual-gray rows restore BlackIs1 transport polarity
before existing Decode/stencil/mask sampling; no decoder is duplicated in
Graphics. Globals stay owned through decoder completion/cleanup and share finite
input/decoded/work/storage limits. I48-02B connects progressive JPEG, JPX actual
Gray/RGB8/16 and unassociated alpha, plus TIFF-normalized native images.
The shared `/render/codecs` has59 journeys/14
controls, with verification deferred. Existing I33 subprofile limitations remain;
Nested JPX soft masks with intrinsic alpha and associated-alpha profiles retain
explicit refusals. I48-02C connects legal selected BI/ID/EI images through the
same cursors/filters/rows, with exact binary boundaries and persistent combined
image-resource quotas. Inline JPX/JBIG2 are forbidden; ambiguous fax boundaries
remain explicit refusals. See the
[codec guide](../../docs/guides/codec-rendering.md).

I48-01C adds native meshes4–7, flags/reuse/Decode, conservative1/8px adaptive
geometry, conforming shared edges and tile-binned sample lookup. Interpolated UV
feeds original native channels/actual functions; fold priority is source patch
then greatest v/u. No exact inverse/color-error claim or full-page supersampling.
Geometry/bins/numeric fallback are funded, cleared and disposed before results.
The shared shading page now has41 journeys/six controls. Numeric/depth limits
remain explicit; all checks are deferred.


I48-01D connects native colored/uncolored tiling and all three deterministic
screen-grid policies through the existing sync/async source interpreter and
bounded owned command replay. Both original and adjusted visible-cell ranges
preflight limits; native glyph/image/Form/pattern resources, signed steps,
BBox/paint clipping, stencils and inner/outer compositing remain actual. The same
Web sample has24 /render/patterns journeys/six controls. No source/render/check
ran; see the [tiling guide](../../docs/guides/tiling-rendering.md).

I48-03 adds default Initial/View and explicit same-document View layer states via
`PdfRenderOptions.OptionalContentState`. I37 evaluates memberships; hidden content
still validates syntax/resources/cycles and preserves graphics state, clipping
and text advances. Pixel rows and color functions are not executed for hidden
paint; retained patterns and soft masks materialize at a later visible use with
their original binding. Hiding is not redaction. The shared `/render/layers`
sample has31 journeys/nine controls; none has run.

I48-04 executes normal annotation/widget appearances in original Annots order,
with exact N or N[AS] selection, native Form resources/groups, transformed BBox
placement and annotation clipping. `AppearanceMode` defaults to `IncludeVisible`;
`ContentOnly` explicitly excludes eligible appearances and reports
`RequestedAppearanceExclusion`. Hidden/Invisible/NoView, zero-area and hidden OC
slots do not paint; popup viewer chrome is not invented. NoRotate preserves the
upper-left anchor; NoZoom does not cancel DPI sample density. Required missing or
unmatched normal appearances refuse with `I48-appearance-required`; no field V,
first state, regenerated artwork or host font is substituted. Actual appearance
programs retain existing font/codec/color/numeric profiles, and all verification
remains deferred.

## Experimental single-page rendering

Use `RenderLazy` or `RenderLazyAsync` with a matching synchronous or asynchronous
[on-demand page reader](../../docs/guides/r1-guide.md#on-demand-page-access). They preserve the original
zero-based page index and require a stable caller-owned stream. The selected page
must have no annotations. Encrypted, tagged-structure and AcroForm documents
require full open. Dispose the returned pixels. See the
[benchmark and test commands](../../tests/integration/LazyContent/README.md).

### Measuring page work

Reader and renderer budgets both apply. Check `PdfException.LimitName` to distinguish
reader `MaxWorkPerOperation` and `MaxLifetimeWork` from renderer `MaxWork`.
The latter also covers subsequent pixel copies. A smaller output area can reduce
compositing costs. Some image transforms still require full decoding.
Validated embedded font metadata can be reused in the same resource scope during
a render. Font programs and text compositing buffers are released when the operation ends.
See the [rendering trials](../../tests/integration/LazyContent/README.md#rendering-work-trials)
for reproducible per-page measurements.

For axis-aligned JPEG XObjects on a smaller device grid, rendering selects
the original texels that nearest-neighbour or bilinear sampling can reach.
Full input validation and logical decoded-byte limits still apply. The
[reader and JPEG trials](../../tests/integration/LazyContent/README.md#reader-work-and-resolution-aware-jpeg-trials)
show where default limits still prevent a thumbnail.
