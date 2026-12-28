# Async structural JPEG registration and image PDF writing

Source-authored .NET10 API/examples; unbuilt, untested, unexecuted and unaccepted.
AddJpegAsync validates the existing baseline gray/RGB JPEG structure, including
its JFIF/Adobe/table/scan/restart policies. It does not decode coefficients or
pixels, perform OCR, sanitize metadata or provide a native-safety certificate.
PNG/alpha/ICC/EXIF/other codecs and payload/pixel extraction are separate work.

```csharp
await using var builder = PdfDocumentBuilder.Create();
await using var source = OpenFixedLicensedJpeg(); // Caller-provided readable stream.
var image = await builder.AddJpegAsync(source, new PdfJpegOptions {
    LeaveOpen = true, MaxInputBytes = 4096, MaxDimension = 64,
    MaxPixels = 4096, MaxMarkers = 1024
}, cancellationToken);
var page = builder.AddPage(new PdfPageSize(612, 792));
page.DrawImage(image, 40, 400, 128, 128, cancellationToken);
await using var destination = OpenEmptyDestination();
var report = await builder.SaveAsync(destination, new PdfSaveOptions {
    LeaveOpen = true, MaxOutputBytes = 262144,
    ContentCompression = PdfContentCompression.Flate
}, cancellationToken);
// Destination/source remain caller-owned; builder owns independent JPEG bytes.
```

Null/options/overlap errors are synchronous at AddJpegAsync entry. Disposed,
readability, cancellation/deadline, reads and format failures belong to its Task.
It reads the current source position through EOF using <=1024-byte awaited
reads; at MaxInputBytes a single-byte probe distinguishes EOF from excess.
No seek/Length, blocking fallback or caller-buffer retention. LeaveOpenfalse
attempts source DisposeAsync once after acquisition; disposal failure prevents
registration publication. Cleanup preserves primary errors; failed registration
does not consume first-use IDs or add images/page uses. Distinct registrations
remain distinct; unused registrations retain owned bytes and count against limits.

Image-bearing SaveAsync handles mixed blank/vector/text/image pages, any accepted
used fonts/images, Info, repeats and None/Flate page content. First-use dense
resource IDs and exact page memberships decide emitted font/Image objects.
Unused registrations emit no dictionary. JPEG bytes remain DCTDecode in either
mode; only PAGE content is compressed. All stream/resource count passes precede
first output. Fonts occupy six objects each; Image one. Output is streamed in
<=256-character text and <=1024-byte raw chunks; no whole-PDF spool. The global
MaxOutputBytes limit applies cumulatively to each emitted fragment, including
framing/xref/trailer, rather than requiring a whole-PDF count before first output.
Failed writes may alter destination; no rollback/atomic-file promise. Cleanup
failure on an otherwise completed save is reflected by report.CleanupFailed.

Repeat saves repeat reached raw-content lifetime debits. None success adds
sum(U)+2sum(F)+2sum(J); Flate adds2sum(U)+2sum(F)+2sum(J), with existing stream
domains and reached failure prefixes. Logical storage/work caps are not measured
CLR/process-memory promises. R1 Flate uses the [managed portable codec](codec-hosts.md)
without an exact-runtime or OS/architecture gate. Actual authorized async test
results and remaining race/coverage limits are recorded in the ledger.

The shared PDF014/PDF070 page supplies eight fixed None/Flate actions (gray/RGB,
same/cross-page reuse and four-page two-font/two-image/unused-registration/Info
mix), detached repeat-save/text inspection and three expected-only typed422
limits. Fixed licensed inputs, RequestAborted, no-store/nosniff, bounded slabs and
awaited source/destination/builder cleanup are explicit.
The registration controls require PDF-080/AddJpegAsync with MaxInputBytes or
MaxPixels; the output control requires PDF-003/SaveAsync/MaxOutputBytes, the
existing writer capacity diagnostic. Unrelated errors propagate.
See JpegAsyncSample.cs
and Fixtures/I14/async-writer-recipes.json. No handler was launched/captured;
these are source recipes, not observed output, parity or pixels. Original writer
503 readiness/offline/native/pixel gates remain separate. Full I14/I21 and the
whole-library sequence remain active, with execution evidence still required.
