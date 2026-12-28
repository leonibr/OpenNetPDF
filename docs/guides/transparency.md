# Transparency and group soft masks

Seat: **Implementer**. Sample source is authored against the
I31 dispatch.
**I31-01 through07 implemented — verification deferred.** Alpha, all sixteen blends,
reusable groups, Alpha masks and Luminosity masks have Core and shared sample
integration, including the import/edit/revision graph journey. No
builds, tests, browser runs, output validation, rendering, benchmark, hash or
review commands were run for this authoring work.

The existing `samples/OpenNetPdf.Samples.Web` app serves the overview at `/transparency`.
Each fixed recipe below supports `?handler=Run&asynchronous=false` for sync I/O,
`?handler=Run&asynchronous=true` for awaited async I/O and `&download=true` for a
detached PDF. Without download, JSON contains public-reader text and page
geometry observations from that execution. A request executes the recipe; these
reports are not saved test results or independent output oracles.

| Ticket | Route | Authored behavior |
| --- | --- | --- |
| I31-01 | `/transparency/alpha` | Stroke/fill constants 0, 0.5 and 1, AIS/TK combinations, q/Q restoration, complete reset, DeviceRGB page group, opaque overlay after an alpha-zero final state. |
| I31-02 | `/transparency/blends` | Normal, Multiply, Screen, Overlay, Darken, Lighten, ColorDodge, ColorBurn, HardLight, SoftLight, Difference, Exclusion. |
| I31-03 | `/transparency/blends` | Hue, Saturation, Color and Luminosity appear in the same complete DeviceGray/DeviceRGB sheets. Each named mode remains a native PDF operation. |
| I31-04 | `/transparency/groups` | Four I/K combinations, explicit CS only for isolated author groups, inherited CS for nonisolated groups, nonzero Bounds, reused/nested immutable handles, transformed placements and parent alpha. |
| I31-05 | `/transparency/alpha-mask` | Gray/RGB group Alpha masks, source text suppression, CTM capture, AIS, per-object versus group-once masking, SMask None, PNG own-mask precedence, alpha zero outside Bounds. |
| I31-06 | `/transparency/luminosity-mask` | Black and nonblack Gray/RGB BC, nonzero outside-BBox luminosity, same overlap/CTM/PNG recipes, fixed Identity/nonisolated source controls and transfer refusal. Nested Alpha→Luminosity mask graphs are also consumed in the journey. |
| I31-07 | `/transparency/journey` | Full selected shared graph create→open/extract→atomic import twice→source close→opaque underlay/overlay→scale resize/rotation→rewrite/reopen→typed incremental rotation→reopen. |

Every positive row saves its own authored document and opens/extracts all pages
through the selected sync/async public path. The blend route delivers the
separable and nonseparable sheets together; neither row is represented by a
renamed empty PDF. Output is one or two pages per recipe, with an eight-page cap.
The download is that generated document, except the journey returns the final
incrementally revised document. There is no upload, filesystem path, URI,
arbitrary blend name, CSS expression or native rasterizer input.

## Recording patterns and lifetimes

`TransparencySample*.cs` contains the complete recipes; the snippets below show
the public seams, not an alternative implementation.

```csharp
page.SetBlendingColorSpace(PdfBlendingColorSpace.DeviceRgb, token);
page.SaveGraphicsState(token);
page.SetTransparency(new PdfTransparencyOptions
{
    StrokingAlpha = 1m,
    NonstrokingAlpha = .5m,
    BlendMode = PdfBlendMode.Multiply,
    AlphaIsShape = false,
    TextKnockout = true
}, token);
page.SetFillRgb(.9m, .2m, .1m, token);
page.MoveTo(20, 20, token);
page.LineTo(100, 20, token);
page.LineTo(100, 100, token);
page.ClosePath(token);
page.Fill(PdfFillRule.Nonzero, token);
page.RestoreGraphicsState(token);
page.SetTransparency(null, token);
```

Null `SetTransparency` is a complete replacement: opaque stroke/nonstroke,
Normal, AIS false, TK true, SMask None. It does not reset CTM, clipping, colors,
line style or text state. Color/state changes follow terminated paths. q/Q
restores the selected subset and colors. The alpha recipe independently assigns
TK and AIS; repeated DrawText calls are separate text objects. It does not claim
to prove glyph-overlap behavior within a single text object. TK and group K have
different meanings.

```csharp
var recording = builder.BeginTransparencyGroup(new PdfTransparencyGroupOptions
{
    Bounds = new PdfPageBox(10, 10, 120, 120),
    Isolated = true,
    Knockout = false,
    BlendingColorSpace = PdfBlendingColorSpace.DeviceRgb
}, token);
recording.SetFillGray(.7m, token);
// Record terminated paths, text, images or earlier completed groups here.
var group = recording.Complete(token);
page.DrawTransparencyGroup(group, 1, 0, 0, 1, 40, 60, token);
```

Groups and masks share the document builder's ownership. There is no temporary
builder, group Dispose, callback or forward reference. Complete freezes the
recording; a completed group cannot acquire new edges. Nonisolated authored
groups must use `BlendingColorSpace = null`; isolated groups have an explicit
selected CS. Bounds are Left/Bottom/Right/Top, clip members in local coordinates
and do not implicitly scale like image dimensions. All affine coefficients are
explicit. A group result receives parent alpha once; its member compositing has
the selected group entry semantics.

```csharp
var mask = builder.AddSoftMask(group, new PdfSoftMaskOptions
{
    Kind = PdfSoftMaskKind.Luminosity,
    BackdropRed = .8m, BackdropGreen = .45m, BackdropBlue = .2m
}, token);
page.Transform(1, 0, 0, 1, 60, 545, token);
page.SetTransparency(new PdfTransparencyOptions { SoftMask = mask }, token);
page.Transform(1, 0, 0, 1, 20, 0, token); // painting moves relative to captured mask
```

Mask authoring requires an isolated same-owner completed group with explicit
DeviceGray/RGB. Alpha has only zero backdrop fields and omits BC. Luminosity
uses the component model's BC fields; irrelevant nonzero components are errors.
The sample uses black/default and nonblack backdrops, with painting crossing the
100×100 mask Bounds. Alpha outside Bounds is zero; Luminosity uses BC's
luminosity there. Core records Identity transfer and delegates compositing to a
PDF consumer. No pixel formula, extra decoded mask plane or surface proportional
to Bounds is allocated by these recipes.

The overlap pair uses identical two-object geometry, colors and alpha, first
masked object by object and then recorded in one group and masked once. It does
not assert those arrangements produce the same pixels. The PNG with its own
SMask is painted wholly outside the active group-mask Bounds to expose mask
precedence in a future independent visual check. Constant alpha still applies.
The following complete reset explicitly records SMask None. Mask-source text
`MASK ONLY` is intended to be suppressed by extraction; a distinct normally
painted `Group text` resource remains extractable. Extraction is structural and
does not prove visibility or secure text removal.

## Copy and incremental consumers

The journey copies one page twice in one import, preserving shared group/mask,
font and PNG closure. Destination registration uses its own fixed font for
stamps. Both the source reader and source stream close before consumers save the
destination. It adds opaque underlay and overlay stamps, despite a deliberately
hostile final source state (zero alpha, Multiply, AIS true, TK false and a mask).
Scale resize and rotation preserve the copied page Group. Reopening reports
geometry/text. A separate `PdfRevisionChanges.PageRotations` update appends a
rotation revision; `PdfRevisionSaveReport` and latest `PdfVersionInfo` are
reported with the reopened pages. Untouched painting resources are preserved by
the existing revision contract; no new transparency revision replacement field
is invented. No byte-prefix equality or independent rendering assertion is
performed. Revision signature-impact facts are not signature validity evidence.

Until I31-07 is integrated, new transparent models may be readable/savable while
the import/stamp-copy paths still refuse their resource graph. Each earlier row
avoids importing its generated transparency. Its opaque authored-page stamp
still depends on the corresponding I31 state-isolation implementation. The
journey specifically consumes I31-07; it does not catch integration failures and
return a successful opaque substitute.

## Fixed source admission and refusal controls

On `/transparency/blends`, `/alpha-mask`, `/luminosity-mask` or `/journey`, append
`?handler=Source&control=identity&asynchronous=true`, choosing a control below.
The route prefix is `/transparency` for every row. Both I/O branches are linked
from the page. Fixed original tiny PDFs are authored into capped slabs with exact
ASCII stream lengths and xref offsets; they contain no caller-controlled input.

| Control | Intended source outcome |
| --- | --- |
| `identity` | Luminosity source with Identity TR and explicit RGB BC is admitted. |
| `nonisolated` | Legal source mask group with I false, K true and standalone required RGB CS is admitted; authoring remains stricter. |
| `blend-array` | Bounded BM array chooses first recognized Multiply after an unknown entry. |
| `blend-fallback` | BM array with no selected names uses normative Normal fallback. |
| `transfer` | Legal exponential transfer function is UnsupportedFeature/PDF-015 before execution. |
| `unknown-blend` | Single unknown BM name is UnsupportedFeature/PDF-015. |
| `cycle` | Group→ExtGState→SMask→same group is MalformedInput. |
| `states` | Two distinct admitted ExtGState definitions with MaxTransparencyStates=1 exceed that exact limit/PDF-080. |

Only expected source-control failures return safe JSON/422, restricted to the
selected error code/feature/limit and Open/GetPageText operations. Unexpected
errors, argument mistakes, cancellation, I/O failures and any failed positive
recipe propagate. A negative control that unexpectedly succeeds throws. These
are authored consumer recipes, not independent fixture oracles or executed test
results. There is no broad exception-to-empty-text or successful-PDF fallback.

## Finite envelopes and deferred checks

Each build/open owner has finite 128 transparency states, 32 groups, 16 masks,
depth 12 and 512 invocations; the state-control source deliberately lowers only
the reader state cap to one. Other sample ceilings include eight pages, 512
indirect objects, 24 graphics-state depth, 4096 recording commands per page,
8192 reader operators per page, 1 MiB per content stream, 8 MiB lifetime content,
64 MiB accounted storage per owner, 10 million operation work and 100 million
lifetime work. Each operation has a 30-second deadline; positive recipes have a
120-second total cancellation deadline and source controls 60 seconds. Both
request cancellation and deadlines flow through public operations.

ABeeZee and the original RGBA PNG are existing embedded licensed sample assets;
their sources close after registration. Font input/subset cap is 64 KiB, 32
tables, 512 glyphs, subset depth 32 and 4096 edges. PNG cap is 64 KiB encoded,
64×64/4096 pixels, 64 chunks, 16 KiB decoded and 32 KiB inflated. Four destination
fonts and one image registration allow the copied graph and stamp resource.
Import allows two pages, 4 MiB copied bytes, 512 closure objects and depth 32.
Revision permits 32 changed objects and four revisions with the same finite
storage/work/deadline controls. No caps imply all maxima fit simultaneously.

Every output/source buffer is a fixed nonexpanding 1 MiB MemoryStream slab,
Save/Revision also has MaxOutputBytes=1 MiB, and only the final at-most-1-MiB
detached array reaches FileResult. Intermediate slabs coexist in the journey;
these sample-owned buffers are separate from each Core owner's accounted storage.
Responses set no-store, nosniff and fixed PDF/JSON/HTML types. There are no native
processes, asset downloads, generated font installations or hidden network calls.

Deferred checks include dictionary/resource identities and version floor, all
blend and I/K independent visual fixtures, alpha endpoints and stroke/fill
distinction, AIS/TK semantics, capture/Bounds/BC behavior, per-object/group-once
comparison, PNG precedence, mask-only text suppression, nesting/sharing/cycle
handling, rewrite and revision graph preservation, opaque stamp isolation,
sync/async equivalence and actual byte I/O, all cap boundaries, cancellation and
cleanup/stream failure. Allocation, peak-memory and CPU evidence also remain
unmeasured. Device colors are not calibrated color matching. CMYK/ICC/spot,
overprint, non-Identity transfer, JPX/Matte and other unselected models retain
their explicit unsupported scope; no flattening, raster output or release
readiness claim is made.
