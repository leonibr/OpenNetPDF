# Original color sample inputs

`generate_output_intents.py` authors one original blank-page PDF with two ordered
external-condition declarations and no embedded profiles. It deliberately makes
no claim that either identifier is registered. PDFDocEncoding Info bytes
`49 6E 6B 20 A0 84 93` mean `Ink €—ﬁ`; a UTF16BE identifier contains Ω and its
Info string is present but empty. A registry URI uses example.invalid and remains
inert data. These are design expectations for native source-close copying and
metadata parsing, not executed catalog/text oracles. Only offline byte authoring
ran; no product checks ran.

`generate_overprint.py` authors one original sparse-state PDF without invoking
the product. `/StrokeOnly` declares OP true and OPM1 but omits op; `/FillOnly`
declares only op false inside q/Q. An earlier alpha/Multiply state remains in
effect. The content uses an unknown well-formed ri name `AMUnknownIntent`, whose
normative interpretation is RelativeColorimetric while its native spelling must
survive copy. It paints CMYK paths/strokes with zero components. These facts are
independent fixture design expectations, not observed renderer/state results.
Only offline byte authoring ran; all product/output checks remain deferred.

`generate_luts.py` adds six original bounded teaching descriptors for I34-06.
Gray LUT8 and RGB LUT16 use v2.4; CMYK LUT16 and Gray/RGB/CMYK multi-stage
profiles use v4.2. The latter retain both mAB and mBA directions, with A/B/M
identity curves, identity matrix and a two-point CLUT per input dimension.
The corner design repeats input axes in output-channel order; it does not
describe a measured device or perform a meaningful CMYK/PCS conversion.

CMYK printer-class descriptors include A2B0/1/2, B2A0/1/2 and gamut tags.
Identical intent payloads intentionally share exact byte extents. Other profiles
are input class with explicit forward/reverse LUTs. All use the XYZ PCS; none
claims a real printing condition, gamut or measured inversion. The ordinary
Web lifecycle uses these assets without executing CLUT interpolation locally.
Only offline original byte authoring ran; decoder/schema/output checks are deferred.

`generate.py` authors four fixed ICC teaching descriptors: v2.4 and v4.2,
each with Gray or RGB matrix/TRC models. It uses the pinned ICC schemas in the
I34 contract. These are original repository data, with no copied device profile.
The script is an offline authoring tool and is never invoked by a web request.

The header and display white point use encoded D50. Gray uses a gamma near2.2;
the RGB columns form a diagonal matrix summing to that white point, with identity
curves. V4 RGB uses parametric kinds1,2 and4; v4 Gray uses kind0. Descriptions
and copyright use the version's native text types. The profile ID remains opaque
zero metadata; no identity hash is generated or checked.

These descriptors do not characterize any real device or calibrated color space.
They demonstrate native registration and preservation. No color conversion,
rendering, print fidelity, conformance or executed admission is claimed. Deferred
checks include independent byte/schema expectations, mutation/truncation refusal,
resource limits, ownership, async behavior and native PDF round trips.

The additional `v2-rgb-forward.icc` and `v4-rgb-forward.icc` presets deliberately
combine a nonmonotonic red sampled curve `[0,65535,32768]`, green gamma0 and a
blue identity curve with a singular matrix. The matrix columns still sum to
encoded D50. Under the selected Architect contract these are forward descriptors
without a matrix/TRC-derived inverse. The consumer requests ordinary ICCBased
painting, not an ICC blending space or destination role. No CMM is invoked.

`lab-source-out-of-range.pdf` is an original one-page native Lab drawing. Its
literal operands are `[150,-120,140]`, outside L0..100 and a/b ranges[-80,80]
and[-90,90]. Normative interpretation clamps to `[100,-80,90]`; copying must
retain original source operands. The source contains no font/text or renderer
output. Its generator authors a classic xref table from actual byte positions;
no product parser or output validator is invoked.
