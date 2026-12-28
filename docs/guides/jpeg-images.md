# Fixed JPEG image-to-PDF workflows

Implementation state: **implemented — verification deferred**. The shared sample
at `/features/PDF-010#jpeg-registration` uses fixed licensed gray/RGB assets; its
current authorized build/public-API test results are in the R1 ledger.

```csharp
using var source = File.OpenRead("permitted-baseline-image.jpg");
using var builder = PdfDocumentBuilder.Create();
var image = builder.AddJpeg(source, new PdfJpegOptions
{
    LeaveOpen = true,
    MaxInputBytes = 65_536,
    MaxDimension = 64,
    MaxPixels = 4096,
    MaxMarkers = 1024
}, cancellationToken);
builder.AddPage(new PdfPageSize(612, 792))
    .DrawImage(image, 40m, 400m, 256m, 256m, cancellationToken);
using var output = new MemoryStream(new byte[262_144], writable: true);
output.SetLength(0);
builder.Save(output, new PdfSaveOptions
{
    LeaveOpen = true,
    MaxOutputBytes = 262_144
}, cancellationToken);
byte[] detachedPdf = output.ToArray();
```

The caller chooses and owns the source/destination. Successful registration owns
its encoded data; image handles belong to that builder. Reuse the same handle in
multiple `DrawImage` calls instead of registering the same source repeatedly.
The output slab and detached byte copy coexist; this is not a zero-copy promise.

The sample's GrayDownload/RgbDownload produce one page; ReuseDownload registers
one image and places it four times over two pages. Describe uses public dimensions
and detached reader geometry/text results. Images contribute no Unicode or OCR.
PixelLimit uses the same 64×64 RGB source with MaxPixels=4095, handling only its
specific AddJpeg/PDF-080/MaxPixels refusal as 422.

Each `DrawImage` placement admits four content commands. The fixed two-placement
page therefore selects an eight-command builder cap; the library default is unchanged.

The selected baseline grayscale/RGB profile accepts both JFIF 1.1 and 1.2
markers and checks the APP0 fields and baseline image profile.
Progressive/unsupported color profiles, EXIF/ICC, uploads, remote input and native
pixel rendering are outside these examples. No entropy sanitization, universal
JPEG safety, accepted output compatibility or performance benefit is claimed.
Remaining verification includes exhaustive security/fault behavior, payload
equivalence, independent PDF rendering and performance measurements. Passing
fixed HTTP recipes does not establish those broader claims.
