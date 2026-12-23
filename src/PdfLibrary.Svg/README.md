# PdfLibrary.Svg

Optional managed .NET 10 SVG-to-native-PDF import, depending on Core and Text.
I50-01–06 are implemented with verification deferred; no import or automated verification has run.
See [usage and limitations](../../docs/implementation/examples/svg-import.md)
and the shared web sample at `/svg/import`.

The initial implementation targets basic shapes, all path verbs, transforms,
opaque fill/stroke and stroke styles. Imported drawings belong to a live builder
and support repeated placement. XML/source acquisition precedes atomic native
publication. All parsing, command growth, work and storage have finite limits;
DTD/entity expansion, active content and implicit resource fetching are forbidden.

I50-02 adds root/nested viewports, all selected units, viewBox/aspect/overflow,
local defs/symbol/use and bounded reference expansion. `ex` uses actual bound-font
metrics. Reports expose painted bounds/instances/empty viewports; empty drawing
placement validates ownership and destination before its no-op. Destination clips
and placement publish atomically. I50-03 connects selected CSS selectors/cascade,
inheritance/currentColor/visibility, solid paint/strokes, native opacity groups
and streamed dash resources, plus explicit font defaults/shorthand. I50-04 adds
native gradients (alpha/hard stops/repeat/reflect/interpolation), tiling patterns,
markers, actual clip unions and luminance masks in the same atomic candidate.
Original mask ICC data supplies post-composite SVG luminance; reports expose
maximum coefficient/transfer quantization errors. Analytic shading preserves
boundary-focus repeat geometry. Generated calculator authoring does not lift
complete reader/render support. I50-06 connects explicit resolved resources.
Unsupported visible content fails explicitly. This package does not
rasterize SVG, export SVG or imply complete SVG conformance.

I50-05 adds explicit bound-font fallback, horizontal shaping, scalar lists/chunks,
textLength, metric baselines and straight/curved decorations with atomic font
publication. The Text dependency reuses actual bounded TrueType outlines for
composite ink envelopes, independently of metric glyph-cell object bounds.
Unsupported scripts/metrics/cluster positions and textPath stretch refuse;
no native backend or host-font discovery is added. The shared sample has92
fixed sources and30 controls. All output and numeric/ownership behavior remain
unverified.

I50-06 adds bounded explicit sync/async resource callbacks, immutable byte
snapshots, data URIs, PNG/JPEG images, nested SVG and external fragments, and CSS
imports with actual returned origins. Native image resources stage atomically;
codec/deployment profiles remain unchanged. Resource identity/MIME/cycle/byte/
count/depth/image totals have explicit failures. Gray/RGB luminance-mask ICC data
is matched. External CSS supports selected strict BCL encodings; unknown encodings
refuse. No host fetching, second parser, system font or raster fallback is added.
