# PdfLibrary.Text

Internal managed TrueType outline decoding consumed by Rendering. I47-01
connects simple glyph fills with original point decoding and implied quadratic
points under finite work/storage/geometry limits. No font bytecode runs.

**Implemented — verification deferred** applies to that connected subset.
I47-03 now connects bounded composite expansion, all four parent/child phantom
roles, lazy consumed vertical metrics, ordered USE_MY_METRICS and a single final
pen-origin correction. Named legacy vertical and undefined metric-transform
profiles retain explicit refusals. Core owns
font admission, source GIDs and PDF advances; this package has no public shaping
or font-loading API. See [the rendering guide](../../docs/implementation/examples/rendering.md).
