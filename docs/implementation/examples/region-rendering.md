# Regions and bounded thumbnails

I48-05 is **implemented — verification deferred**. The shared `/render/regions`
consumer has40 fixed journeys and ten controls. No source generation, rendering,
HTTP request, build or other verification has run. This establishes no visual,
performance, conformance or release-readiness evidence.

The consumer uses the existing `PdfRasterizer.Render` and `RenderAsync`,
`PdfRenderOptions.PageBox`, `Region`, `AdditionalRotation`, `Dpi` and limits.
There is no additional public convenience API, rasterizer or resampler.
Selected bounds intersect MediaBox and then the requested source-coordinate
region. Bleed/Trim/Art use their existing Crop/Media fallback when absent.
Page rotation and additional rotation combine;90/270 swap output dimensions.
The public result supplies actual EffectiveRegion, EffectiveRotation, DPI,
width/height/stride and the existing bounded renderer report.

```csharp
using var page = await PdfRasterizer.RenderAsync(document, 0,
    new PdfRenderOptions {
        PageBox = PdfRenderPageBox.Crop,
        Region = new PdfPageBox(30, 40, 130, 120),
        AdditionalRotation = 90,
        Dpi = 36
    }, cancellationToken);
```

The original geometry source has Media `[10,20,250,200]`, Crop
`[30,40,230,180]`, Bleed `[25,35,235,185]`, Trim `[40,50,220,170]` and Art
`[55,60,205,160]`. Sources cover all boxes and right-angle rotations, combined
source/additional rotation, a one-point-wide region and an intersection that
extends outside the page. Disjoint regions fail with ArgumentException(options),
not a successful blank result. Invalid/empty/nonfinite regions and invalid
DPI/rotation retain ordinary option validation.

Thumbnail presets read actual page metadata to choose one DPI for both axes.
For rotated effective dimensions `w,h` and positive target `W,H`, the sample
uses `min(2400, 72 * min((W-.5)/w, (H-.5)/h))`. The half-pixel headroom allows
the renderer's ceiling-rounded dimensions to stay within the selected target;
the target also becomes the actual MaxWidth/MaxHeight guard. Presets include
128×96 landscape,64×128 portrait,1×1, rotated and narrow geometry. Aspect ratio
is preserved through one scalar transform, with ordinary pixel quantization.
The fit may underfill and is not claimed maximal; no axis stretching or
post-render resampling occurs.

Feature journeys reuse existing original/native or public-authoring sources for
paths, composite TrueType text, image Matte, CCITT/JBIG2 globals, JPX alpha,
progressive JPEG, inline images, calculator functions, radial shading, Coons
mesh, Type2 tiling, transparency, layers and normal APs. The explicit layer
override uses this live document's I37 evaluator. ContentOnly is an explicit
appearance choice and reports exclusions. Additional thumbnails exercise text,
tiling and a real form text AP. All existing admitted font/codec/color/
transparency/numeric/security profiles remain binding; cropping is not a
mechanism for skipping structural or active-cycle validation.

Input is fixed and bounded to4MiB, nonseekable and limited to37 bytes per read.
Async mode rejects synchronous reads/disposal and supplies matching bounded
memory scratch. Source/document close before owned rows are returned. Ordinary
renders use36 DPI,512 per dimension,262,144 pixels and1MiB output; thumbnails
apply smaller dimension caps. Reader/render storage is128MiB, decoded render
allowance32MiB, work300 million and operation deadlines60 seconds under a
180-second journey deadline. Source authoring helpers retain separate finite
limits. These are configured bounds, not CPU or peak-memory measurements.
Shared admission rejects overlap with429 and no queue. Raw response writes
complete before pixel disposal; no base64 image is injected into HTML.

Ten controls acquire a valid geometry source outside their narrow Render or
RenderAsync catch. Five retain exact option argument failures for outside,
empty or nonfinite regions and invalid DPI/rotation. Four retain PDF080 with
MaxWidth, MaxPixels, MaxOutputBytes or MaxWork. Cancellation retains the
original pre-cancelled token; unrelated failures propagate. All controls and
source-close/cleanup/async/geometry/thumbnail/feature comparisons remain
unexecuted observations awaiting user-authorized verification.
