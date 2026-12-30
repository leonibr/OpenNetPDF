# Milestone 3 · Prove a reusable streaming workflow

Start from the merged milestone 2 branch. The milestone delivers a reproducible
HTTP sample using the public OpenNetPDF packages, a measured comparison with
buffered implementations, and a decision on whether a public forward writer
would solve a demonstrated limitation.

## Workloads

| Workload | Buffered control | Candidate and acceptance evidence |
| --- | --- | --- |
| Serve an existing PDF | Materialize the same SQLite BLOB before writing the response. Use a fixed synthetic input and count all server-side buffers. | Stream from the BLOB in bounded chunks. Check filename, `application/pdf`, byte length, SHA-256, applicable range behavior, and disposal when the client disconnects. |
| Generate from one large field | Read the same synthetic field, generate the same report, and send its completed PDF. | Use the public reader, builder, or Layout APIs as appropriate to the report. Keep input reads and output transport bounded. Compare a staged file with direct output where the save contract and response behavior permit it. |
| Generate from ordered rows | Buffer the same ordered row data and generate the same report. | Read one row at a time. Verify all text and row order, headers, numbered footers, page breaks, and cleanup before and after response output begins. |

Use the existing [SQLite browser download harness](../tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload/README.md)
for the transport baseline. Use the [report generation harness](../tests/integration/DatabaseReports/README.md)
to recover reproducible workloads and verification assertions. Its forward
writer is an experimental reference for the API decision.

## Execution and release acceptance

1. Re-run the existing harnesses on synthetic fixtures. Keep the delivery
   and generation results in separate reports. Capture the fixture identity,
   host and runtime settings, package versions, and commands.
2. Build the package-only sample using public APIs. Use one pinned version
   of Core or Layout with an isolated restore. Keep database and HTTP
   dependencies in the sample. Exercise both input shapes and propagate
   request cancellation to available async operations.
3. Run paired measurements on the same source, report, host, and concurrency.
   Report time to first response body byte, total transfer time, managed
   allocations, and peak process RSS growth. Measure browser time separately
   and specify whether startup, verification, and file writes are included.
   Derive numeric performance targets from repeatable baselines.
4. Verify generated PDFs with an independent reader. Use controlled
   failures and client disconnects to check when the endpoint can return an
   error, when it must abort, and whether streams, database handles, and
   temporary files are released. Record the exact scope of the evidence.
5. Decide on a forward writer after comparing the public-API sample with the
   experimental path. Document remaining memory growth, time to first byte,
   and format constraints. A new public API needs a demonstrated requirement
   and separate review of its behavior on failure, cancellation, and disposal.

Keep sample outputs and measurement data under ignored `artifacts/`.

## Kickoff evidence

The 500 MB delivery harness passed three browser downloads with the expected
filename, media type, size, and SHA-256. Its range and paused-client checks
also passed. The three transfers had a median elapsed time of 2.42 seconds
and median managed allocation of about 416 KB. Server RSS grew by about
6.86 MB on the first transfer. These are loopback observations for the
existing bounded transport path.

A single generation smoke run verified all four 1,000-page PDFs from the
buffered and experimental forward paths, with one large field and with 500
ordered rows. PdfPig checked page count, headers, footers, and ordered text.
Use these runs to establish the work needed for the public-package sample.
Form the release comparison from repeated matched runs of that sample.

## Package-only sample

The [SQLite reports sample](../samples/OpenNetPdf.Samples.SqliteReports/README.md)
opens the synthetic fixture incrementally and uses the archived Core package
to generate both 1,000-page reports into temporary storage. Both public
routes returned byte-identical PDFs and matched the buffered fixture's
verified output. The HTTP check confirmed the response headers, document
contents, and deletion of the staged file after a client disconnect.
The [milestone results](milestone-3-results.md) record the matched
comparisons, retained sample defaults, and forward-writer decision.

## Closeout

Milestone 3 is complete. Astra reviewed the source and local evidence,
followed by Fable's review of the results and release criteria. The revised
[results](milestone-3-results.md) record the numeric acceptance checks,
separate HTTP and browser timings, the ordered-row latency tradeoff and the
archived forward-writer comparison. The sample defaults to staging and the
forward writer remains experimental pending a matched scaling study and a
consumer requirement.
