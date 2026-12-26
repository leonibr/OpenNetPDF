# Native color resources

Seat: Implementer. I34-01..15 and their shared Web consumers are implemented under the
I34 contract.
Core integration is complete; verification is deferred. These pages
do not establish color conversion, calibrated output, proofing or conformance.

The same Web sample exposes `/color` and these fixed sections:

| Route | Native inputs |
| --- | --- |
| `/color/cmyk` | Four process components; convenience setters and immutable color handle |
| `/color/calibrated` | CalGray/CalRGB, explicit D50 white point, gamma and RGB matrix |
| `/color/lab` | Neutral/chromatic Lab, L0..100 and explicit a/b ranges |
| `/color/icc-v2` | Original Gray/RGB v2.4 matrix/TRC teaching descriptors |
| `/color/icc-v4` | Original Gray/RGB v4.2 descriptors, localized text and parametric curves |
| `/color/icc-lut` | Integrated Gray/RGB/CMYK LUT8/LUT16/mAB/mBA consumers; verification deferred |
| `/color/indexed` | Integrated four-entry RGB/CMYK/Lab/CalGray/ICC palettes and packed sampled-image consumer; verification deferred |
| `/color/spot` | Integrated custom/process/All/None Separation tints and sampled images; verification deferred |
| `/color/devicen` | Integrated multi-input tint functions, process subsets, repeated None and16-component images; verification deferred |
| `/color/nchannel` | Integrated spot/process attributes, solidities, printing order and dot gain with three/four-component images; verification deferred |
| `/color/overprint` | Integrated OP/op/OPM, all four rendering intents, prior alpha/blend, explicit image Intent and sparse-source consumer; verification deferred |
| `/color/defaults` | Integrated same-arity device/CIE/ICC/spot defaults, shared image and distinct per-page lexical mappings; verification deferred |
| `/color/groups-patterns` | Integrated CMYK/CIE/ICC blend groups/backdrops and CMYK/Lab/spot/DeviceN uncolored bases, gradients and mesh arity; verification deferred |
| `/color/output-intents` | Integrated three-subtype catalog declarations, ordered lists, shared profile binding and preserve/ignore imports; verification deferred |
| `/color/journey` | Integrated mixed native graph/stamps/resize/removal/revision and compatible/conflicting intent import consumers; verification deferred |

Each consumer paints paths, strokes and text using the selected fill color on
two pages. It saves twice, imports pages in reversed order, closes the original
reader and stream, then saves and reopens the imported graph for all-page text
extraction. Reports contain observations and declared components; extraction
does not evaluate color, compare rendering or prove resource preservation.

The integrated NChannel consumer has CMYK process-subset and complete RGB process
presets, explicit spot Colorants and an unused definition. The RGB variant keeps
an optional same-component Colorants entry while Process takes precedence.
MixingHints preserve PrintingOrder, a native one-input dot-gain descriptor and
explicit solidity values. The `without-default` preset omits the Default key;
unspecified solidities have normative value0. Three/four-component sampled images
reuse the same color space. These are teaching descriptors, with no local tint,
dot-gain, ink-mixing or rendering evaluation. Full Core handover includes owned
attribute snapshots, unused definitions, process precedence and reserved/alias
mapping, bounded sync/async source parsing and native resource/copy lifecycles.
All executable checks remain deferred.

Fixed additional refusal consumers reject an authored palette index `.5`, a
two-byte RGB lookup entry where three bytes are required, and another live
builder's color handle. They catch only the expected `components`, `lookup`
or `space` argument failure. They do not suppress unexpected success/failures
or run a verification oracle. These controls remain unexecuted.

The integrated overprint consumer records OP/op and modes0/1 after an independent
alpha/Multiply state, with q/Q scoping and every selected rendering-intent name.
DeviceCMYK zero components and a spot preset preserve their different native
semantics; the shared sampled image sets Saturation explicitly. `source-sparse`
imports an original PDF with OP-only and nested op-only dictionaries and an
unknown well-formed ri name. It closes the source before repeated saves and
reopening. Native rules require unknown-name RelativeColorimetric interpretation
without rewriting the original name, sparse flags and alpha/blend inheritance.
Reports state these as expectations, with no state evaluation or rendered oracle.
Core integration includes sparse native ExtGState emission without unrelated
transparency resets, q/Q source-state preservation, genuine sync/async parsing,
unknown-name native preservation and actual edition boundaries: ri/image Intent
1.1, ExtGState/OP1.2 and gs RI/op/OPM1.3. All executable checks remain deferred.

The integrated defaults consumer sets each page's defaults before its first command.
Replacements cover identity RGB, CalGray/CalRGB, ICC RGB/CMYK, Separation Gray
and DeviceN RGB. Original device-space operands and sampled-image bytes stay
unchanged. `lexical-rgb` uses the same device RGB image under CalRGB on one page
and ICCBased on the other, then reverses their order during import and closes
the source. Native resource dictionaries must retain the two lexical meanings;
identity defaults terminate substitution. No global image rewrite, sample
conversion or locally evaluated/default-color rendering result is claimed.
Core handover includes atomic whole-map snapshots before content on authored
scopes, copied-page refusal, original scope retention for outer stamps, and
context-aware source admission through device operators, images, shadings and
underlying pattern/base/alternate dependencies. Cache identities include lexical
resources, intrinsic color facts and whether defaults are permitted. Replacement
subtrees suppress further substitution, while original encoded-image identities
and PDF graphs remain unchanged. All executable checks remain deferred.

The integrated group/pattern consumer supplies explicit authoritative color handles
alongside a deliberately different legacy enum fallback. Isolated groups/page
blending select device CMYK, calibrated Gray/RGB or bidirectional ICC RGB/CMYK.
Luminosity masks use exact-arity backdrops and retain outside-BBox semantics.
Pattern variants use native CMYK/Lab/spot/DeviceN components through one color-free
cell, nonunit-domain axial gradients and original three-record Type4 meshes with
space-specific Decode. Count/emission, copy, arity and rendering oracles remain
deferred; no interpolation/compositing is claimed to have executed locally.
Full Core handover includes owned exact-arity mask backdrops, native source
page/parentless-group exceptions, actual shading/mesh/function component counts
and distinct uncolored-pattern bindings. Opaque text stamps reset OP/op, OPM,
intent and transparency under q/Q while retaining deliberate lexical DefaultRGB.
Group, mask and pattern-only color dependencies participate in native inventory.

The integrated output-intent consumer embeds the original CMYK printer descriptor
with explicit PDFX/PDFA1/PDFE1 native subtype names, required identifier and Info.
An ordered-list variant preserves all three declarations. Painting binds the
same registered profile with its canonical device alternate so the native
inventory can share the compatible stream. Default imports preserve compatible
intent lists; `ignore-import` explicitly drops catalog intent metadata while
retaining required painting colors/profiles. No condition registry is consulted,
and declarations alone do not establish conformance or certified printing.
Conflicting-intent atomic refusal and broader lifecycle consumers remain part
of the integrated color journey; executable verification remains deferred.

With an existing live builder, its registered printer/destination-capable
`printerProfile` and a cancellation token:

```csharp
builder.AddOutputIntent(new PdfOutputIntentOptions
{
    Subtype = PdfOutputIntentSubtype.PdfX,
    OutputConditionIdentifier = "Custom",
    Info = "Caller-described output condition",
    Profile = printerProfile
}, token);
```

Calling this again appends a declaration; it does not replace the list or select
a physical printer. `MaxOutputIntents` and `MaxOutputIntentTextBytes` bound catalog
metadata, while the ICC/color/storage budgets still apply to retained profiles.
The shared `/color/output-intents` consumer shows all selected subtypes and the
explicit `PdfOutputIntentImportMode.Ignore` loss choice.

`source-external` imports a fixed original PDF with two ordered declarations and
no embedded profiles, disposes the source, saves twice and reopens the copy.
One Info string uses PDFDocEncoding Euro/em dash/fi ligature; another identifier
uses UTF16BE Ω, with explicitly empty Info. Registry text remains inert. Unknown
external identifiers are retained as unresolved declarations without claiming
standard recognition, a calibrated target or conformance. Reported metadata is
fixture design input; only page/text/length values are observations when invoked.

The integrated `/color/journey` has two fixed presets. `mixed-graph` authors all
selected native color families with distinct lexical RGB defaults, shared ICC
profiles and null/device/calibrated alternates, plus image/group/pattern resources.
It repeatedly imports pages into an independently populated destination, closes
the source, applies opaque underlay/overlay stamps, scales/changes page boxes,
removes a page, rewrites twice and performs a typed rotation/Info revision.
`intent-conflict` demonstrates empty-owner adoption and repeated compatible
imports, exact UnsupportedFeature/PDF-016/ImportPages[Async] refusal, and explicit
Ignore metadata loss. Before/after text, page counts and lengths remain consumer
observations when invoked; no native equality, atomicity, resource sharing,
stamp-reset, pixel, conformance or performance oracle is claimed. Finite owner
bounds account for repeated import transactions; output slabs stay one MiB and
request cancellation stays120 seconds. All executable verification is deferred.
The separate Lab `source-clamp` preset imports a fixed original one-page PDF
twice, closes its source and saves twice. Literal operands `[150,-120,140]`
have the normative interpreted values `[100,-80,90]` under its declared ranges.
The report states these as independent source/interpretation expectations;
native copying must preserve the original operands. No rewritten-byte or visual
comparison runs inside the consumer.

```csharp
var space = builder.AddLab(new PdfLabOptions
{
    WhitePoint = new decimal[] { .9642m, 1m, .8249m },
    Range = new decimal[] { -80m, 80m, -90m, 90m }
}, token);
page.SetFillColor(space, new decimal[] { 60m, 20m, -30m }, token);
page.DrawText(font, "Text inherits Lab fill", 40m, 400m, 14m, token);
```

Color definitions and component arrays are distinct. Authored components must
match the selected space's arity and ranges. Source finite out-of-range values
follow native interpretation/clamping rules while their original representation
survives copying; the fixed authored presets use in-range values. No Lab/RGB/CMYK
conversion is performed by these drawing setters.

```csharp
var profile = await builder.RegisterIccProfileAsync(input,
    new PdfIccProfileOptions { LeaveOpen = true }, token);
var alternate = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
var space = builder.AddIccBased(profile, alternate, cancellationToken: token);
```

ICC registration owns an independent bounded byte snapshot. Profile direction
facts distinguish forward descriptors from invertible destination models;
tag presence alone does not prove an inverse. Native serialization preserves
the distinction: `rgb-forward` presets combine nonmonotonic sampled curves,
gamma0 and a singular matrix, while requesting only source ICCBased painting.
Their source capability does not promise an inverse or printer/blending role.
Native serialization preserves
the profile rather than invoking an OS provider or CMM. Alternates retain their
own native meaning and do not authorize admitting an invalid selected profile.
The first five tickets select matrix/TRC models; LUT-only profiles belong to the
separate I34-06 outcome. I34-14 adds output-intent declarations without implicit
printer selection or registry lookup. Print conformance remains a separate scope.

The integrated `/color/icc-lut` consumer uses six original bounded descriptors.
Gray and RGB exercise v2 LUT8/LUT16; v4 adds CMYK LUT16 and multi-stage mAB/mBA
profiles for all three component models. CMYK printer-class tags include all
three intent pairs and a gamut tag. Exact shared tag extents and different channel
arities remain native profile data. The consumer paints through ICCBased handles
and explicit same-arity device alternates, then uses the existing two-page
save/import/source-close/reopen flow. Selected Core admission and lifecycle
integration are complete; all executable verification remains deferred.
These synthetic teaching profiles do not characterize devices or perform local
CLUT interpolation, proofing or color conversion.

The integrated Indexed consumer uses four-entry native palettes over five base
space variants. A path/text fill selects integer index2. A shared4×2 sampled
image packs the source indices `[0,1,2,3]` and `[3,2,1,0]` MSB first into bytes
`1B E4`, with BitsPerComponent2. Native palette bytes map through the actual base
component ranges, including Lab's explicit ranges; they are not RGB conversion
results. The same save/source-close/import/reopen lifecycle retains both palette
and image. It does not invoke I33 DecodeImage for a newly selected color model
or claim an evaluated/rendered pixel result. Full Core handover includes authored
sampled rows, separate Gray alpha, Decode/Interpolate/Intent, immutable binding
reuse and bounded source palette/image admission. Native source-close copying,
removal and actual sync/async stream inventory are integrated. All checks remain
deferred; DecodeImage conversion to these new color models is not implemented.

Integrated spot/DeviceN consumers extend the same path/text/sampled-image lifecycle.
Separation uses an admitted one-input/four-output CMYK Type2 fallback, including
All/None cases where native painting ignores that alternate transform. DeviceN
uses actual multi-input Type0 functions; examples include Cyan/Magenta process
name ordering and repeated None alongside a real spot name. The16-component
case has a single constant knot, demonstrating the finite arity without a large
grid. It paints a tightly packed sixteen-component image rather than silently
using a four-channel buffer. No tint-function evaluation, ink mixing or measured
color fallback is claimed. Core handover includes complete multi-input tint
domains, native Type0/2/3 arity, owned drawing commands above four components,
original non-UTF8 source names, edition/depth/caps and copied payload sharing.
Native output, failure-path, cleanup, async and performance checks remain deferred.

Original profiles and their offline authoring notes live in
[`Fixtures/I34`](../../samples/OpenNetPdf.Samples.Web/Fixtures/I34/README.md). Their
synthetic RGB matrix and gamma values do not characterize any real device.
They are original sample assets, not measured calibration or independent oracles.

The sample accepts fixed selectors only, with no uploads, paths, URLs or request-time
fixture generation. Limits include four pages,16 color definitions, four profile
registrations,8192 bytes per profile,32 tags,1024 curve samples and4096 table
entries; aggregate color data is capped at64KiB. Each owner also has16MiB accounted
storage and finite work/deadline limits. PDF buffers are fixed nonexpanding1MiB
slabs; response arrays are bounded by those buffers. Async routes use actual
async profile acquisition, save, source parsing and import.

Deferred evidence includes compilation, HTTP behavior, independent profile/schema
expectations. Three fixed refusal handlers cover zero CalGray gamma, authored
Lab components outside their ranges and a one-byte ICC registration cap. They
match exact argument/quota errors and let unexpected outcomes propagate; none
has been executed. Remaining deferred evidence includes
invalid definitions and malformed/unsupported profiles, N/N+1 limits,
cancellation, cleanup/ownership, source-value preservation, native output inspection,
round trips, rendering and representative CPU/allocation/peak-memory measurements.
