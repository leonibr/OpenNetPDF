# Image codecs and canonical samples

Seat: Implementer. The approved I33 contract
defines the selected profiles. I33-01..14 baseline/progressive JPEG,1-D/2-D fax,
selected TIFF, JBIG2 MMR/arithmetic/refinement/symbol/text/halftone and selected
lossless/lossy/alpha JP2 are implemented with matching Web consumers and
documentation; verification is deferred. I33-15 adds the integrated cross-codec journey below.
The TIFF paths include raw/PackBits, TIFF LZW/predictor, MH/T.4/T.6, packed Gray,
Gray/RGB16 and separate unassociated alpha. Explicit page selection is shown by
the three-directory fax input. Source16-bit images require PDF1.5; soft masks
retain their1.4 minimum. This is selected-profile support, not universal TIFF.
No compilation, HTTP, output, conformance, rendering or performance checks ran.

The same Web application hosts `/images/codecs` and fixed child consumers:

| Route suffix | Fixed inputs |
| --- | --- |
| `jpeg-baseline` | Existing licensed Gray/RGB64×64 JPEGs |
| `jpeg-progressive` | Original Gray/RGB16×16 ramps, encoded offline |
| `fax-1d` | Eight-white/eight-black rows, both BlackIs1 settings |
| `fax-2d` | Mixed T.4 and Group4 reference-line records |
| `tiff-basic` | Gray2 strips; big-endian RGB16 planes/orientation6; RGBA8 tile; palette4 PackBits |
| `tiff-lzw` | Gray8/16 rows with TIFF LZW and horizontal prediction |
| `tiff-fax` | Modified Huffman, T.4 and T.6, including explicit selection from a three-directory input |
| `jbig2-mmr` | Original finite page and immediate MMR region, without PDF-forbidden EOP/EOF |
| `jbig2-arithmetic` | Original generic templates0–3 and refinement templates0/1 with an intermediate reference |
| `jbig2-text` | Arithmetic/Huffman symbols and text, independent globals, retained-context dictionary reuse |
| `jbig2-halftone` | Arithmetic pattern dictionary, Gray bitplanes, grid and clipped-cell skip presets |
| `jp2-lossless` | Original Gray8/16 and RGB reversible JP2 inputs |
| `jp2-lossy` | Original RGB irreversible transform input |
| `jp2-alpha` | Original RGBA input with unassociated alpha for all colors |

Each consumer registers the asset, drains actual decoded samples, paints two
pages, saves twice and imports those pages into a second builder in reversed
order. The source reader and stream close before the imported graph is saved.
The rewritten PDF is reopened and every page's structural text is extracted.
Images contribute no text; this lifecycle does not establish pixel fidelity.

```csharp
var image = await builder.AddTiffAsync(input, pageIndex: 0,
    new PdfAdvancedImageOptions { LeaveOpen = true }, token);
var info = await builder.DecodeImageAsync(image, samples,
    new PdfImageDecodeOptions { LeaveOpen = true, MaxOutputBytes = 65_536 }, token);
page.DrawImage(image, 40, 400, 256, 256, token);
await builder.SaveAsync(output, saveOptions, token);
```

This is the approved consumer surface; its presence is not compilation or
runtime evidence. Applications must choose finite builder, input, decode and
output limits. Options do not create independent lifetime budgets.

Raw downloads are `.bin`, `application/octet-stream`, without a header or row
padding. They contain top-to-bottom interleaved unsigned Gray or RGB samples,
optional unassociated alpha last. Precision1..8 uses one byte per sample;
precision9..16 uses two big-endian bytes, right-justified. Values are not stretched.
Palette TIFF expands to its exact RGB16 entries. Fax Gray1 is white1/black0.
Authored BlackIs1=true retains that parameter and uses image Decode[1,0] to
preserve fax polarity. PDF Decode/color management and page rendering remain
separate from asset sample decoding.
For source fax with EndOfBlock=true (the default), RTC/EOFB overrides the Rows
hint. Admission still validates actual decoded dimensions against finite image
Width/Height and requires the selected end marker. EndOfBlock=false retains its
Rows stopping rule. Native copying preserves the original parameter dictionary.

Baseline JPEG registration retains its earlier structural boundary; requesting
samples performs stronger entropy decoding. Progressive and other new selected
profiles require full codec admission before publication. TIFF is an input
container, decoded to ordinary PDF image planes; it is not a PDF stream filter.
Existing JPEG/fax compressed bytes are not recompressed merely because ordinary
plane compression is Flate. No platform decoder or native dependency is selected.

Fixed controls cover an out-of-range TIFF directory offset, legal unselected
associated-alpha TIFF, and a one-byte raw output cap. They catch only the expected
typed failure; unexpected success or errors surface. These are request-time
consumer examples, not previously executed checks. Expected refusal does not
turn the sample into an input-safety or conformance guarantee.

Fixtures and their original-generation notes are in
[`Fixtures/I33`](../../samples/OpenNetPdf.Samples.Web/Fixtures/I33/README.md).
Generation happens offline. No uploads, user paths, URIs, arbitrary codec bytes,
runtime fixtures, downloads or dependency installation occur in handlers.
Responses cap PDF buffers at1MiB and sample buffers at64KiB, with fixed image,
row, codec scratch, work, lifetime and storage ceilings, request cancellation,
deadlines, no-store and nosniff. These are logical limits, not calibrated CPU/RSS.

JBIG2 MMR is integrated with native encoded saving and copied-resource lifecycle.
Its input omits PDF-forbidden EOP/EOF/file-header markers. Optional globals have
independent owned bytes and a typed shared PDF stream; they are never painted or
treated as page content. Arithmetic/refinement, symbols/text and halftone Core
paths have their distinct fixed consumers and documentation. Their original
offline MQ/Huffman encoder and independent bitmap-design literals are described
in [`Fixtures/I33/Jbig2`](../../samples/OpenNetPdf.Samples.Web/Fixtures/I33/Jbig2/README.md).
These literals are deferred expectations, not previously observed decoder output.
The cross-codec journey is integrated as described below.
JP2 registration drains actual samples before publishing the native JPX resource;
save retains the original JP2 body, with embedded alpha represented by SMaskInData.
Complete-segment termination checks and normative final-packet truncation use
separate admission paths. Canonical Gray/RGB precision and alpha are reported by
the decoder, rather than inferred from optional PDF BitsPerComponent metadata.
Reversible decoding accounts32 bytes per coefficient for signed fixed-point scratch;
irreversible decoding uses8-byte coefficients. Valid large tiles can therefore
reach the configured scratch/row caps. The small fixtures do not measure general
memory use, establish lossy tolerances or prove truncated-packet interoperability.
Further TIFF color/compression variants, nonselected JPEG,
JBIG2 organizations and JPX profiles remain explicit product scope for later
contracts; these consumers do not establish universal codec support.

## Mixed resource and edit journey

`/images/codecs/journey` composes twelve fixed profiles: progressive JPEG,
mixed fax,16-bit LZW TIFF, tiled TIFF with an ordinary alpha mask, JBIG2 MMR,
arithmetic generic/refinement, retained-context symbol/text globals, skipped-cell
halftone and lossless/lossy/alpha JP2. Every asset is decoded to bounded canonical
samples. The report includes actual metadata and at most48 hexadecimal bytes
per asset; none is an independent sample oracle.

Shared image handles paint a transparency group, a tiling cell containing that
group and ordinary page content. Separate TIFF alpha and embedded JP2 alpha keep
their different native representations. Symbol/text resources retain real globals.
Two source pages are imported as three pages into a destination with pre-existing
font/image resources. The source reader and stream close before copied saving.

The destination applies opaque underlay/overlay text stamps after alpha-zero
source content, uses ScaleContent and BoxOnly on different imported pages, and
removes its destination-only page. A full rewrite is reopened; a typed incremental
rotation and information revision follows, then another reopen. Reports expose
structural text/geometry and revision observations, without claiming pixel fidelity,
signature validity, prefix equality or byte-level preservation has been checked.

Four existing narrow refusal consumers run on request: malformed TIFF offset,
unselected associated alpha, decoded-output quota and truncated JBIG2 MMR. Only
their exact expected errors are handled; unexpected outcomes propagate. These
request handlers have not been executed during implementation.

The journey uses fixed1MiB output slabs, a reused64KiB decode slab, at most16
registered images,64-pixel dimensions, finite object/group/pattern/codec caps,
64MiB accounted storage per owner and finite operation/lifetime work. A linked
180-second cancellation cap surrounds the recipe. Actual CPU/RSS behavior,
interoperability, invalid inputs, cleanup and lifetime correctness remain deferred.
