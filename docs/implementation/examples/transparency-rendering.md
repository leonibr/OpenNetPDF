# Transparency rendering

I47-06 is **implemented — verification deferred** at `/render/transparency`.
Nine raster journeys compose the existing shared
transparency authoring workflows with `PdfRasterizer.Render`/`RenderAsync`.
Native transparency source execution is connected; no generation, rendering,
check or measurement has run. This is not verified fidelity or release readiness.

Four additional native text journeys overlap glyphs or use text mode2. Fixed original PDFs
embed bundled ABeeZee and overlap three glyphs in one BT/ET using TJ positioning
or changes of alpha/blend/color. TK is set outside BT. TK=false makes glyphs
individual objects; TK=true creates the implicit nonisolated knockout text group.
The native source's PDF widths/descriptor metrics are declared input facts.

Four existing color authoring workflows add declared CalGray, CalRGB, ICC RGB
and ICC CMYK groups, with actual model/B2A mapping rather than a device-CMYK
formula. Original I34 teaching profiles retain forward and reverse tags; they
do not characterize a measured device. Six fixed native sources add mask
transfer types0/2/3 with TR(0)=.2 outside the group, mask reassignment after Q
restores a clip, singular CalRGB in an Alpha-only mask, and combined path B.
There are23 consumer journeys in total; none has run. Mask coordinate capture
precedes a subsequent content transform. The singular Alpha source requires
shape/alpha execution without attempting an unused group-color inverse.

Sources expose independent stroke/fill alpha, alpha-is-shape and text knockout,
all sixteen blend modes in Gray/RGB, isolated/nonisolated and knockout groups,
Alpha/Luminosity masks in both color spaces, captured mask coordinates and
backdrops, group-level versus per-object masking and image SMask precedence.
The existing nested journey also exercises authoring/import/stamp ownership.
Bundled licensed ABeeZee supplies explicit embedded text; no host fonts are used.

The source workflow authors a bounded PDF, reopens it and extracts logical text
before this consumer reopens and renders the selected page at36 DPI. These are
composed public API operations, not independent output verification. Reports
include source construction data and actual raster diagnostics. A source PDF
download retains all its pages; the report identifies the selected raster page.

The rendering document closes before owned pixel row access. Raw responses copy
bounded rows with awaited writes and dispose pixels afterward. One operation
runs at a time with no waiting queue. Limits bound source/pixels/commands/glyphs,
group/resource depth, decoded bytes, storage, work and deadlines. Two narrow
controls follow valid source acquisition and exercise group depth and entry
cancellation; unrelated failures propagate.

Integration preserves declared group spaces and actual backdrops, shape
versus opacity, text knockout, mask capture/transfer and image-mask precedence.
Unprofiled CMYK cannot use an invented conversion; ICC group destinations need
their actual supported reverse capability. Advanced unsupported families must
still fail explicitly. Source integration is not independent proof of correctness.

Deferred observations include independent blend/group/knockout/mask pixels,
group color conversion and reverse profiles, async source/lifetimes, aggregate
quotas/cancellation/cleanup, and CPU/allocation/peak-memory measurements.
