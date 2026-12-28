# Original-source SVG export

I51-01 through I51-06 are **implemented — verification deferred**. The optional
`PdfLibrary.Svg.Export` package exports selected original PDF page paint into a
self-contained SVG visual snapshot. The shared `/svg/export` consumer integrates
273 journeys (239 Vector, 34 RasterizedPage) and 41 controls; no source generation, export, request or
automated check has run.
SVG import remains in its separate `PdfLibrary.Svg` package.

```csharp
var report = await PdfSvgExporter.ExportAsync(document, 0, destination,
    new PdfSvgExportOptions
    {
        LeaveOpen = true,
        Dpi = 96,
        Limits = new PdfSvgExportLimits
        {
            MaxOutputBytes = 1_048_576,
            MaxAccountedStorageBytes = 67_108_864,
            MaxWork = 100_000_000
        }
    }, token);
```

The existing live document stays under its exclusive operation guard through
source interpretation, staging, destination writes and cleanup. Both export
modes require effective extraction permission; ordinary rendering permission
cannot authorize export. Encrypted input uses the admitted persistent context.
The exporter neither opens a second password flow nor disposes the document.

The initial Vector subset includes original native paths, fills/strokes, dashes,
clips, selected colors and Normal object alpha, page boxes/region/quarter-turn rotation and
explicit background. It keeps each segment's construction matrix and the final
stroke metric. Logical SVG dimensions are PDF points with top-left coordinates;
DPI controls scale-bound hairline and degenerate-fill representation. Ordinary
curves remain vector curves. Actual shared Graphics outlines handle exceptional
stroke cases, while its boundary walker supplies coalesced sample-cell geometry
for flat/point fills without full-page raster storage. Reports disclose these
scale-bound changes. Future SVG viewers can antialias edges differently.

Semantics outside the delivered subset explicitly refuse; they cannot silently
vanish from a successful file. Selected native gradients and tiling expand as
described below. Ordinary Forms, selected RGB groups, View optional
content and normal appearances use the same original-source interpreter as rendering.
RasterizedPage is an explicit mode, never an automatic Vector fallback; its enum
selects the existing renderer explicitly. This is a visual snapshot, not interactive,
semantic, accessible, searchable or signature-preserving document export.

Output contains only the library's fixed SVG vocabulary, local fragment IDs and
approved self-contained resources. No source metadata, actions, script, event
handlers, external fonts/images, host paths or network authority is copied.
The complete bounded owned UTF8 output is staged before the first destination
write. Source/unsupported/permission/preflight/cleanup failures leave destination
bytes untouched. Once writes start, destination/cancellation failures may leave
a prefix and return no success report. Nonseekable destinations are supported.
LeaveOpen=false selects matching sync/async disposal after argument admission;
primary failures survive cleanup. Reports retain detached facts, never plaintext
buffers or source callbacks.

Source interpretation, geometry, color, XML, reports and output share finite
aggregate work/storage limits. Array capacity and replacement overlap are funded;
cumulative charges are not reset per helper. CPU, allocations and peak memory
have not been measured. Independent XML/reference safety, PDF/SVG visual fidelity,
stroke/clip/color/geometry, permission/guard/async/source-close/destination failure,
quota/cancellation/cleanup and performance verification remain deferred.

I51-03 adds 89 ordinary image journeys using the existing native image, codec,
calibrated/Indexed/stencil and ICC/Matte sources. Actual source samples and masks
normalize into owned native-grid straight RGBA8 and bounded self-contained PNG
resources. Independent explicit/soft-mask grids count toward acquisition pixel
limits before pixel-derived allocation; intrinsic same-grid alpha shares its
main grid. PNG, base64 and XML use the same aggregate export allowance.
Reports disclose normalization, baked/resampled masks and viewer-dependent image
sampling. The final byte-channel quantization bound is half an eight-bit step;
it is not a color-fidelity guarantee. Normal object alpha and the selected RGB
group profile apply to these images too; selected patterned stencils use the vector profile below. I48-02C adds
23 legal inline-image SVG journeys through the same source/image feed. Three additional controls exercise
acquisition pixels, decoded bytes and encoded output caps. No image/codec/export
or performance verification ran.

I51-06 adds 29 explicit RasterizedPage consumers using actual transparency,
knockout, masks/transfers, ICC groups, function/mesh shadings, tiling, font bindings,
regions, rotation and fractional-DPI sources. It runs the existing internal
renderer under the same ExportSvg guard, extraction permission and aggregate
budget, then stages a single bounded page PNG. Owned RGBA is cleared before the
first external destination write. Logical dimensions remain exact PDF points;
bitmap dimensions times 72/Dpi give the embedded physical extent, with ceiling
padding clipped instead of stretched. RasterWidth/Height, PageRasterized and
the detached actual RasterReport disclose flattening and renderer notices.
Native-image/glyph/path counts are not fabricated for that whole-page resource.
Eight additional controls cover raster width/height/pixels, output bytes,
original-token cancellation, async-only destination failures/ownership and actual
encrypted Extract denial. Source acquisition precedes each narrow export catch.
The sample uses 18 DPI normally and 37 DPI for its fractional-edge example,
512-dimension/262144-pixel caps, 128MiB raster export storage and 250 million work
units; these are bounds, not measurements. Its raster mode inherits the actual
renderer profiles; the I51-04 consumers below add actual layers/appearance selection. No
generation, encryption, rendering, export or verification ran.


I51-02 adds actual original-GID simple/composite TrueType outlines, source
widths/spacing/matrices and all text modes0–7. It does not reshape extracted
Unicode or emit browser text/font resources. Clip silhouettes union until ET,
then intersect the current clip while the ordinary PDF path remains independent.
Exact same-document source-font bindings are snapshotted before await; their
owned program copies and temporary buffers are retired after export. Reports
count actual outlines and disclose TextOutlined, deliberate font substitution
and synthetic vertical-phantom fallback when used. Selectable/searchable/accessible
text is lost; no source strings, text nodes or font programs are published.

Before outlining, a lazy source callback reads validated OS/2 embedding rights
using the existing bounded font/table readers. The selected portable profile
requires fsType exactly0; missing/invalid/nonzero rights explicitly refuse as
FontOutlineExportRights. Successful screen rendering alone is not permission
to redistribute outlines. The fixed refusal source uses original synthetic AM
geometry and fsType0x0100 through its existing sfnt/checksum writer, leaving all
licensed font bytes and existing metric defaults unchanged.

Nineteen additional journeys cover source text modes, composite accents,
spacing/matrices, explicit binding and seven original metric/phantom/attachment
cases. Twelve controls cover output/XML/path/glyph/font-byte/point caps,
pre-cancellation, unsupported shading, unbound-font/rights profiles and destination
failure/LeaveOpen. They remain unexecuted. Independent glyph/width/phantom/mode/
clipping/binding/rights snapshots and source/owner/quota/cleanup/async behavior
still require verification, with all original SVG safety/fidelity evidence.

I51-04 retains all previous 175 journeys and 23 controls, adding 62 journeys and
11 controls. Eight original/reused Form and alpha sources cover repeated ordinary
Form calls, a pending caller path, Form-local clip retirement, a nonzero BBox and
matrix, isolated DeviceRGB/inherited-RGB groups, Normal object alpha and actual
ABeeZee glyph fill/stroke. Constant alpha applies once to the completed combined
path/glyph object or isolated group, preserving overlap rather than multiplying
alpha on individual generated SVG children.

Sixteen layer journeys cover default Initial/View, same-document explicit on/off
and alternate selections, all four membership policies, expressions, hidden
graphics/path/clipping side effects, visible Forms, hidden pattern validation and
hidden text clipping. Explicit states are evaluated through this live document's
I37 graph before export; no independent visibility algorithm is used. Hiding is
not redaction. A foreign graph or non-View state throws ArgumentException with
ParamName options under the owner guard before destination ownership.

Thirty-three Vector appearance journeys cover raw Annots order, nonzero BBox,
skewed matrix, annotation initial-state reset, exact N[AS] on/off/widget selection,
fixed-view NoZoom/NoRotate, additional rotation, flags/OC, nested Forms, group alpha,
image resources, ContentOnly (including missing N), authored annotation geometry,
checkbox/radio/choice/text widgets and an imported source-close note journey.
They reuse the existing authored/native source helpers without rewriting their
fixtures. Required normal artwork is neither synthesized nor regenerated; a
missing N or exact state maps I48-appearance-required to PDF070 SvgExportReason.
ContentOnly records actual RequestedAppearanceExclusion entries. Five additional
RasterizedPage cases exercise explicit layer on/alternate states, exact AP Off,
ContentOnly with missing N and the authored highlight's real Multiply AP. That
highlight is deliberately excluded from Vector positives because its actual blend
is outside the selected Normal profile. RasterReport also retains actual AP
exclusion diagnostics.

The new controls catch only ExportSvg/ExportSvgAsync UnsupportedFeature/PDF070
with actual SvgExportReason: SvgUnequalObjectAlpha, SvgTransparencyUnavailable
(non-Normal/AIS), SvgTextKnockoutUnavailable, SvgGroupCompositingUnavailable
(nonisolated/knockout/CMYK), or I48-appearance-required. Owner/event controls catch
only ArgumentException(options) around the export call. Valid Open and state
acquisition remain outside these catches. Page masks, painted TK=false, AIS,
non-Normal blends, unequal combined alpha and unsupported group color algebra
remain explicit Vector boundaries; there is no automatic raster fallback.

New Form/layer/AP journeys alone permit 4MiB source input, 8192 source objects,
128MiB accounted reader/export storage, 300 million work units per operation,
one billion reader lifetime work units and 60-second operation deadlines. Existing
journeys retain their original limits. Output remains bounded to 1MiB; raster
dimensions remain at most 512 each and 262144 pixels. Reused authored sources may
perform their existing bounded saves/reopens to construct the PDF; those steps
are not export verification. Every actual export uses the shared admission slot,
strict awaited transport, source/document closure before owned output access,
and the same inert-image response policy. No new source constructor, export,
control, request, browser, crypto operation or automated check has run.

I51-05 adds 36 Vector journeys and seven exact refusal/limit controls while
preserving the preceding 237 journeys and 34 controls. Fifteen original gradient
sources use DeviceRGB and genuine exponent-one type2 functions or matching
single-output arrays. Native SVG linear/radial gradients retain source Domain,
matrices, BBox and RGB interpolation. Finite Domain/Range/component-clamp
breakpoints become exact linear stops using the existing function evaluator,
not sampled approximations. Axial unextended ends have actual finite strip clips.
Direct sh ignores Background; a shading pattern paints its Background before its
gradient, inside the outer shape. Selected radials are concentric, start at radius0,
have a positive end radius and extend both ends. Offset/shrinking/nonextended
radials, nonlinear functions, other color spaces, function shading and mesh
remain SvgPaintServerProfile in Vector; explicit RasterizedPage support is separate.

Twenty-one tile cases use the actual guarded Core recording and lexical resources,
uncolored caller values, signed steps, BBox/Matrix, nested Forms/images/patterns,
caller clips/transforms, opaque overlap and once-only outer opacity. A narrowly
shared geometry-only Graphics bridge reuses the renderer's existing range,
integer lattice and nearest-even grid calculations. Both the unsnapped source
range and adjusted range are prepaid before cell replay. Type1 uses the selected
constant integer basis; Type2 rounds each origin independently; Type3 also rounds
its anchor. PatternAtExportScale records the placement policy. Every actual
recorded command and cell invocation stays under the same budgets; no source I/O
occurs during synchronous replay and no borrowed recording escapes its guard.

Opaque Normal cell marks preserve the selected ordered implicit knockout result.
Fractional cell alpha, masks, non-Normal blends and other unsupported implicit-group
interactions refuse SvgPaintServerProfile. These are not approximated as ordinary
per-cell source-over opacity. Outer object alpha wraps the completed pattern
paint once. Binary, noninterpolated stencil samples use the existing native
sampler and become vector clip silhouettes filled by the selected server;
interpolated pattern stencils refuse. No full-page pixel plane, SVG recursion,
PNG placeholder, source rewriting or second PDF/function interpreter is used.
Paint-server strokes use the actual shared stroke outline geometry, with its
existing scale-related disclosures. PNG inventory remains actual emitted PNGs,
so a vector stencil does not invent image-resource counters.

Controls isolate nonlinear/radial/mesh profiles, fractional cell alpha/masks,
MaxResourceInvocations and MaxPatternInvocations. Valid Open stays outside narrow
ExportSvg/ExportSvgAsync catches. The old unsupported-shading control keeps its
identity and expected reason but now authors exponent2, because exponent1 is a
delivered profile. Paint-server consumers alone use fixed4MiB output/destination,
8192 resources, 262144 XML elements/path segments, one million resource invocations,
128MiB storage, 300 million work and 60-second operation deadlines. Prior recipe
limits remain unchanged. Source construction, exports, controls, visual comparison,
requests, performance and automated checks remain unexecuted/deferred.
