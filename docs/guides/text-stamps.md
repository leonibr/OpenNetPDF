# Text overlays and underlays

Seat: **Implementer**. Sample source authored against the
settled I18 dispatch;
**implemented — verification deferred**. This document describes
implemented public API recipes. Authorized build/public-API test results are in
the R1 ledger; independent rendering, broader output validation
and performance measurements remain deferred.

The shared web page is `/features/PDF-021`. Its helper is
`samples/OpenNetPdf.Samples.Web/TextStampSample.cs`; the page/handler are
`Pages/TextStamps.cshtml` and `.cshtml.cs`. The coordinator owns navigation and
integration. No independent sample project, renderer or dependency is added.

```csharp
// builder owns font; pageIndex is the current target page index, not a source index.
builder.AddTextStamp(pageIndex, font, "Fixed overlay", new PdfTextStampOptions
{
    Layer = PdfStampLayer.Overlay, X = 40m, Y = 650m,
    FontSize = 20m, Rotation = 33m, Red = .8m, Green = 0m, Blue = 0m
}, cancellationToken);
builder.AddTextStamp(pageIndex, font, "Fixed underlay", new PdfTextStampOptions
{
    Layer = PdfStampLayer.Underlay, X = 60m, Y = 440m, FontSize = 20m
}, cancellationToken);
```

Options default to Overlay, baseline (0,0), size 12, rotation 0 and solid black.
X/Y and positive font size use existing six-decimal, +/-1,000,000 admission.
RGB channels use six-decimal values in [0,1]; rotations use six-decimal degrees
in [-360,360], normalized modulo 360. The font must belong to the destination;
embedding-rights/repertoire restrictions remain binding. An empty text call still
validates arguments/font/cancellation but retains no stamp or font membership.

Positive rotation is counterclockwise around the baseline origin. The text matrix
is `[cos sin -sin cos X Y]`; cardinal matrices are exact. Noncardinal sine/cosine
coefficients round once to six decimals, midpoint-to-even, defining a bounded
approximation rather than perfect real-number rotation. The 33-degree recipe
declares `[.838671 .544639 -.544639 .838671 300 100]`. Transformed admitted
text-bound corners must remain supported. Page Rotate is independent; no display
rotation subtraction, centering or automatic fitting occurs. Cropping clips.

All underlays paint in successful call order, followed by the full original
ordered content, followed by all overlays in successful call order. Later ordinary
DrawText/DrawImage calls remain in the original block. Each stamp isolates its
graphics/text state and establishes RGB/render mode/spacing/scale/rise explicitly;
the original streams are wrapped together to preserve their cross-stream state.
Unsupported overall boundaries (unbalanced q/Q, open BT/ET or unfinished path)
are refused, including at Save after later ordinary drawing. Atomic stamp
publication leaves retained state unchanged on refusal/cancellation; already
consumed work/lifetime charges remain consumed. External Save is nontransactional.

| Preset | Authored behavior |
|---|---|
| `overlay` | Opaque black label plus red/green labels over fixed opaque original RGB PNG and black filled vector |
| `underlay` | Blue label in clear space and red/green labels behind opaque image/vector; hidden text remains extractable |
| `rotations` | 0/90/180/270-degree exact matrices and rounded 33-degree rotation, spanning both layers |
| `order` | Interleaved overlay/underlay calls with overlapping repeated labels; later ordinary text and image stay in the middle block |
| `isolation` | Ended original clip and final CTM followed by stamps outside the original clip |
| `imported` | Generated font/image/vector page copied before source disposal; independent destination font registration exercises same namespace resource collisions |
| `geometry` | Source page 1 with nonzero/fractional boxes, explicitly set page Rotate=90 and independent 0/90-degree stamps |

The geometry source's MediaBox is [12.125 -3.5 612.625 400.75], CropBox
[20 -2 600 390]. Its source index 1 becomes destination index 0. No implicit
origin adjustment occurs. The two baselines are (40,100) and (400,80).

Imported uses the selected Full/Subset policy for both generated source and newly
registered destination ABeeZee. Copied resources retain independent closure after
source builder/reader/stream disposal. The target contains actual copied font,
image and vector resources; stamps require collision-free typed resource names
without replacing strings in original encoded content. Copied already-subset
font closures remain intact; new stamp glyphs belong in the new owned font plan.
Resource-key correctness and glyph inclusion still need independent verification.

`?handler=Download&preset=overlay&embedding=subset` calls synchronous Save;
`?handler=Save` awaits SaveAsync with the same recipe. All fixed presets permit
`embedding=full` or `subset`. `?handler=Describe` returns detached page boxes,
Rotate, extracted text/glyph count and output length; `asynchronous=true` uses
awaited Save. Reader extraction follows executed operators, including occluded
underlays; it is not visible-pixel, semantic reading order or redaction evidence.
The reported noncardinal matrix is declared recipe data, not parsed observation.

`?handler=StampLimit` and `?handler=StampLimit&underlay=true` set
MaxStampsPerPage=1, publish the first nonempty stamp and attempt a second. Only
ResourceLimitExceeded / PDF-080 / AddTextStamp / MaxStampsPerPage maps to 422.
Unexpected success throws; unrelated exceptions/cancellation propagate. The route
returns no PDF and does not itself prove atomic rollback.

Each destination uses one page and at most five stamps. Build caps: pages 8,
stamps/page 64, fonts 4, images 2, indirect objects 128, commands/page 512,
graphics depth 32, text code units/run 1,024 and lifetime 8,192. Content caps are
1 MiB/stream and 8 MiB lifetime; decoded-image lifetime is 65,536 bytes. Font
input/subset caps are 65,536 bytes, 32 tables, 512 glyphs, subset depth 64 and
4,096 edges. PNG caps are input 65,536 bytes, dimension 64, pixels 4,096,
chunks 64, decoded 16,384 and inflated 32,768 bytes. Storage is 64 MiB,
work 32,000,000/operation and 128,000,000 lifetime, deadline 30 seconds.

Readers explicitly cap input at 1 MiB, pages 8, indirect objects 128,
nesting/reference depth 32, collection entries 4,096, token bytes 4,096,
operators/page 2,048, graphics depth 32; image/mask resources 2 each,
encoded-image bytes 65,536, dimensions 64, pixels 4,096, decoded bytes 16,384,
filter chain 4 and predictor row bytes 65,536. Reader content/storage/work/deadlines
match the above. Import caps are one page/call, 1 MiB copied bytes, 128 closure
objects, reference depth 32 and 30 seconds. Extraction allows 8,192 code units
and glyphs per page. These are finite logical bounds, not measured physical peaks.

Output/input slabs are nonexpanding and at most 1 MiB each; successful output
detaches into at most another 1 MiB. Imported may hold input and output slabs
together, plus owners/resources. Description retains detached output while reading.
Delayed collection can retain disposed slabs. Cleanup, RequestAborted, fixed
download filename, no-store and nosniff are explicit. Requests accept no uploaded
PDF, free text/operators/scripts, remote font or native renderer. ABeeZee remains
SIL OFL 1.1 with the existing notice; the RGB PNG is the existing original CC0
asset. R1 codec portability follows the [managed codec contract](codec-hosts.md).

Stamps are opaque solid DeviceRGB text. No opacity/blend/group/optional-content,
tiling/page-number expansion, redaction, annotation or signature preservation is
promised. Hidden original text remains present; covering it does not delete it.
Import keeps its existing relationship/signature refusals. Broader checks remain:
independent rendering/interoperability, exhaustive clip/CTM/color/text-state
isolation, successful order, copied resource collisions/source unchanged,
quota/cancellation/late-failure rollback, subset glyph inclusion, sync/async
count/emit parity, HTTP behavior and representative memory/CPU.


The `compressed=true` query on Download/Save/Describe selects Flate for
applicable ordinary authored content and image streams, preserving copied stream
encodings. Stamp/scale frame streams remain uncompressed; this is not a promise
that every output stream uses Flate. The imported/rotation links expose both
sync and awaited recipes. The R1 ledger records the exercised
compressed and uncompressed variants; broader compatibility remains unproven.
