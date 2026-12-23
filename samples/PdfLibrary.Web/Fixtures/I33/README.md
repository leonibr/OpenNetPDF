# Original I33 codec fixtures

These fixtures are authored for Ashley Marques's PDF library sample. They contain
original literal pixels and hand-worked codec streams, without third-party images
or specification text. This note does not choose the library distribution license.

`generate.py` constructs TIFF6 headers/IFDs and literal raw, PackBits and small
9-bit LZW streams offline. Fax rows are eight white pixels followed by eight
black pixels. T.4 white8=`10011`, white0=`00110101`, black8=`000101`;
Group4 uses vertical0 followed by horizontal white0/black8. TIFF MH aligns each
row separately. T.4 adds EOL and dimension tags; T.6 adds EOFB.

TIFF recipes include Gray2 separate strips; big-endian RGB16 separate planes with
orientation6; padded RGBA8 tiles; palette4 PackBits with exact 16-bit entries;
Gray8/16 horizontal LZW prediction; and MH/T.4/T.6. Gray2 values are 0,1,2,3 then
3,2,1,0. Gray8 prediction reconstructs 10,20,30,40 then 50,60,70,80. Gray16
reconstructs 1000,2000,3000 then 5000,6000,7000. Palette red=i×4369,
green=65535−red, blue=0. These literals are design inputs, not executed assertions.
`fax-pages.tif` combines the three original fax encodings into a relocated,
word-aligned main directory chain for explicit pageIndex0/1/2 consumers.

Progressive JPEGs contain original 16×16 Gray/RGB ramps encoded offline with
Pillow at quality95, no chroma subsampling. Pillow is an authoring tool only;
the sample and library use their managed decoder. No independent lossy oracle,
fixture execution, rendering or performance evidence is claimed.

JP2 files contain original16×16 Gray8/16, RGB and RGBA ramps, encoded offline
with Pillow's existing JPEG2000 encoder. They select three resolutions,4×4 code
blocks,8×8 precincts and LRCP progression. RGB lossless uses reversible color
transform; RGB lossy uses irreversible coding at rate8. RGBA declares one
unassociated alpha channel for all three colors. The encoder is an offline
fixture authoring tool, never a Core dependency or runtime decoder fallback.

`create-gray-alpha-jpx-fixture.py` independently authors
`jp2-gray-alpha-lossless.jp2` from a fixed Pillow `LA` image, without reading or
relabeling another fixture. Its 16x16 literal source uses Gray=`x*16+y` and
alpha=`255-(x*8+y*4)` for `x,y` in `[0,15]`. The intended encoder input has one
8-bit grayscale channel and one 8-bit unassociated opacity channel; lossless
JPEG2000 coding uses three resolutions, 4x4 code blocks, 8x8 precincts and LRCP
progression. Pillow is only an offline fixture-authoring dependency; the library
uses neither Pillow nor a native/command-line codec at runtime. The repository
does not run this script during Web requests. No independent decoder, pixel
comparison, rendering, or codec verification is claimed here.

The embedded JBIG2 MMR fixture follows T88 section7.2/7.4's page information and
immediate lossless generic region headers, with an8×2 page and no referenced
segments. PDF32000-1 section7.4.7 forbids end-of-page/end-of-file segments inside
the PDF stream; neither is emitted. The truncated companion omits one actual
region payload byte. These inputs are authored from primary grammar, not derived
from the decoder or used as an executed oracle.

No generation runs during HTTP requests. No workflow hashes are maintained.
