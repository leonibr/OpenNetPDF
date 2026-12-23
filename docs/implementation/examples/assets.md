# Assets, encoded streams, samples and font programs

`/assets/images` integrates I41-01/02, **implemented — verification deferred**.
Inventory explicitly selects implemented kinds:

```csharp
var assets = document.GetPageAssets(0,
    new PdfAssetExtractionOptions { Kinds = PdfAssetKinds.Image }, token);
var image = assets.Assets.First(asset => asset.Kind == PdfAssetKind.Image);
document.CopyAssetTo(image, destination,
    new PdfAssetCopyOptions { Representation = PdfAssetRepresentation.EncodedStream }, token);
```

GetPageAssetsAsync and CopyAssetToAsync use actual awaited source/destination I/O.
Default Kinds=All now includes image/font/path inventory for admitted source
variants. Explicit flags select a narrower inventory. Repeated page/Form calls keep separate occurrence paths;
assets deduplicate by actual resource identity, without byte comparison or hashes.
Resource metadata and per-occurrence GraphicsState remain separate: one image can
be used with different transforms, clipping, Form bounds or transparency.
Clip segments retain native m/l/c/v/y/re/h operands and each construction matrix,
including mixed or singular transforms. ColorDefaults retains actual effective
DefaultGray/DefaultRGB/DefaultCMYK entries. FillPaint and ColorState retain inherited
literal paint commands, matrices, selected resources and admitted overprint/intent
provenance; q/Q and Form boundaries restore that history. Referenced streams join
the dependency assets. This metadata does not evaluate colors or render a stencil.

Source object numbers use long? without truncation; unavailable offsets stay null.
Dictionary entries use normalized native byte-name enumeration, not original parsed
key order. Metadata and dependency indices describe admitted masks, globals, color
resources and other streams without pretending they are ordinary paint occurrences.
Dependencies can be downloaded using their reported bounded assetIndex selector.

EncodedStream is the exact parsed payload before PDF filters. DecodedStream removes
transport filters while retaining terminal codec data. JPEG/fax/JBIG2/JPX data may
need separately reported masks/globals/color metadata; neither representation is
page rendering or automatically a standalone image file. Generic .bin downloads
reflect that distinction.

Explicit intrinsic image sample rows use the same live reader and image handle:

```csharp
var info = await document.DecodeAssetImageToAsync(image, destination,
    new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = 1_048_576 }, token);
```

The synchronous counterpart is DecodeAssetImageTo. The returned PdfDecodedImageInfo
reports dimensions, Gray/Rgb color, sample precision, storage bits, alpha, row bytes
and byte length. Output is tight top-down unsigned interleaved samples with
unassociated alpha last when present. Precision up to eight bits uses one byte;
higher precision uses two big-endian bytes with right-justified values. There is
no header, padding or range stretching. Native packed Gray/RGB and selected JPEG,
fax, JBIG2/globals and JPX codecs reuse their existing bounded row decoders.
Supported intrinsic JPX alpha is returned, including intrinsic samples whose alpha
would be ignored for painting; this is neither rendering nor appearance export.

Image masks, external/color-key masks, nonidentity Decode, unsupported color
mappings, Interpolate=true and non-RelativeColorimetric intrinsic Intent refuse
UnsupportedFeature/PDF-032. Per-occurrence clipping, color defaults, transparency
and overprint/intent metadata remain separate; sample decoding does not evaluate
them. Alpha PNG and Indexed inputs still support encoded/transport extraction,
but deliberately have sample-refusal controls. Eight other recipes offer sample
layout reports and generic raw downloads, including genuine sync/async paths.

The ten fixed recipes cover original repeated nested Forms, PNG alpha dependencies,
baseline/progressive JPEG, fax, JBIG2 with globals, Indexed color and JPX/alpha.
Some sources are authored from already admitted fixture registration before opening
the reader. Asset extraction itself does not import/build/save through a builder.
No dynamic source-construction or consumer handler has been executed.

Payload handles require their original live reader. Metadata remains readable after
disposal, but copy/decode does not. Destination must be writable and distinct from
the source; LeaveOpen=true is the default. Argument validation precedes output
ownership. Failed copying can leave a prefix, and the sample discards that buffer.
It does not promise caller-output rollback or close the reader's source as cleanup.

The sample caps assets at 128, occurrences 1,024, Form depth 16/invocations 256,
path segments 4,096, metadata nodes 8,192/depth 32, encoded/decoded visits 4 MiB,
work 20M and accounted storage 16 MiB with 30-second operations and 180-second requests.
Reader generic/lifetime limits also apply. Source authoring/output uses fixed 1 MiB
slabs and bounded response arrays. These are consumer limits, not measured low-memory
results. Codec/profile admission and all publication/cleanup constraints remain.

Controls isolate foreign/disposed handles, local work
and output caps, unsupported mask/Indexed sample decoding and a sample output cap.
Setup is outside the exact operation/feature/limit catches; unexpected
success, unrelated errors and cancellation propagate. No tests, builds, requests,
output/byte-equivalence/browser/render checks, throughput or CPU/memory measurements
ran. Named advanced variants remain.

## Font programs

`/assets/fonts` integrates I41-03, **implemented — verification deferred**.
Use `Kinds = PdfAssetKinds.Font` (or explicitly Image|Font). Default All also includes
paths. A font occurrence is one Tj/TJ/quote
show, including empty shows, with the actual graphics CTM and invocation path;
it is not one occurrence per glyph, TJ fragment or Tf selection. Repeated native
font resources deduplicate by actual identity, with direct identity retained too.

PdfAsset.Font reports Subtype, BaseFontName, ProgramSubtype, IsEmbedded and
dependency indices. Metadata retains root/descendant/descriptor dictionaries,
Encoding, ToUnicode, widths and glyph maps. Program/ToUnicode/CID streams are
separate attributable auxiliary assets. Main-font SourceObjectNumber describes
the actual font resource (null for direct resources), while payload offset/length
describe the embedded program. A nonembedded font has no payload/offset; copying
it throws ArgumentException with parameter asset. No host font is located.

CopyAssetTo[Async] writes the actual embedded program. EncodedStream keeps its PDF
transport; DecodedStream removes transport. Neither recreates a TTC/OTC container,
restores omitted glyphs, changes subset names or proves that redistribution is
permitted. Unsupported font/program combinations refuse; inventory is structural
and does not execute the font or establish program correctness/rendering fidelity.
Existing resource admission remains binding, including stricter nested-Form guards.

Six fixed recipes cover Full/Subset glyf, standalone CFF, collection-selected
glyf/CFF programs actually saved in PDF, and original nonembedded Helvetica with
Tj/multi-fragment TJ. Registration source preparation uses the existing bounded
licensed fixtures. Collection fixtures keep the established AMGlyph/AMTest names;
ABeeZee and Source Sans full notices remain in the sample and linked from the page.
Extraction does not import/build/save the reader's resources through a builder.

Reports project metadata after reader/source closure; copying precedes closure.
Dependency downloads use bounded snapshot indices and generic binary filenames.
The font sample caps assets128, occurrences1024, metadata nodes32768/depth32,
encoded/decoded visits4MiB, local work50M and storage32MiB, with finite owner caps,
30-second operations and180-second requests. Controls isolate nonembedded copy,
foreign/disposed handles and asset/occurrence/metadata/output ceilings. All remain
unexecuted; no byte oracle, checks or performance measurements ran.

## Native paths

`/assets/paths` integrates I41-04, **implemented — verification deferred**.
Select Path for geometry or All for the admitted image/font/path inventory.
Five original path inputs plus an existing mixed-resource authoring recipe expose
native operands, mixed/singular matrices, curves, repeated nested Forms, line/gs
state and nonzero Crop/Rotate. A clip/n-only recipe has no painted path by contract.
The mixed-resource source's geometry is separate from the five original inputs.

Each Path asset retains the exact paint operator and immutable m/l/c/v/y/re/h
segments, with original finite operands and a matrix for each construction step.
Those matrices are authoritative; occurrence Transform describes paint-time CTM
and cannot replace them. Keep v/y implicit controls and remembered transformed
current/subpath points; singular matrices need no inverse. s/b/b* retain their
implicit closing semantics. No flattened stroked outline or ink bounds is claimed.

PaintState is a metadata dictionary with GraphicsState, StrokePaint, LineWidth,
LineCap, LineJoin, MiterLimit, DashPattern, DashPhase and RenderingIntent. StrokePaint
retains literal uppercase stroke commands and resolved resources; GraphicsState
retains existing fill/color/clip/transparency and attributable dependencies.
Direct line operators and ExtGState line values follow actual order and q/Q/Form
scope. Paint with pending W/W* uses the previous clip; the new clip governs later
painting. FormBBox and clip winding remain explicit. This is source metadata,
not rasterization, clip application, mask composition or SVG export.

Path assets have no encoded payload or source stream identity. CopyAssetTo on one
throws ArgumentException(asset). Geometry JSON is detached after source disposal;
dependencies remain individually attributable streams. Sample ceilings bound
assets128, occurrences1024, Form depth16/invocations256, segments4096, metadata
nodes16384/depth32, encoded/decoded visits4MiB, work20M and storage16MiB, with owner
limits and finite deadlines. Segment/occurrence/metadata/work and nonstream-copy
controls remain unexecuted. Original fixture scripts only wrote input bytes.

All four I41 implementation outcomes are delivered with verification deferred;
that is not complete PDF-032 family coverage or release acceptance. Unsupported
font programs/Type3/variable/container variants, complex color/mask composition,
separately executed appearance programs and rendered export remain named scope.
