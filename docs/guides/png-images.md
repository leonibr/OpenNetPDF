# PNG images and alpha

Seat: Implementer. I15-IMPLEMENT-01 is implemented; verification is deferred.
The shared web sample is `/features/PDF-014/png`. Source authorship does not prove
decoding, PDF compatibility, rendering, resource use or performance.

```csharp
using var builder = PdfDocumentBuilder.Create();
using var source = File.OpenRead("card.png");
var image = builder.AddPng(source, new PdfPngOptions
{
    LeaveOpen = true,
    MaxInputBytes = 65_536,
    MaxDimension = 64,
    MaxPixels = 4_096,
    MaxChunks = 64,
    MaxDecodedBytes = 16_384,
    MaxInflatedBytes = 32_768
}, cancellationToken);

builder.AddPage(new PdfPageSize(612, 792))
    .DrawImage(image, 40, 400, 256, 128, cancellationToken);
using var output = new MemoryStream(new byte[262_144], writable: true);
output.SetLength(0);
builder.Save(output, new PdfSaveOptions
{
    LeaveOpen = true,
    MaxOutputBytes = 262_144,
    ImageCompression = PdfContentCompression.Flate,
    ContentCompression = PdfContentCompression.None
}, cancellationToken);
// Consume the output before disposal, or detach a separately bounded response.
```

`AddPngAsync` and `SaveAsync` provide the corresponding awaited source/output
operations. Dispose asynchronous owners with `await using`. Registration owns its
normalized color and optional straight-alpha planes; the source remains caller
owned when `LeaveOpen` is true. Image handles belong to their builder. Reuse a
handle for repeated placements. Builder disposal releases retained planes.

The selected profile is 8-bit, noninterlaced gray, RGB, indexed, gray-alpha and
RGBA, including the approved gray/RGB/indexed tRNS cases and five row filters.
Color samples beneath zero alpha are preserved. PNG alpha becomes a PDF soft mask;
this does not provide arbitrary blend modes, gradients, patterns or color management.
Other bit depths, Adam7, ICC, APNG and unsupported metadata are refused.
R1 uses the [managed portable codec](codec-hosts.md), with no library-imposed
OS, architecture, RID or exact-runtime-patch gate on .NET 10. The ledger records
actual execution coverage; other platforms are not implicitly test results.
`ImageCompression` chooses raw or Flate PNG planes independently of page content;
JPEG resources retain their separate DCT pass-through contract.

The sample uses original fixed 4×2 CC0 cards. Its presets cover each color model,
transparency keys, an empty indexed tRNS, mixed filters, split/empty IDAT, repeated
placements and a mixed JPEG/PNG/font page. Sync `Download`/`Describe` and async
`Save`/`Inspect` accept `preset` and `plane=raw|flate`. Async inspection omits
geometry because the current public API has no asynchronous geometry operation.
Descriptions distinguish public reader/handle facts from declared recipe counts.
Images produce no extracted text or OCR.

BadCrc, PixelLimit, DecodedLimit, InflatedLimit and OutputLimit, and their Async
variants, map only their exact planned typed failures to HTTP 422. Cancellation,
unexpected diagnostics and unrelated failures propagate. Responses use fixed
filenames, no-store and nosniff. No uploaded files, remote fetches or native preview
are involved. Sources, decoded work, retained images, page/operator inventories
and output have finite bounds. Output uses a fixed 262,144-byte slab; detaching a
response can overlap it with another slab of the same maximum size.

The R1 ledger records current builds and selected public tests.
Remaining work includes exhaustive decoder/filter/transparency branches,
CRC/Adler/framing and malformed inputs, quotas, ownership/cancellation/cleanup,
sync/async Save and reader mask compatibility, HTTP behavior, rendering,
interoperability and representative CPU/allocation/peak-memory measurements.
These broader results are not supplied by the selected test cases.
