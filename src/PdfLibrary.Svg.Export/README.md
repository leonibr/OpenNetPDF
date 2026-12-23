# Original-source SVG export

I51-01 through I51-06 are implemented
with verification deferred. The optional
PdfLibrary.Svg.Export package consumes original source paint under its document
guard and stages complete, bounded, self-contained SVG before writing.

```csharp
PdfSvgExportReport report = await PdfSvgExporter.ExportAsync(document, 0, output,
    new PdfSvgExportOptions {
        LeaveOpen = true,
        Dpi = 96,
        Background = new PdfRgba32(255, 255, 255, 255),
        Limits = new PdfSvgExportLimits {
            MaxOutputBytes = 4_194_304,
            MaxAccountedStorageBytes = 67_108_864
        }
    }, cancellationToken);
```

The current slice paints original cubic paths, selected colors and Normal object alpha, strokes,
dashes, clips, region/rotation and an optional explicit background. It retains
mixed construction transforms and uses the final paint transform for stroke
metrics. Width-zero strokes and zero-length dash/point cases use the existing
bounded Graphics outline engine. Closed coincident-point and collinear fill/clip
geometry uses the existing bounded boundary walk, coalesced into device sample
cells at the selected DPI. These scale-dependent decisions have explicit report
entries. Native SVG antialiasing is viewer-dependent; output does not claim the
renderer’s exact pixel coverage or a universal precision guarantee.

Positive-width cubic strokes remain native SVG strokes except cases requiring
the shared outline geometry; those report StrokeOutlinedAtExportScale. XML uses
library-owned vocabulary, invariant finite numbers and local generated clip IDs.
There are no source text labels, external resources, actions or executable markup.
The output is a visual snapshot, not semantic text export or redaction.

Selected simple/composite TrueType text uses original source GIDs, source PDF
widths/spacing/matrices and all text modes0–7. Existing Text outline geometry
handles original composite attachment/phantom metrics and normalizes the pen origin
once. Fill/stroke glyphs paint actual outlines; clipping glyph silhouettes union
through the text object and intersect the current clip at ET. The ordinary PDF
current path and pending path clip remain independent. Mode3 paints nothing.

Every outlined font must supply actual validated OS/2 fsType=0. Nonzero, missing
or unsupported rights refuse FontOutlineExportRights; permissive PDF descriptor
flags do not establish outline export rights. `FontBindings` uses the existing
`PdfRenderFontBinding` with an exact same-document unembedded font asset and an
explicit program. Caller programs/list entries are copied before any await,
validated under the owner guard, and cleared on cleanup. Embedded fonts cannot
be replaced. No system-font discovery or browser text participates.

The report exposes actual OutlinedGlyphCount, TextOutlined per source font,
ExplicitFontSubstitution and actual synthetic vertical-metric notices. Outlining
loses selectable/searchable/accessible text; it emits no Unicode text, font
program or executable font code. Existing font mapping, unhinted and named
metric/program profile limitations remain explicit. All font/glyph buffers and
overlap join the same work/storage/decode/geometry budgets.

Ordinary images use the existing native sampler, Decode/palette/calibrated/ICC
color conversion, color keys, stencils, masks and Matte. They become native-grid
straight sRGB RGBA8 PNG data resources, not a whole-page screenshot. Independent
mask grids disclose resampling; image interpolation remains viewer-dependent.
ImageResourceCount and NormalizedImagePixels count actual emitted native-image
resources and pixels. Final channel rounding is bounded by half an 8-bit step,
not a claim of measured color or viewer fidelity.

Ordinary Forms retain their actual invocation matrix, BBox clip, lexical resource
execution and independently parked caller path/text/graphics state. Selected
transparency groups must be isolated, nonknockout, Normal, and explicitly DeviceRGB
or inherit the proven output RGB space. Group invocation opacity is applied once
to the completed group. A combined fill/stroke path or glyph uses one completed
object opacity wrapper, rather than applying opacity independently to overlapping
children. Different fill/stroke alpha on a combined object refuses SvgUnequalObjectAlpha.
Painted TK=false text refuses SvgTextKnockoutUnavailable; masks, AIS and non-Normal
blend refuse SvgTransparencyUnavailable. Nonisolated, knockout and other declared
group color spaces refuse SvgGroupCompositingUnavailable. These cases never switch
automatically to page rasterization.

Selected DeviceRGB axial and concentric zero-start-radius/both-extended radial
shadings become native SVG gradients. Only exponent-one type2 functions and
matching one-output arrays are selected. Actual Domain/Range clamp breakpoints
use the existing evaluator, finite native stops, real BBox/matrices, axial Extend
strip clips and the direct-sh versus pattern Background distinction. Other
function/color/radial/mesh profiles refuse SvgPaintServerProfile.

Bounded tiling expands the actual acquired Core cell recording with lexical
resources and uncolored caller color. A geometry-only bridge reuses Graphics'
existing signed-step range and all three device-grid policies, including original
and adjusted preflights. PatternAtExportScale discloses placement. Opaque Normal
cell marks preserve the selected ordered implicit-group result; fractional cell
alpha/masks/blends and unsupported group interactions explicitly refuse rather
than accumulate per-cell opacity. Outer object alpha applies once. Binary
noninterpolated patterned stencils use native-sample vector silhouettes; their
interpolated variant refuses. No full-page raster or alternative parser is used.

Both modes use the source driver's default Initial/View visibility. An explicit
`OptionalContentState` must belong to the same document graph and use the View
event; invalid selections fail under the owner guard before destination ownership.
`Appearances = PdfSvgAppearanceMode.Include` uses the exact selected normal AP,
original annotation order, flags, OC and BBox/Matrix/fixed-view placement. Missing
required normal artwork refuses; no AP is regenerated. `ContentOnly` explicitly
excludes eligible appearances and records actual RequestedAppearanceExclusion
occurrences in SVG report entries (and RasterReport in RasterizedPage mode).
Hidden content retains the shared driver's structural validation and persistent
graphics/text/clip side effects. Reader source limitations remain in force. Export
requires effective extraction permission even though ordinary page rendering can
be allowed independently. The document and source remain caller-owned.

Set `Mode = PdfSvgExportMode.RasterizedPage` to intentionally paint the entire
selected page/region through the original-source renderer and embed one RGBA8
PNG. This mode never falls back from a failed Vector export. It reuses actual
renderer support for blends, knockout groups, masks, color conversion, functions,
mesh/function shading and tiling; any remaining renderer profile fails explicitly.
The same export guard, extraction permission, token, deadline and aggregate
work/storage/decode allowances cover parsing, rendering, PNG, base64 and XML.
MaxRasterWidth/Height/Pixels cap the bitmap before allocation. The viewport stays
in exact PDF points; its PNG has physical extent RasterWidth/Height * 72 / Dpi.
Ceil pixel padding is clipped rather than stretching the bitmap into the viewport.
The report records RasterizedPage, actual RasterWidth/Height and RasterReport
with actual renderer notices. Native image counts stay zero in this whole-page
mode: the single page PNG is not fabricated native image inventory.

All source parsing, plan construction and source cleanup precede the first write.
A destination write, cancellation or cleanup failure can leave a prefix; no
successful report is returned. LeaveOpen=false disposes after destination ownership
is acquired, using actual DisposeAsync in the async path and preserving primary
failure. The document guard remains held through writing and cleanup; destination
callbacks cannot reenter that document. Async awaits actual source/destination I/O.

Output bytes, storage, decoded input, commands, geometry, resources, work and
deadline are finite aggregate ceilings. Limits include simultaneously live source
and staged SVG resources; Vector mode allocates no whole-page raster for geometry. An extreme
degenerate-fill device grid that cannot use the existing bounded integer grid
refuses SvgBoundaryGridProfile. A detached report remains readable after source
closure. No tests, builds, XML/render/browser/output checks or performance
measurements have run; this is not verified fidelity or release readiness.
