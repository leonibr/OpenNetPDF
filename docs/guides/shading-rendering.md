# Native shading rendering

I48-01B/01C are **implemented — verification deferred**. Use the existing
`PdfRasterizer.Render` or `RenderAsync` on an opened document; no separate
gradient API or renderer is required. The shared Web sample at `/render/shadings`
has41 fixed sources/six controls. Nothing on that page has been executed as
verification. Whole-library fidelity, security and performance remain unproven.

Core captures validated original function-based1, axial2 and radial3 source
programs, preserving ordered component-function arrays, native color, Domain,
Matrix, Coords, Extend, Background and optional BBox. Functions0/2/3/4 use the same
guarded evaluator as tint/transfer roles. The canvas evaluates actual covered
4×4 sample positions before native destination color conversion. It does not
replace nonlinear functions with interpolated corner colors, cache the first
pixel as a solid color or retain a per-pixel calculator operand allocation.

Direct `sh` preserves the current path, pending clip and current color; it ignores
Background. BBox is an additional target-space clip. Type1 applies its domain
matrix. Axial/radial apply extension only on requested sides, keeping extension
color at the applicable endpoint. Radial uses the greatest admissible circle
family parameter, retaining only nonnegative radii; both zero radii supply no
foreground. Existing coincident-axis/zero-width-domain admission holds remain.
Finite binary64 geometry uses explicit numeric/singular/degenerate-family
refusals when required operations cannot be represented; no focus nudge or
exact-real numerical claim is supplied. AntiAlias is a hint under the selected
coverage profile, not an adaptive full-page supersampling request.

Colored shading patterns bind to the defining content stream's initial matrix.
They reach path fill/stroke, text and stencil paint through the same native color
selection. Their implicit nonisolated knockout group starts transparency at
defaults, inherits other initial defining-stream state and applies its own
ExtGState internally. Current outer object alpha/blend/mask applies separately to
the resulting pattern color/shape/opacity. A pattern soft mask executes its actual
Form through the existing sync/async driver before use, preserving caller state.
Background fills the pattern group before shading. Pixel-local group arithmetic
uses the actual native backdrop; no additional full-page pattern surface is kept.

The sample includes two-input mapped functions; axial sampled/exponential/
stitching/calculator and mixed arrays; calibrated/ICC color; domain/extension/
BBox; direct versus pattern background; growing/shrinking/overlapping/zero-radius
families; pattern fill/stroke/stencil, clip, initial matrices, Forms and separate
inner/outer state with a real mask. ICC uses the original bundled v4 RGB asset,
read separately while constructing the fixed PDF source. It supplies no host
profile lookup or substitute CMYK formula.

Each200×160-point source renders at18 DPI to50×40 pixels. One full4×4 sampled paint
can make32000 function invocations before component arrays or stitching children.
The fixed sample permits1M aggregate resource/function invocations,100M work and
64MiB accounted storage under finite time/output/depth caps; these are accounting
ceilings, not timings or measured memory. All actual nested calls and replay work
share the operation budget. Four controls select exact function/resource/work
limits or pre-cancellation after valid acquisition; unrelated failures propagate.

Source is read through a37-byte nonseekable stream with explicit bounded memory
scratch. Async input rejects synchronous reads/disposal. Source and document close
before detached owned row access, and response writes complete before result
disposal. Shared sample admission returnsHTTP429 without a waiting queue.
No source, control, render, browser, build, test or benchmark has run. Deferred
verification includes independent functions/color/coverage/root selection,
transparency/background/masks, source-close/async parity, accounting/atomic
cleanup/cancellation, and CPU/peak-memory. Tiling, advanced codec follow-through,
layers and normal annotation appearances remain separate selected tickets;
physical overprint and unsupported font/color/codec profiles retain their holds.

I48-01C adds real native free-form4/lattice5/Coons6/tensor7 source programs,
including packed records, flags/reuse, reversed/constant Decode, function or
native component values and original source ordering. Geometry uses conservative
device-space de Casteljau bounds no greater than1/8pixel, with fixed depth32 and
finite segment/work/storage limits. Shared edges use conforming dyadic partitions
and canonical positions; one consistent half-open coverage rule avoids double
alpha along adjacent cells. Visible geometry uses bounded traversal and32-pixel
candidate bins rather than a full-page supersampling surface. Exact dyadic
orientation fallback is funded when ordinary binary64 classification is ambiguous.

At a covered triangle sample, interpolated UV drives the original bilinear native
channels, optional actual function and final native color conversion. This geometry
profile is not an exact bicubic inverse or a promise of bounded function/color
error. Within a folded patch choose greatest v, then u; later source patches win
over earlier ones. Do not repair or discard legal folds. Nonfinite arithmetic
refuses I48-mesh-numeric-profile; unresolvable depth/precision fails PDF080
MaxCurveSubdivisionDepth rather than publishing guessed geometry.

Fifteen added mesh sources cover all four types, flags/lattice/shared curved
edges/interior controls, nonlinear function input, folded patches, pattern
alpha/background, BBox, transforms and clips. Source creation uses bounded public
native authoring and one save without fonts. A native malformed initial flag3
control acquires through Open/OpenAsync; a separate path-segment control limits
actual mesh expansion. All source/render/numeric/seam/fold/color/ownership/async/
cleanup/quota/cancellation and performance verification remains deferred.
