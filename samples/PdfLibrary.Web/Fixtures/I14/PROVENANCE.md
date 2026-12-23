# Fixed structural JPEG reader PDF assets

These are deterministic sample inputs, not library output, a test execution,
rendered PDF previews, pixel proof, or successful HTTP observations. No library,
JPEG decoder, PDF renderer, build, test or endpoint was executed to author them.
`author-fixtures.py` copies bytes and authors literal PDF framing/xref only.

Gray/RGB payloads are unchanged existing CC0 derivatives. Source notices and exact
upstream derivation: ../../wwwroot/fixtures/i14/PROVENANCE.md and CC0-1.0.txt,
upstream-README.md and upstream-THIRD_PARTY.md there. No new JPEG encoding.
Mixed text copies existing I12 TrueType font/width/CMap objects verbatim from
`tests/fixtures/I12/simple-truetype-basic.pdf`; font license is
`tests/fixtures/I12/OFL.txt` and Web `/fonts/abeezee-OFL.txt` (SIL OFL).
PDF envelope/content additions are authored by Ashley Marques project preparation.

One Letter page per fixture. gray/rgb each invoke one Image; repeated invokes
one RGB resource twice; form invokes an RGB Image inside a Form with omitted
Resources (root-page fallback). mixed-filtered uses ASCIIHex on both page and
Form, with H A! before and after the RGB Image. Literal expected declared text
is empty for the first four and H A!H A! for mixed; these are authored semantic
expectations, not observed outputs or independent runtime verification.
Every image is 64 by 64, 8-bit, DeviceGray or DeviceRGB, single DCTDecode.
No image OCR/glyphs, pixel decode, native backend or writer activation.

## Exact artifact identities

The separate async writer recipe asset `async-writer-recipes.json` and
`../../JpegAsyncSample.cs` reuse these existing CC0 JPEG inputs and the unchanged
Web ABeeZee SIL-OFL font (`/fonts/abeezee-OFL.txt`). No new image/font encoding,
download, derivative raster or generated writer-output PDF is claimed here.
The new writer actions are source-authored and unexecuted; their output identities
can only be collected when execution is permitted. Existing reader PDF asset
hashes below continue to identify the same input bytes.

| Artifact | Bytes | SHA256 |
| --- | ---: | --- |
| samples/PdfLibrary.Web/Fixtures/I14/gray.pdf | 2258 | B8BA998F78E8E0F447D57675772DEA9500749F557170DD91D794606FBA5E0EA9 |
| samples/PdfLibrary.Web/Fixtures/I14/rgb.pdf | 4268 | 7DBF947A8FF8B95BC447337AD934BD92C25F46299F82F914CDA0E716A7DA6E2D |
| samples/PdfLibrary.Web/Fixtures/I14/repeated.pdf | 4301 | F96869132C061299C9DDA3F9E1E5A14C29A9D6113BC3469490BEC973206384D1 |
| samples/PdfLibrary.Web/Fixtures/I14/form.pdf | 4404 | 405CD5D05EC9A3D7BC7F3DF77FC5CDBFFDDD404A3FE59BE51EF9337A07389B12 |
| samples/PdfLibrary.Web/Fixtures/I14/mixed-filtered.pdf | 52118 | 14CCF5DE60D14045065DCBDC8CAD011B385C4EF6E12CA782F8C9787BA989B84E |
| samples/PdfLibrary.Web/Fixtures/I14/author-fixtures.py | 3946 | 4451FA6AF0DF220D46412C1CD5481432D1717B1CC9587428B4417E240B43EB4B |
| samples/PdfLibrary.Web/wwwroot/fixtures/i14/gray-candidate-64x64-jfif102.jpg | 1573 | A303E058C401CC332EF9F726F170F9EE913A1F78B6A5B10D1E72AE47F4202BF5 |
| samples/PdfLibrary.Web/wwwroot/fixtures/i14/rgb-candidate-64x64-jfif102.jpg | 3584 | 02D6413FE1377E4E9EE609F08742AB3E91BB67D750D43E0D1B6A58407641F41C |
| tests/fixtures/I12/simple-truetype-basic.pdf | 47926 | 5634DED45DD28F00B2B25F8F08A9DBA45143AD3F4C199395DCBF63E07E7B2A75 |
| tests/fixtures/I12/OFL.txt | 4516 | F0376D04EB58FB19E9F1690A99A1EB37380AD0246F7D503F2ABD8E8A74ED12BE |
