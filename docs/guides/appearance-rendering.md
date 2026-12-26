# Normal appearance rendering

I48-04 is **implemented — verification deferred**. The shared
`/render/appearances` page connects51 fixed journeys and eight controls.
No source generation, rendering, request, build or verification has run.
This is not release acceptance or an independent pixel oracle.

`PdfRenderOptions.AppearanceMode` defaults to
`PdfRenderAppearanceMode.IncludeVisible`. The renderer executes eligible normal
annotation and widget appearances after page content, in original Annots order.
It selects an N stream directly or the exact N[/AS] entry. It never selects the
first state, derives a checkbox/radio appearance from V, regenerates artwork,
uses icon names as artwork or renders annotation/form rich XML. Widget values
remain independent field metadata. Popup chrome, actions, signing and R/D
viewer events are outside this operation.

```csharp
using var pixels = await PdfRasterizer.RenderAsync(document, 0,
    new PdfRenderOptions {
        AppearanceMode = PdfRenderAppearanceMode.IncludeVisible
    }, cancellationToken);
```

Invisible, Hidden, NoView, zero-area and hidden optional-content slots do not
paint. The original Form resources, nested glyphs/images/patterns, groups and
masks use the same guarded source interpreter and aggregate allowances as page
content. The transformed appearance BBox is mapped to Rect once, with native
Matrix and widget rotation already carried by the AP. Rectangle/BBox clipping
and initial annotation graphics state are independent of the page content's
final clipping/color/line/transparency state. Metadata C/BS/CA/MK is not a second
overlay on the explicit AP; in particular annotation CA is ignored when AP
exists. NoRotate retains the stored upper-left anchor. NoZoom does not invert
DPI, which describes sample density rather than a separate viewer zoom.

Required missing or unmatched normal appearances fail with
`UnsupportedFeature`, feature `PDF-040`, and
`PdfLibrary.RenderReason = I48-appearance-required`. A singular or
nonrepresentable BBox/Rect map retains the explicit
`I48-appearance-geometry` profile. A link with absent Border has PDF's
width-one default and therefore needs usable artwork. Explicit zero-width or
transparent border metadata can establish a nonpainting link when usable N is
absent, respecting BS precedence. If actual N exists, its program remains
authoritative even when border metadata says zero.

Explicit `ContentOnly` excludes eligible appearances and adds bounded,
coalesced `RequestedAppearanceExclusion` report entries. The two dedicated
native sources include one with missing N: exclusion is deliberate caller
intent, never a fallback after an AP failure. All-state source/resource
admission still runs, including inactive, excluded and hidden appearances.
Unsupported or malformed resources are not made safe by exclusion.

The27 original native sources cover N/state selection, overlapping Annots
order, nonzero BBox origins, skew/reflection, rotation, flags, a valid
zero-area widget, OC, nested Form/group/image resources and independent initial
state. The state case with a widget supplies native button artwork; no widget
art is invented. The24 author/fill journeys reuse delivered public consumers
for every ordinary annotation subtype and all seven field variants: text,
checkbox, radio, push button, combo, list and unsigned signature. Glyph sources
use licensed static glyf faces. The rich-text case uses ABeeZee regular/italic;
Source Sans CFF is not presented as a renderer success profile.

`lifecycle-import-replay` imports the fixed note source with repeated page
selection `[0,1,0]` and closes it before later use. `lifecycle-page-edits` also
reorders `[2,1,0]`, rotates, crops, scales and removes an unrelated page after
source closure. The existing author/fill constructors save twice and reopen
their structural observations. Final rendering opens those original saved
bytes, then closes document/input before returning owned rows. Save lengths,
metadata and pixels are observations, not executed assertions.

Source input is bounded to4MiB and read through a nonseekable stream with at
most37 bytes per read. Async mode rejects synchronous reads/disposal; explicit
matching bounded memory scratch is supplied. Native sources use200×160-point
pages at18 DPI, yielding50×40 pixels, except `native-nozoom` at37 DPI.
Ordinary authored612×792-point pages use18 DPI, yielding153×198 before rotation;
the lifecycle page-edit source also changes its page dimensions.
Reader/render caps are512 per dimension,262,144 pixels,1MiB output,128MiB accounted
storage,16MiB decoded bytes,300 million work, bounded source resources and
60-second operation deadlines under a180-second journey deadline. These are
configured limits, not measurements. Author/fill construction retains the
existing helpers' separate finite limits. The shared admission gate returns429 on
overlap with no queue; pixel response writes finish before disposal.

Eight refusal consumers open a valid source outside their narrow Render or
RenderAsync catch. Five expect only PDF040/I48-appearance-required: missing AP,
absent or unmatched state, missing normal entry and a default-width link. Pixel/work
limits retain PDF080 with their exact limit names; cancellation retains the
original token. Unrelated failures propagate. Existing font/codec/color/
security/numeric profiles and other consumers' closed admission profiles
remain binding. Visual fidelity, conformance, cleanup, async ownership,
quota/cancellation and performance evidence remain deferred.
