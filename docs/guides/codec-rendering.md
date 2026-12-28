# Native image codec rendering

I48-02A, I48-02B and I48-02C are **implemented — verification deferred**. Use the existing
`PdfRasterizer.Render` or `RenderAsync`; CCITT and JBIG2 use Core's existing
selected I33 row decoders. Graphics receives canonical native planes, preserving
precision, Decode, stencils, color keys and explicit/soft mask roles. Unsupported
I33 variants remain explicit; no new decoder/backend or broader codec claim is
introduced by connecting the renderer.

CCITT's decoder emits visual grayscale independently of BlackIs1. The render
adapter restores native sample polarity exactly once before existing Decode and
stencil/color-key handling. JBIG2 already emits unpacked grayscale samples.
Paired globals use the existing bounded sync/async acquisition, stay alive through
decoder Complete/Dispose, and are cleared/refunded on success and failure.
Payload and globals share applicable encoded caps; actual decoded planes, work,
row/record/depth/scratch and source/render storage limits remain aggregate.

The same Web sample at `/render/codecs` has59 fixed journeys:36 native-image
registration journeys and23 original inline-image journeys. Seventeen cover: Group3 one-dimensional,
mixed Group3 and Group4 fax with polarity variants, JBIG2 MMR, generic arithmetic
templates0–3, refinement templates0–1, arithmetic/Huffman/retained-context text,
and halftone grid/skip. Text journeys keep their existing paired globals. These
are delivered I33 profiles, not exhaustive general JBIG2 claims. The existing
writer pairs BlackIs1=true with Decode[1 0]; flagged journeys expose that combined
source contract rather than pretending the two controls are independent.

Source construction registers the existing fixed embedded assets, draws one native
image twice on a200×160-point fontless page and saves once. It does not invoke
DecodeImage or reimport pages. TIFF registration performs its existing bounded native normalization; other selected compressed payloads are retained. Async construction selects public
async registration/save; the existing embedded-memory helper disposes its asset
streams synchronously. Actual PDF acquisition is separate: a37-byte nonseekable
stream rejects synchronous I/O/disposal in async mode and uses an explicit bounded
matching scratch lease. Source and document close before detached owned row access;
response writes complete before result disposal. Shared HTTP429 admission has no
waiting queue. Nothing accepts uploads, host paths or arbitrary network sources.

Fixed runs use36 DPI/100×80 pixels,16MiB render decoded bytes,64MiB accounted
storage and100M work, with finite source/codec/output/deadline limits. These are
configured bounds, not measured memory or timing. Four controls acquire a valid
source outside the narrow render catch, then select exact decoded/resource/work
caps or pre-cancellation. Ten additional controls catch exact inline source-admission
failures at Open/OpenAsync, with native source construction outside the catch.
There are14 controls in total. Unrelated errors propagate.

No source construction, decoder/render operation, request, comparison, automated
check or benchmark has run. Eventual verification includes independent fax/JBIG2
native pixels/polarity/Decode/globals, masks/stencils/transforms, async/ownership,
source-close/limits/cancellation/cleanup and CPU/peak-memory. Layers and
appearances remain separate selected tickets. This delivery is not
release acceptance.

Nineteen further journeys cover progressive JPEG Gray/RGB; reversible JP2
Gray/RGB/Gray16, irreversible RGB and unassociated alpha; and TIFF strips/tiles,
palette, rotated planar RGB16, alpha, LZW predictor, fax and multipage selections.
TIFF registration normalizes to native PDF images; no TIFFDecode filter is added.
JPX acquires its existing terminal decoder before common image properties, uses
actual Gray/RGB precision (8/16 bits), permits omitted ColorSpace/BitsPerComponent
under the selected container profile and ignores nonstencil Decode as required.
A bounded interleaved row is split into owned color and intrinsic Gray alpha for
SMaskInData=1; SMaskInData=0 discards alpha while charging all decoded production.
Intrinsic alpha supersedes ignored Mask/current graphics-state masks. Explicit
SMask together with SMaskInData=1 is malformed under the selected PDF 1.7 contract.
A JPX soft-mask image with its own intrinsic alpha refuses with PDF-040
I48-nested-image-soft-mask. Associated alpha (SMaskInData=2) and all other existing
I33 codec subprofile holds remain. Transport rows, payloads and planes retain
aggregate source/render budgets and cleanup ownership. Independent progressive/
JPX precision, Decode, alpha precedence, TIFF-normalized pixels, quotas, async,
cleanup and memory verification are deferred too.

## Inline images

The23 inline journeys write two BI/ID/EI invocations directly on the same fixed
fontless page. They cover Gray/RGB,2-bit packed and16-bit samples, Indexed,
stencils, nonidentity Decode, lexical named colors, full/abbreviated/ignored
dictionary entries, raw bytes resembling EI, ASCIIHex/ASCII85/RunLength/Flate/LZW,
existing licensed JPEG, and original8×2 one-dimensional/mixed/Group4 fax resources.
No source image is decoded and rewritten as another fixture format.

`inline-crlf` treats ID CRLF as one EOL separator. `inline-leading-lf` places
SPACE after ID and LF as the first gray sample byte. Other binary whitespace
is not skipped. ASCII-armored paths retain their lexical exception. Type,
Subtype, Length and other unknown inline entries are bounded, parsed and ignored
under the selected PDF1.7 contract; they cannot override the actual data boundary.

Core consumes exact packed extents or actual filter/codec end states through its
existing bounded cursors, filters, predictors and row decoders. It does not scan
for an EI substring. Fax considers the finite admitted Rows/RTC/EOFB end states
and validates exact separator/EI/token grammar. Equal EI endpoints use the shortest
valid codec extent; distinct valid endpoints explicitly refuse with PDF040
`I48-inline-boundary-ambiguity`. Filter framing consumes actual bounded work and
decoded-content allowances. Source bytes were already decrypted as content and
are not decrypted again. Async acquisition uses the existing awaited byte path;
owned planes have the same cleanup and source-close contract as other images.

Inline resources share persistent `MaxImageResources` accounting with ordinary
images, keyed by actual stream identity and source-local decoded byte position.
Applicable image, row, filter-chain, content, decoded, work, lifetime, storage,
cancellation and deadline limits remain aggregate. No new public parser or codec
is introduced. JBIG2Decode and JPXDecode are forbidden inline; TIFF continues to
be normalized authoring input rather than a native PDF filter. Other existing
I33 profile holds remain unchanged.

The ten source controls are `inline-malformed-raw`, `inline-truncated-raw`,
`inline-missing-ei`, `inline-undelimited-ei`, `inline-invalid-id-separator`,
`inline-alias-type`, `inline-missing-eod`, `inline-forbidden-jpx`,
`inline-forbidden-jbig2` and `inline-unknown-filter`. The first nine expect
MalformedInput/PDF001; the last expects UnsupportedFeature/PDF040 with
`I48-inline-filter`. Operation, feature, code and reason are narrowly matched;
provider, I/O, cancellation and unrelated library failures propagate. These
consumers and all59 source journeys remain unexecuted.
