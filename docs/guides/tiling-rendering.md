# Native tiling-pattern rendering

I48-01D is **implemented — verification deferred**. Existing
`PdfRasterizer.Render`/`RenderAsync` execute native colored/uncolored tiling
patterns through the actual source interpreter and canvas. The shared
`/render/patterns` page has24 fixed journeys and six refusal controls. Nothing
has been generated, opened, rendered, compared or measured for this delivery.

Pattern acquisition uses the existing lexical resources, initial coordinate
space and actual sync/async interpreter, before synchronous paint replay.
Bounded owned typed commands retain source glyph IDs/programs, canonical image
planes and nested Form/group/pattern state. There is no second parser, source I/O
during replay or cache that substitutes one color sample for cell artwork.
Uncolored cells use supplied base channels and reject forbidden color operators
and colored dependencies. Ordinary uncolored stencils and external pattern-painted
stencils retain their actual mask/footprint. Cell BBox, outer object geometry and
the active path clip all constrain output.

The screen-grid policies retain cell linear artwork. Type1 chooses a nonsingular
constant integer-pixel lattice from the at-most16 combinations of the original
vectors' floor/ceiling components, minimizing squared deviation with fixed
lexicographic ties; its anchor stays unchanged. Type2 independently rounds each
original device origin, allowing varying spacing. Type3 uses the Type1 basis and
also rounds its anchor. Nearest rounding uses ties-to-even. This selected screen
policy does not assert equivalence to every printer or future SVG viewer.

Original and adjusted visible index ranges are conservatively checked and
preflighted against actual invocation/work limits before iteration. Tiny steps
cannot escape replay limits through grid quantization. Signed steps, overlap,
skew/reflection and numeric bounds use actual pattern maps. Explicit numeric
profiles are I48-tiling-integer-profile and I48-tiling-singular-transform.
An implicit nonisolated knockout pattern group keeps inner cell state separate
from outer alpha/blend/mask and applies outer compositing once. Each actual
cell replay consumes commands, resources, depth, work and funded storage.

Web journeys cover all3 types, Gray/RGB caller colors, fill/stroke/stencil,
signed X/Y/both steps, overlap, cell/caller clips, later caller CTM and Form-initial
coordinates, nested Forms/images/patterns, cell alpha/soft masks/groups and outer
blend. Four runtime controls select resource/work/tiny-step invocation limits or
pre-cancellation; two source controls acquire forbidden-color and active-cycle
native inputs. Expected failures are narrow; unrelated acquisition errors propagate.

Fixed pages are200×160 points and use18 DPI/50×40 pixels. Core pattern invocations
are capped at16,384; render commands/path segments at65,536, work at100M and storage
at64MiB. These are configured ceilings, not timing or peak-memory observations.
Strict37-byte nonseekable source input uses matching bounded memory scratch;
async input rejects synchronous reads/disposal. Source and document close before
owned rows, and raw response writes finish before result disposal. Shared HTTP429
admission has no waiting queue; no arbitrary source/resource authority is accepted.

Independent tile-index/grid/overlap/clip/initial-state/uncolored/group/mask/glyph/
image pixels, cycles, async acquisition, source-close lifetimes, quotas/cancellation/
cleanup and CPU/allocations/peak-memory verification remain deferred. Inline images,
layers, annotation appearances and named remaining numeric/font/codec profiles
are separate scope. This is not full rendering or release acceptance.
