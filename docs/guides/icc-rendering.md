# ICC and tint rendering

I47-05 is implemented — verification deferred at `/render/icc` in the shared web
sample. Thirty-three native PDF journeys and one function-budget control are
integrated. This is not acceptance or proof of fidelity. No source generation,
render or automated check has run.

Use the same `PdfRasterizer.Render`/`RenderAsync` API as the
[rendering guide](rendering.md). Colors come from actual PDF resource descriptors
and guard-owned profile/function payloads. No host profile lookup or implicit
OutputIntent default is supplied. An unprofiled DeviceCMYK source still requires
an explicit supported conversion profile.

Sources cover v2/v4 Gray/RGB matrix/TRC, nonmonotonic forward-only profiles,
RGB/CMYK LUT16, Gray/RGB/CMYK multi-stage LUTs, four rendering intents,
DefaultRGB/DefaultCMYK and Indexed ICC. Additional sources paint Separation
exponential/stitching functions and a two-input sampled DeviceN function.
Screen All/None and mixed/all-None DeviceN, additive NChannel, cubic and
mixed cubic/linear axes, packed two-bit reversed Encode/Decode and four
Indexed RGB/ICC Matte nearest/smooth journeys expose the selected tint and
palette-recovery boundaries. One control limits actual function evaluations
after valid source acquisition; it does not catch unrelated rendering failures.
Existing I34 teaching profiles are original repository data; they do not describe
a measured device, gamut or real printing condition. The sample creates no text
or Form dependencies and closes the document before copying owned pixel rows.

Actual forward transform selection and fallback notices follow the versioned
ICC contract. Encoded LUT samples, PCS encodings and matrix values have distinct
numeric interpretations. No sampled grid is copied to an unbounded floating
table. Function/CLUT/scalar work and scratch remain charged to finite budgets.
The selected screen mapping is mathematical sRGB, not proofing, black-point
compensation, direct ink-plane output or physical overprint simulation.

XYZ LUT8 uses an explicit library compatibility policy, with a report entry:
final normalized PCS values scale by65535/32768. This follows primary CMM source
precedent rather than a normative ICC eight-bit XYZ encoding, and establishes
neither producer intent nor measured fidelity. Type4 calculator functions and
advanced transparency retain their separate contracts.

Eventual verification includes independent curves/CLUT/PCS/intent values,
interpolation/indexing, defaults and Indexed bases, tint dimensions/packing,
actual mask/Matte ordering, source async/ownership, limits/cancel/cleanup,
bounded diagnostics and representative CPU/allocation/peak-memory costs.
