# Milestone 3 · Streaming research results

Astra led the package-only generation trials. Delivery and generation measure
separate loopback workloads. They ran on Ubuntu 26.04.1 LTS (Linux
7.0.0-48-generic) with .NET runtime 10.0.14 and SDK 10.0.401, using workstation
GC. The runs overlapped on disjoint CPU sets on a shared host.

## Existing PDF delivery

The 500,000,000-byte fixture was already complete in SQLite. Its SHA-256
was `db5074cc61bc8a9d060843f75c690c76da0a5237d2c0573aca5db79c681a3c8d`.
The trial used Chromium 161.0.8219.4, CPUs 7–10, `DOTNET_PROCESSOR_COUNT=2`,
a 64 KiB SQLite cache and 64 KiB reads. Each setting ran twice in fresh
workers, in forward then reverse order, with three browser downloads and a
separate HTTP probe per worker. The HTTP client read and hashed the full body
without saving it to disk. Timing excludes worker startup and independent
verification. The [delivery harness](../tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload/README.md#compare-with-a-full-buffer-control)
documents the commands.

Each column reports a median. HTTP timings and first-download RSS use two
observations per mode. Browser download time and server managed allocation
use six. RSS growth is peak sampled RSS minus the idle sample before the
first download. MB denotes 1,000,000 bytes.

| Trial | First HTTP body byte, ms | HTTP total, ms | Browser download, ms | Managed allocation, MB | First-download RSS increase, MB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Whole PDF in a managed array | 351.3 | 3,394 | 3,018 | 506.66 | 512.80 |
| SQLite stream through framework file result | 6.9 | 3,423 | 2,514 | 7.68 | 13.94 |
| Direct BLOB reads through framework file result | 6.5 | 2,926 | 2,479 | 6.71 | 13.39 |
| Direct BLOB reads and 512 KiB flush batches | 13.3 | 3,903 | 2,486 | 0.48 | 7.35 |

All 24 browser downloads matched the original size and SHA-256. The harness
also checked content type, attachment name, range and conditional responses,
and request release after a paused client disconnected in each of the eight
workers. All six positive-control downloads allocated at least the fixture
size. All 18 streamed downloads passed the harness thresholds of less than
128 MiB each for allocation and sampled RSS growth (observed maxima of
7.46 MiB and 13.70 MiB). The streamed workers' process high-water RSS during
those downloads stayed below the 500,000,000-byte fixture size (maximum
110,424,064 bytes).

**Retain direct reads with bounded flush batches for lower memory use.**
Streamed browser totals had medians within 35 ms of one another. Against
unbatched direct reads, 512 KiB batching took 13.3 vs 6.5 ms to deliver
the first HTTP body byte and 3,903 vs 2,926 ms to complete the HTTP probe.
Two HTTP probes per setting give limited evidence about transfer time.

## Report generation with the public package

Each route generated the same 1,000 pages and 14,067,801 PDF bytes from
a large SQLite field or 500 ordered rows. All modes retain authored pages
in the public builder before `SaveAsync`. Three fresh workers per condition
ran on CPUs 20–23 with `DOTNET_PROCESSOR_COUNT=4`, rotating mode order and
using one loopback connection per worker. Timings include receiving, hashing
and saving the response on the client and exclude worker startup and
independent verification. The [sample](../samples/OpenNetPdf.Samples.SqliteReports/README.md#compare-input-buffering-and-output-destinations)
documents the package and commands.

The table reports medians. Timing ranges are minimum to maximum over three
runs. MiB denotes 1,048,576 bytes.

| Input | Mode | First body byte, ms (range) | Download, ms (range) | Managed allocation, MiB | Peak RSS growth, MiB |
| --- | --- | ---: | ---: | ---: | ---: |
| Single | Buffered | 1,736 (1,700–2,832) | 1,808 (1,774–2,941) | 59.83 | 82.45 |
| Single | Staged | 1,743 (1,704–2,251) | 1,816 (1,780–2,325) | 56.74 | 75.79 |
| Single | Direct | 1,099 (1,094–1,218) | 2,120 (2,042–2,300) | 56.08 | 78.49 |
| Rows | Buffered | 1,776 (1,753–2,160) | 1,848 (1,835–2,234) | 60.00 | 80.26 |
| Rows | Staged | 1,999 (1,868–2,165) | 2,096 (1,941–2,276) | 56.83 | 76.50 |
| Rows | Direct | 1,465 (1,309–1,834) | 2,408 (2,211–2,725) | 56.21 | 78.88 |

The generation closeout used the research baseline to set a target of at
least 3 MiB lower median managed allocation and 3 MiB lower median peak RSS
growth for incremental input with staged output, in each shape. These
targets were derived during research. Staging passed both comparisons.

| Reduction vs buffered | Target per shape | Single | Rows |
| --- | ---: | ---: | ---: |
| Managed allocation | ≥3 MiB | 3.09 MiB | 3.18 MiB |
| Peak RSS growth | ≥3 MiB | 6.66 MiB | 3.76 MiB |

The allocation saving is about 5% per shape. The RSS statistic is indicative.
It subtracts idle `VmRSS` from lifetime `VmHWM`, which includes startup and JIT.
Direct output had 2.70 MiB and 2.38 MiB more median RSS growth than staging
despite allocating slightly less. For ordered rows, staging raised median
time to first body byte by about 13% and total time by about 13% versus
buffering. The latency ranges overlap and three runs per mode give limited
precision. Direct output began earlier and finished later than staging for
both input shapes in the matched series.

All 18 downloads matched the independently verified buffered PDF SHA-256
`1a25ae60a9ce1bb9d5b90bd5b2a58d1e8998c1968ab82f43ddcf0f7c4c3860b3`.
PdfPig checked both input shapes for page count, headers, footers and ordered
text. A separate locked restore and Release build with warnings as errors
rechecked both public routes and staged file deletion after a disconnect.
A separate Chromium check downloaded both routes as `inventory.pdf` with
the expected media type, size, SHA-256 and verified contents. The staging
directory was empty after each download.

**Retain staging as the sample default when callers need a completed PDF
before delivery.** Staging returned an empty HTTP 500 under a forced 8 MiB
output limit. Direct output started an HTTP 200 and aborted the partial
transfer at the same limit. All six disconnect probes observed cancellation
and verified release of SQLite handles and staged files before worker exit.
The input probes detected an open database descriptor before disconnecting.
This fixture exercises one connection and one page count.

## Forward writer decision

The archived [experimental forward path](../tests/integration/DatabaseReports/README.md#experimental-streaming-path)
emitted its first page after consuming 8,192 bytes for the single field or
6,480 bytes for ordered rows, out of 3,240,000 input bytes. The public builder
finishes reading input before saving. The following medians show the
observed request footprint and timings at 1,000 pages. Each row has three
observations.

| Path | Input | Start signal | Start, ms | Total, ms | Managed bytes | RSS growth, MiB |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Public staged | Single | First HTTP body byte | 1,743 | 1,816 | 59,492,120 | 75.79 |
| Public staged | Rows | First HTTP body byte | 1,999 | 2,096 | 59,588,544 | 76.50 |
| Experimental forward | Single | Chromium download event | 85 | 259 | 70,016 | 1.71 |
| Experimental forward | Rows | Chromium download event | 92 | 278 | 70,056 | 2.50 |

The forward experiment used a separate build, prepared its static catalog
and font before the timed request, and produced a 14,068,805-byte PDF with
a fixed one-line paragraph layout. Its total covers a Chromium download and
its RSS is sampled above idle. The public sample uses the pinned package,
a Python client and process high-water RSS. The two series establish input
and output overlap and a smaller observed request footprint for the forward
experiment on this fixture. They cannot quantify a speedup or how memory
grows with page count.

**Keep the forward writer experimental.** A public API decision needs a
matched study across page counts, defined layout and resource profiles, and
a consumer workflow that can discard an incomplete transfer. Verify that
workflow's cancellation and failure behavior before promoting the writer.

## Evidence retained

- Existing PDF delivery reports and cancellation logs are in
  `artifacts/milestone-3/delivery-research/`.
- The generation comparison and fault probes are in
  `artifacts/milestone-3/package-sample/matched-2/`. The independent package
  restore, HTTP route check and Chromium downloads are in `artifacts/milestone-3/closeout-review/`.
- The archived forward observations are in `artifacts/database/stream.jsonl`.
