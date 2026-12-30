# Milestone 3 · Streaming research results

Astra led the package-only generation trials. The experiments held each
fixture and output contract fixed, changed one part of the path at a time,
and checked document identity and cancellation before retaining a setting.
Both the delivery and generation tests used Linux loopback and the
repository's .NET 10.0.14 runtime. They measure separate workloads.

## Existing PDF delivery

The 500,000,000-byte fixture was already complete in SQLite. Each setting ran
twice, once in forward order and once in reverse order. Each fresh server
served three Chromium downloads plus a separate HTTP first-byte probe.
SQLite pager size, GC mode, and CPU affinity were fixed. First-download RSS
uses the first transfer from each fresh server. The method and commands
are in the [delivery harness](../tests/integration/OpenNetPdf.Tests.SqliteBrowserDownload/README.md#compare-with-a-full-buffer-control).

| Trial | First HTTP body byte, ms | Browser download, ms | Managed allocation, MB | First-download RSS increase, MB |
| --- | ---: | ---: | ---: | ---: |
| Whole PDF in a managed array | 351.3 | 3,018 | 506.66 | 512.80 |
| SQLite stream through framework file result | 6.9 | 2,514 | 7.68 | 13.94 |
| Direct BLOB reads through framework file result | 6.5 | 2,479 | 6.71 | 13.39 |
| Direct BLOB reads and 512 KiB flush batches | 13.3 | 2,486 | 0.48 | 7.35 |

All 24 browser downloads matched the original size and SHA-256. The checks
covered content type, attachment name, range responses, conditional responses,
and releasing the request after a paused client disconnected.

**Retain direct reads with bounded flush batches.** Removing the full-file
buffer accounted for most of the memory gain. Direct reads and flush batching
reduced allocation further. Full transfer times for the streamed variants
were close on this workload. The 6.5–13.3 ms first-byte medians for the streamed variants are based on
two probes per setting.

## Report generation with the public package

Each route generated the same 1,000 pages and 14,067,801 PDF bytes from
a large SQLite field or 500 ordered rows. The experiment compared buffered
input and staged output, then incremental input and staged output, then
incremental input and a direct `SaveAsync` to the response. Three fresh
workers per condition ran on CPUs 20–23 with rotating mode order.
The [sample](../samples/OpenNetPdf.Samples.SqliteReports/README.md#compare-input-buffering-and-output-destinations)
documents the exact package, commands and measurement boundaries. Timings
include the client receiving, hashing and saving the response. Worker
startup and independent verification are outside the timed request.

| Input | Mode | First body byte, ms | Download, ms | Managed allocation, MiB | Peak RSS growth, MiB |
| --- | --- | ---: | ---: | ---: | ---: |
| Single | Buffered | 1,736 | 1,808 | 59.83 | 82.45 |
| Single | Staged | 1,743 | 1,816 | 56.74 | 75.79 |
| Single | Direct | 1,099 | 2,120 | 56.08 | 78.49 |
| Rows | Buffered | 1,776 | 1,848 | 60.00 | 80.26 |
| Rows | Staged | 1,999 | 2,096 | 56.83 | 76.50 |
| Rows | Direct | 1,465 | 2,408 | 56.21 | 78.88 |

The 18 outputs matched the previously verified buffered PDF hash. The
independent reader verified both input shapes. The input-side change saved
about 3.1–3.2 MiB managed and 3.8–6.7 MiB in peak RSS growth versus
the buffered control. The direct response began earlier and finished later
than staging in both measured series. All three modes keep authored pages
in the public builder before calling `SaveAsync`.

**Retain staging as the sample default.** Staging returned an empty HTTP 500
when an 8 MiB output limit was forced. Direct output reached HTTP 200, began
sending PDF bytes, and aborted the partial transfer at the same limit. All
six disconnect probes, covering input and response output in each mode,
observed request cancellation, released database handles and cleared staged
files before the worker exited.

## Public writer decision

Keep the forward writer experimental. The public workflow is sufficient
when a complete validated file can be staged. A forward-only writer could
matter for consumers who need output to overlap with input or want to bound
memory as page count grows. The archived forward experiment demonstrates
that behavior for a fixed paragraph format. The public-package tests used
one page count and establish limits only for this fixture. Before promoting
an API, test how memory scales across page counts, define the layout and
resource profiles, and verify cancellation and incomplete output with a
consumer that can discard partial files.

Raw delivery JSON is in `artifacts/milestone-3/delivery-research/`. Generation
records and fault logs are in `artifacts/milestone-3/package-sample/matched-2/`.
