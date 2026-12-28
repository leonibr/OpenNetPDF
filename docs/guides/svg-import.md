# Native SVG import

I50-01–06 are implemented — verification deferred at `/svg/import` in the shared web
sample. Ninety-two sources and thirty narrow refusal controls are integrated.
This is not a verified SVG conformance claim. No source generation or check has run.

Thirteen viewport/unit/reference sources extend the five initial drawing sources.
Seven reference/viewport controls extend the seven original controls. None has run.
The em example supplies a20px inherited font size; ex explicitly embeds and binds
the bundled licensed ABeeZee font for actual x-height metrics on the same builder.
These metric-unit examples draw shapes; separate explicit-font text sources follow below.

Reference the optional `OpenNetPdf.Svg` project (package ID `PdfLibrary.Svg`) alongside Core. It has no
external package dependencies. Import a bounded stream into its owning builder,
then place the returned drawing into a page destination measured in PDF points:

```csharp
var drawing = await PdfSvgImporter.ImportAsync(builder, source,
    new PdfSvgImportOptions { LeaveOpen = false }, cancellationToken);
var page = builder.AddPage(new PdfPageSize(360, 300));
drawing.Draw(page, new PdfPageBox(20, 20, 340, 280), cancellationToken);
```

The source is untrusted. DTDs, entities, scripts, events and foreign XML are
prohibited. Input, XML characters/depth/tokens, commands, path segments, storage,
work and deadline are finite. The async path reads/disposes asynchronously and
supports nonseekable sources. Import acquires and closes the source before the
native candidate commits; source or cleanup failures must not publish a partial
drawing. Builder/resource atomicity still needs eventual verification.

The initial selected profile covers basic shapes, all path verbs, transforms,
opaque fill/stroke, fill rules and stroke styles. Dimensions are reported in PDF
points. I50-03 streams typed dash-state resources, removing the original
twelve-entry formatter restriction. Dimensions use CSS pixels mapped
at 96 DPI. Placement uniformly centers the drawing
in its destination; reuse requires the same live builder. The rounding report
describes observed scalar lowering before later transformations, not a universal
final-page error bound. Arc approximation has a separately bounded source-CTM
error contract.

Root/nested viewports, viewBox/aspect, overflow and selected absolute/relative
units are integrated. Local defs/symbol/use support forward references and bounded
expansion. The standalone root clips its initial canvas; nested visible overflow
still meets ancestor/root/destination clips. Reports expose expanded instances,
painted bounds and empty viewports; empty intrinsic dimensions produce a validated
placement no-op. I50-03 adds selected selectors/cascade, importance/source order,
inheritance/currentColor/visibility and full solid paint/stroke styling. Separate
fill/stroke alpha and isolated opacity groups are native resources, published
atomically. Sixteen styling consumers cover these surfaces plus font keywords,
explicit family-list metrics and shorthand. Font defaults are deterministic;
family lookup remains restricted to explicit bindings, with no synthetic face.
I50-04 adds native paint servers, markers, geometry clips and luminance masks.
I50-05 adds explicit text/shaping/textPath; I50-06 adds explicit resolver/data-URI
resources, external fragments/CSS and selected PNG/JPEG/native SVG images.
Unsupported selected surfaces explicitly refuse while pending;
none may silently disappear from a successful PDF. No implicit filesystem,
network access or raster fallback is provided. Selected native path [SVG export](svg-export.md) is integrated by I51-01; its remaining outcomes stay separate.

Eventual verification includes independent vector geometry and stroke output,
arc tolerance, source/cleanup failures, exact atomic rollback, reuse/ownership,
async-only streams, XML security, limits/cancellation and CPU/peak memory.

I50-04 is **implemented — verification deferred** with20 `paint-*` sources, bringing the list to54:
linear/radial gradients, alpha/hard stops/repeat/reflect/linearRGB, inherited and
transformed paint servers, gradient strokes, user-space/bbox patterns, markers,
union/mixed-rule geometry clips and luminance masks composed with group opacity.
Colored sRGB/linearRGB mask sources expose actual post-composite luminance;
degenerate/multiple-subpath paths expose original marker vertices/directions.
The boundary-focus repeat source preserves the exact focal point. These recipes
are source-integrated and remain unexecuted. The34 prior sources retain their
implemented status. All native resources stage within the same import candidate.

Mask RGB compositing precedes SVG luminance conversion in an original private ICC
matrix/TRC space, with actual B2A0 inverse data. Report fields
`MaximumMaskCoefficientError` and `MaximumMaskTransferParameterError` disclose
fixed-point representation deltas; zero means no generated mask profile. No
measured device, exact-real transfer or pixel equivalence is asserted. Gradient
calculator programs use an internal fixed operator vocabulary, not user code.
Boundary-focus repeated radial paint uses bounded analytic shading and matched
alpha rather than moving its focus or guessing a finite covering circle.

Markers retain source vertices, whole-path Start/End semantics and intermediate
Mid placements, with cubic/zero-length tangent handling; synthetic arc joins do
not create markers. Undefined opposite-tangent orientation chooses the positive
turn. Native vector clip masks preserve child union and individual clip rules.
Object-box clip/mask effects on zero-width/height geometry are ignored, while
actual empty clips on valid targets erase painting. Pattern cells use native
tiling BBox clips; SVG1.1 pattern overflow-visible behavior is undefined.
MaxResources bounds distinct paint-resource nodes; expansion/depth retain their
separate quotas. Authored SVG paint PDFs do not establish complete managed
shading/pattern preview support; that rendering integration remains separate.

I50-05 is **implemented — verification deferred**. Twenty-two `text-*` sources
bring the selectable source list to76.
These use existing bundled OFL fonts: ABeeZee, AMSerif (Source Serif4), Amiri,
AMJapanese (MPLUS1p), AMChinese (LXGW WenKai GB Lite), and AMKorean (NanumGothic).
The original font and license resources remain in the shared sample. Fonts are
registered on the owning builder with `EmbedOpenTypeFont[Async]`, explicit
`Subset` mode, finite input/subset limits and matching `PdfSvgFontBinding` family
labels. No host-font search, full-font fallback or resource fetching occurs.

Text sources cover basic/styled text, scalar positions/rotation, anchors,
whitespace/spacing, both textLength adjustments, local curved/offset/closed paths,
decoration, stroke/gradient/opacity, composite glyphs and Arabic/CJK language
profiles. Japanese/Simplified Chinese/Korean specify `xml:lang` explicitly.
The unbound-text control expects `SvgFontBindingRequired` from the new profile.
Four further controls explicitly bind ABeeZee and select vertical writing,
unavailable mathematical baseline metrics, unsupported Traditional Chinese
shaping, or a textPath reference to a rectangle. Eighteen controls are selectable;
all remain unexecuted.
Existing54 sources retain their delivered status. The22 text sources complete
one implementation ticket, without counting helpers separately. Their larger finite font/storage/work
ceilings are configured accounting bounds, not measured costs. Eventual text
verification includes native glyph selection/placement, bidi/chunks/clusters,
path distance, ink/cell bounds, straight/curved decorations, atomic font staging, limits,
ownership/async cleanup and CPU/peak-memory. No source or check has run.

Actual shaping preserves logical scalar addressing and indivisible clusters,
chunk anchors and bidi, calibrated path distance and native per-glyph matrices.
Object bounding boxes use metric glyph cells; decoded outlines bound actual ink.
Curved decorations follow separately bounded offset contours, without bridging
subpaths. Font resources publish in the same atomic drawing candidate.
The selected profile remains horizontal and uses the actual Core TrueType/script
support. Missing baseline/decoration metrics, conflicting cluster positions,
Traditional Chinese shaping, stretch textPath, non-normal font-stretch,
non-none font-size-adjust and nonzero glyph-orientation-horizontal explicitly
refuse. Ordered family fallback uses at most8 explicitly supplied candidates;
there is no synthetic or system font. Precision/depth limits remain explicit.

I50-06 connects explicit resource resolution to the same atomic native drawing.
Sixteen `resource-*` journeys bring the shared sample to92 sources and30 controls:
PNG/JPEG fitting and transforms, data URI PNG, nested SVG with defer/viewBox,
external use/gradient/clip/textPath fragments, nested CSS imports with returned
resource origins, and images inside patterns and luminance masks.
The sample resolver is a closed in-memory map. The JPEG is the existing licensed
sample resource; the PNG is the existing CC0 I15 card. ABeeZee is explicitly bound
for the external textPath. No arbitrary host URL, path, upload or font is accepted.

Pass `PdfSvgImportOptions.ResourceResolver` for external resources. Implement
`IPdfSvgResourceResolver.Resolve` and `ResolveAsync`, returning a stable opaque
identity, media type and bytes. Async import invokes the async callback; perform
actual I/O asynchronously if your resolver uses I/O. The initial referring
resource is null; nested requests carry the returned containing resource identity.
Resolve relative references within your own policy. The importer supplies no
network/filesystem access and does not infer a root document URL. Data URIs need
no resolver. Returned bytes are snapshotted before reuse; conflicting bytes or
media/charset for the same identity fail, as do MIME/signature mismatches, cycles
and missing required fragments. Callback failures propagate rather than looking
like successful imports or expected feature refusals.

Configure finite `MaxResources`, `MaxResourceBytes`, `MaxResourceBytesPerItem`,
`MaxReferenceDepth`, `MaxImagePixels` and `MaxImageDecodedBytes` alongside existing
XML/CSS/node/command/work/storage limits. Image totals aggregate distinct decoded
sources. Fixed sample resource requests use64MiB accounted storage and100M work,
262144 aggregate resource bytes/65536 per item and8192 pixels/65536 decoded bytes;
these are configured accounting bounds, not measured memory or performance.
Image viewport fitting includes meet/slice/none and nested SVG defer semantics;
image overflow defaults hidden. PNG/JPEG remain actual embedded native images,
and referenced SVG remains native geometry. No screenshot fallback is added.

Mask Gray/RGB images use matched original ICC white/transfer data, preserving
encoded grayscale JPEG. External CSS honors BOM, supported MIME charset and
leading @charset, defaulting to UTF8. Selected BCL UTF8/UTF16LE/BE/ASCII/Latin1
encodings are supported; other encodings explicitly refuse. Existing PNG/JPEG
codec/deployment profiles still apply. Additional resource controls cover
MIME/identity/cycle/missing/denied, item/aggregate/count/depth/image totals and
pre-cancellation. All source/output, resolver call/lifetime, limits, ownership,
atomicity, async, cancellation, fidelity and CPU/peak-memory verification is
deferred. Source integration alone does not establish SVG conformance.
