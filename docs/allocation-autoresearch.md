# Async extraction allocation autoresearch

The goal was to reduce median managed allocation by at least 80% on async open,
extraction and literal search for the fixed three-page
[MuPDF fixture](../tests/fixtures/I08/mupdf-embedded-truetype.pdf). The starting
point was `8a6b621` at 8,766,496 bytes per operation, giving a ceiling of
1,753,299 bytes. The candidate reached 1,738,640 bytes in three separate runs, a
reduction of 80.17%.

## Method

Use .NET SDK 10.0.401 in Release on Capadocia, pinned to logical CPU 79, with
tiered compilation disabled. Each process warms the workload six times and
measures 25 iterations. An iteration opens a fresh memory-backed reader, extracts
all three pages asynchronously, searches each page for `page`, and disposes the
reader. Elapsed time is measured with `Stopwatch`. Managed allocations are the
delta of `GC.GetTotalAllocatedBytes(precise: true)`.

A separate untimed check hashes page geometry, text, every detached glyph and
the search matches for each page. All three hashes match the baseline. Existing
work and storage budget charges stay in place. Pooled buffers are cleared when
returned, and strings and byte arrays returned from parsing keep their own
contents.

## Experiment log

The baseline phase breakdown attributed about 1.53 MB to open, 2.41 MB to each
page's extraction, and 1.8 KB to all three searches. Allocation samples pointed
to decompression history, temporary decoded strings, short tokens, and numeric
normalization. The changes below are cumulative.

| Experiment | Median managed bytes | Reduction | Median ms |
| --- | ---: | ---: | ---: |
| Baseline | 8,766,496 | 0% | 147.22 |
| Rent decoder history and temporary decoded-string byte chunks | 3,134,544 | 64.24% | 131.91 |
| Reuse the first short-token scratch chunk per async lexer | 2,394,160 | 72.69% | 126.68 |
| Normalize real numbers into bounded stack scratch | 2,198,896 | 74.92% | 124.57 |
| Reuse decoder tables and rent async Flate output scratch | 1,868,776 | 78.68% | 127.33 |
| Reuse the decoded-string collector and its first chunk record | 1,738,640 | 80.17% | 127.68 |
| Repeat in a fresh process | 1,738,640 | 80.17% | 126.17 |
| Final Release rebuild and verification | 1,738,640 | 80.17% | 129.24 |

The baseline p95 was 204.73 ms. Candidate p95 was 137.35 ms on the first run and
141.92 ms on the repeat. The final rebuild measured 133.83 ms p95. These are
warmed in-memory measurements on one host.
They measure heap allocation over the operation and provide no measure of cold
start, peak working set, pool retention, or file and network I/O.

## Verification and evidence

The final Release build reported zero warnings and errors. The public API baseline
passed. Core passed 2,305 tests with 190 existing skips, and the 261 targeted Web
tests passed. The Core count includes the pre-existing local page-import atomicity
test. A freshly packed build passed all eight sync and async round trips with
unmodified MuPDF PDFs. pypdf verified the text and MuPDF rendered all 32 output
pages pixel-identically to the corresponding source pages.

The benchmark driver, per-iteration samples, allocation profiles, and parity
digests are under `artifacts/allocation-autoresearch`. The directory is Git-ignored.

## Second allocation target

The next goal starts at `d6a178f` and uses the same fixture, workload, warmup and
measurement method. An additional 80% reduction requires at most **347,728 bytes
per operation**. The experiments below are cumulative.

| Experiment | Median managed bytes | Reduction from `d6a178f` | Median ms |
| --- | ---: | ---: | ---: |
| Baseline | 1,738,640 | 0% | 129.24 |
| Reuse fixed syntax token strings | 1,516,096 | 12.80% | 127.92 |
| Skip temporary key objects and reuse small integer values | 1,382,104 | 20.51% | 127.82 |
| Validate async sampled images without retaining decoded pixels | 1,265,032 | 27.24% | 128.44 |
| Reuse fixed PDF name values and key bytes | 1,192,152 | 31.43% | 142.82 |
| Repeat the fixed-name candidate | 1,192,152 | 31.43% | 127.94 |
| Repeat the fixed-name candidate again | 1,192,152 | 31.43% | 127.20 |
| Read temporary CMap source codes without text objects | 1,104,600 | 36.47% | 127.68 |
| Rent object-stream and color traversal scratch buffers | 1,079,240 | 37.93% | 127.66 |
| Repeat the traversal-buffer candidate | 1,079,240 | 37.93% | 128.19 |
| Rent async content operand token buffers | 1,038,184 | 40.29% | 129.87 |
| Repeat the operand-buffer candidate | 1,038,184 | 40.29% | 130.58 |
| Store small async dictionaries in contiguous storage | 858,328 | 50.63% | 130.65 |
| Use contiguous font code maps when declarations are ordered | 820,696 | 52.80% | 132.64 |
| Read scalar CMap destinations without text objects | 766,264 | 55.93% | 127.62 |
| Recycle detached inflater engines | 746,352 | 57.07% | 127.40 |
| Reuse exact-capacity syntax lists for detached reader results | 720,416 | 58.56% | 129.82 |
| Reuse closed async Flate decoder, stream and range objects | 654,392 | 62.36% | 128.40 |
| Rent the lexer refill buffer and compact object number index | 612,984 | 64.74% | 127.12 |
| Rent the remaining async operand buffers | 579,928 | 66.64% | 127.41 |
| Try bounded out-of-order inserts in contiguous font maps (discarded) | 579,928 | 66.64% | 127.47 |
| Rent contiguous font map backing arrays | 517,552 | 70.23% | 126.58 |
| Use pooled compact dictionary fields with direct metered comparisons | 479,184 | 72.44% | 125.47 |
| Reuse closed vector leases after the parser drops its references | 454,224 | 73.87% | 127.57 |
| Recycle cleared compact dictionaries and share a per-parser comparer | 434,192 | 75.03% | 125.85 |
| Group unordered font code mappings into small blocks | 406,256 | 76.63% | 126.40 |
| Reuse exact canonical integer spellings and values through 4095 | 359,320 | 79.33% | 124.62 |
| Rent temporary glyph and character buffers | 345,528 | 80.13% | 125.31 |
| Final Release build with bounded lease retention | 345,560 | 80.12% | 127.14 |
| Repeat the final build in a fresh process | 345,560 | 80.12% | 127.46 |

The baseline rerun next to the final build measured 1,738,640 bytes per
operation and 128.05 ms. All 50 measured iterations of the final build used
345,560 bytes, which is 2,168 bytes below the ceiling. The baseline rerun
measured 132.81 ms p95. The final runs measured 128.39 and 130.00 ms p95.
The three page digests match at every checkpoint. The image-validation, CMap,
traversal-buffer and operand-buffer checkpoints each passed 2,305 Core tests
with 190 existing skips. The compact-dictionary checkpoint passed the same
suite, as did the compact object index and lexer checkpoint. The public API
baseline passed for the traversal-buffer, operand-buffer and object-index
checkpoints.

The final Release build reported zero warnings and errors. Core passed 2,305
tests with 190 existing skips, and Web passed 2,322 tests with 19 existing
skips. The API checker reviewed 4,711 signatures. A separate concurrency check
ran 24 independent readers across three MuPDF fixtures with suspending reads.
All page digests matched the corresponding baseline.

The reader still parses every supported page, resource and content stream on
each extraction. Syntax reuse is limited to fixed grammar values. Validation
of sampled images consumes the full decoded stream, checks the byte count and
keeps the work and storage charges of the materialized path. The short CMap
operand path runs the full literal or hex reader, with the same work and
storage charges for syntax, decoded length and copying. It returns only the
code and decoded length when the caller has no need to keep the bytes.

Small dictionaries account for comparisons and shifts. Larger dictionaries
promote to the balanced tree with a temporary storage allowance for both
containers. Ordered font code maps account for capacity growth and group
codes into blocks when values arrive out of order. These choices change the
operations charged by the complexity budget while preserving budget
enforcement. The direct dictionary comparisons also preserve the reader's
exception type when a budget check fails during lookup.

Pools used for parsed fields, lists, font maps and vector leases are scoped
to ordinary async open and page-text extraction, whose results are detached
before publication. Rentals are cleared on retirement. The inflater and
Flate decoder pools clear input, output and state before a new stream is
attached. Glyph and character buffers remain scratch. The final text and
glyph records own their storage.

Per-iteration samples, parity digests and allocation profiles for this round
are under `artifacts/allocation-autoresearch/round2`.
