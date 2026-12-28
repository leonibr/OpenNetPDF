# Calculator function rendering

I48-01A is **implemented — verification deferred** at `/render/functions` in the same shared web
sample. Twelve fixed source recipes and thirteen explicit refusal controls exercise the
actual native reader and renderer. No source generation, rendering or check ran.

Core decodes bounded Type4 streams and compiles the complete closed operator
vocabulary into typed instructions and forward branches. Both conditional bodies
are validated. Braces are syntax, not procedure objects; there is no arbitrary
PostScript interpreter, names, variables, arrays, strings, external effects,
recursion or loops. Numeric literals use PDF spelling, without radix/exponents.

The selected runtime uses signed32 integers and finite binary64 reals, preserves
boolean/numeric distinctions, promotes ordinary arithmetic integer overflow,
rounds halfway toward the greater integer, and implements zero-filled32-bit
shifts without host shift-count masking. Integer-only nonrepresentable results
and nonfinite real results refuse explicitly. This is the implementation profile,
not an independently verified numerical equivalence claim.

`PdfOpenOptions` exposes positive snapshotted `MaxCalculatorProgramBytes`(65536),
`MaxCalculatorInstructions`(65536), `MaxCalculatorStack`(256) and
`MaxCalculatorDepth`(64) defaults. Per-call byte caps constrain actual decoded
growth alongside aggregate source/decoded limits. Instructions, compiler frames,
operand storage and overlapping replacements are funded before allocation;
work and eventual clearing are charged before execution/retirement.
One operation-owned operand buffer is reused across evaluations and cleared
between calls and on disposal. No global program or result cache is introduced.

The existing function dispatcher clips inputs to Domain, evaluates actual
stitching children, tint transforms or mask transfer, and clips outputs to Range.
The final operand count must equal the declared numeric output count. Functions
share aggregate render function-evaluation/work/depth/storage limits. Function
arrays reach rendering with their shading consumer in I48-01B; no array tint
transform is invented here.

Sources cover arithmetic/branches/stack operations, degree trigonometry,
integer/rounding/boolean/shift semantics, elementary math, a two-input DeviceN,
stitching and a native Alpha soft-mask transfer. The domain/range source wraps
narrow child domains inside a0..1 parent tint function, preserving existing color
admission. Source formulas and swatches are inputs, not pixel-oracle evidence.

The document and source close before returned pixels are read. The async source
rejects synchronous reads/disposal, and response row writes are awaited. One
operation runs at a time with HTTP429 for overlap. Fixed inputs accept no uploads,
arbitrary programs or external resources. Source downloads are original teaching
PDFs. Rendering shadings/patterns and complete SVG paint previews remain pending.

Deferred verification includes independent operator/type/overflow/rounding/shift
results, branch validation, native tint/mask/stitch clipping and pixels, exact
quota edges, source/guard/result ownership, async cleanup/cancellation and
allocation/CPU/peak-memory measurements. These obligations remain outstanding.
