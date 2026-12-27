# OpenNetPdf.Graphics

Internal managed raster algorithms consumed by Rendering: bounded path
flattening, fill/stroke coverage, clipping, transformed stroke geometry and
straight-alpha output from private premultiplied working storage. Rendering owns
the published pixel array. Boundary coverage includes thin and flat paths.
Singular final stroke transforms explicitly refuse.

I47-03 also connects glyph fills/strokes and text clipping. Glyphs in a text
object accumulate a union clip; the current clip intersects that union at ET.

I47-02 adds bounded affine image sampling and Decode, raw color-key weighting,
current-fill stencils, independent mask grids and native Matte recovery. Actual
nearest/bilinear footprints use funded viewport/clip coverage without retaining
borrowed planes. Singular image transforms explicitly refuse. Verification and
performance measurements remain deferred.

I47-04A connects calibrated Gray/RGB/Lab conversion, Bradford adaptation and
explicit black/white endpoint mapping, actual-paint notices and Indexed lookup
into base domains before image filtering. Converter scratch is funded and
cleared; native planes/parameters remain guard-owned by Core. I47-05 connects
actual selected ICC curves/matrices/encoded CLUTs and versioned PCS mapping,
tint0/2/3 tensor interpolation and screen All/None/NChannel semantics. Indexed
Matte expands native palette entries before recovery/filtering/conversion.
Explicit ICC supplies CMYK; unprofiled CMYK still refuses. No color check has run.

I47-06 connects native group component/backdrop/shape/alpha frames, all16 blend
functions, isolated/nonisolated knockout compositing, actual cross-space inverse
models/B2A, Alpha/Luminosity masks, BC/transfer and captured coordinates. Text
knockout and combined fill/stroke use implicit nonisolated knockout groups;
image intrinsic masks and own SMask retain their distinct AIS roles. Funded
group planes/scratch are cleared during cleanup. These are implementation
contracts, not measured memory/CPU costs or independently verified pixels.

I47-01 is **implemented — verification deferred**. This package exposes no public
canvas API. See [the rendering guide](../../docs/guides/rendering.md)
for supported source semantics, limits, demos and deferred measurements.

Boundary winding tests retain candidates for one pixel row, including edges
that touch either endpoint. Implicit text knockout groups can reuse one cleared
buffer set under the same parent. Its storage stays charged while idle and is
released when another group needs the slot, the parent closes or the canvas
is disposed. See the [rendering trials](../../tests/integration/LazyContent/README.md#rendering-work-trials).

The image sampler resolves compact JPEG planes through one-based row and
column maps after computing the original source coordinates. A zero entry
marks an unused coordinate. Matte recovery keeps the original texel coordinates.

Normal blending can use a direct path for normalized three-channel color.
Translucent solid spans require full coverage and an initialized opaque backdrop.
Masks, knockout groups, partial coverage and other blend modes retain per-pixel
composition. See the [entropy and transparency trials](../../tests/integration/LazyContent/README.md#jpeg-entropy-and-transparency-trials).
