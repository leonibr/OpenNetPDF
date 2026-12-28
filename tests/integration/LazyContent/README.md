# Page content benchmark

From the repository root, run the following with the pinned .NET SDK.

```sh
mkdir -p artifacts
dotnet run --project tests/integration/LazyContent -c Release > artifacts/lazy-content.csv
dotnet test tests/OpenNetPdf.Tests.Core -c Release --filter FullyQualifiedName~DocumentPreviewTests
```

The driver constructs 10-page and 500-page PDFs in memory. Each page has its own vector content stream. The last page also uses the embedded ABeeZee font and character mapping from [the existing extraction fixture](../../fixtures/I12/README.md). The benchmark extracts that page's four characters or renders the preceding vector page at 72 dpi, producing 120 × 120 RGBA pixels. The font in this fixture is supported by the extractor but the rasterizer rejects this text profile. Text rendering is outside the measured workload.

Each sample includes a fresh open and one async operation. Rendering includes pixel copying and a comparison with the strict result. The meter records calls to a seekable memory-backed stream and bytes returned, including duplicate reads. Managed allocations use process-wide GC counters. These measure neither physical I/O nor peak resident memory. One warm-up is discarded and three samples are reported. The work cap is 100 million per operation in both modes. Fixtures are created before timing. The strict path includes document-wide validation. Lazy results remain provisional.

## Results on Linux x64, .NET 10

| 500 pages | Strict median | Lazy median |
| --- | ---: | ---: |
| Extract text, ms | 181.13 | 7.98 |
| Extract text, allocated bytes | 4,069,160 | 126,120 |
| Extract text, bytes read | 356,924 | 45,342 |
| Render, ms | 176.38 | 7.80 |
| Render, allocated bytes | 4,497,040 | 502,560 |
| Render, bytes read | 338,492 | 37,150 |

Timing is indicative. JIT and scheduling affected these short runs. The call and byte counts were stable. The smaller 10-page case reduced extraction from 63,700 to 27,754 bytes and rendering from 49,364 to 19,562 bytes. The output buffer still scales with pixel count.

## Ten trials

Each cell shows source calls and bytes for the same 500-page input. Trials 3–10 independently build on trial 2. Only the selected implementation is shipped.

| Trial | Text calls / bytes | Render calls / bytes |
| --- | ---: | ---: |
| Strict baseline | 91 / 356,924 | 87 / 338,492 |
| 1. Reuse index and follow selected path | 17 / 61,726 | 14 / 49,438 |
| 2. Reuse selected dictionaries | 15 / 53,534 | 12 / 41,246 |
| 3. Seed the initial content buffer | 15 / 53,534 | 11 / 37,150 |
| 4. 2 KiB content reads | 16 / 45,342 | 12 / 39,198 |
| 5. 1 KiB content reads | 16 / 39,198 | 12 / 38,174 |
| 6. 512 B content reads | 17 / 36,638 | 12 / 37,662 |
| 7. 256 B content reads | 24 / 36,638 | 12 / 37,406 |
| 8. Two 2 KiB blocks | 15 / 43,294 | 12 / 39,198 |
| 9. Two 1 KiB blocks | 15 / 38,174 | 12 / 38,174 |
| 10. Consult the retained raw block on a miss | 13 / 45,342 | 11 / 37,150 |

Trial 10 minimized calls for both workloads while keeping the existing buffer size. Trial 6 read fewer text bytes at the cost of four more calls. No candidate retained decoded content, extracted text or pixel buffers between operations.

## Illustrated reports

After [generating the sample reports](../../../samples/OpenNetPdf.Samples.ReportSamples/README.md), run this optional comparison from the repository root. Its page argument is one-based. The library uses zero-based indices.

```sh
for report in the-grid-at-dusk how-a-leaf-learns-summer; do
  for page in 1 2 3; do
    dotnet run --project tests/integration/LazyContent -c Release -- "artifacts/report-samples/$report.pdf" "$page"
  done
done
```

This checks every character, glyph record and RGBA byte against strict open, then writes the 18 dpi preview under `artifacts/lazy-content/`. The six pages matched. The decoder now checks embedded font references before opening the font stream. This allows the two reports' TrueType fonts to render. The simple synthetic extraction fixture uses a different, symbolic font encoding that the renderer still declines.

The report comparison uses trusted inputs, a fresh reader per page and elevated budgets. Before the rendering trials, page 2 of *The Grid at Dusk* exceeded one billion renderer work units and completed with a five billion limit. The production defaults are unchanged. The 500-page timing table does not describe these complex pages.

## Rendering work trials

Run the rendering-only comparison on trusted sample PDFs from the repository root. Each process opens one document, renders one page asynchronously, then saves the raw RGBA bytes under `artifacts/lazy-content/`. Preserve the baseline files in a separate directory and compare with `cmp` after each change.

```sh
dotnet test tests/OpenNetPdf.Tests.Core -c Release --filter FullyQualifiedName~RenderingWorkTests
dotnet build tests/integration/LazyContent -c Release
app=tests/integration/LazyContent/bin/Release/net10.0/LazyContent.dll
for dpi in 18 36; do
  for report in the-grid-at-dusk how-a-leaf-learns-summer; do
    for page in 1 2 3; do
      dotnet "$app" --render "artifacts/report-samples/$report.pdf" "$page" "$dpi" trusted &
    done
  done
  wait
done
```

Output columns are filename, one-based page, dpi, renderer work, milliseconds, managed bytes allocated, peak RSS increase in bytes and reader work. Timing and allocation counters cover rendering only. RSS uses the process high-water mark after rendering minus the working set just before rendering. Earlier peaks can contribute. The driver reads the internal work counters by reflection before copying pixels. A full copy also consumes one unit per byte.

Use `defaults` to keep the normal reader and renderer limits, or `renderer` to raise only the reader work limits and deadline. The `trusted` mode raises both to ten billion work units and four minutes for measurement. A limit refusal returns exit code 1. Only use elevated limits for known inputs.

### Six-page totals at 18 dpi

Each row adds one change to the preceding version. Work excludes the 121,176-byte copy per page. Every intermediate result matched the baseline RGBA bytes. The final version also matched all six pages at 36 dpi.

| Round | Change | Million work units | Managed MB |
| --- | --- | ---: | ---: |
| 0 | Baseline 47db737 | 4,569.19 | 981.13 |
| 1 | Reuse validated font metadata in the same scope | 2,788.14 | 509.65 |
| 2 | Allocate raw font programs at their declared length | 2,622.78 | 450.93 |
| 3 | Copy buffered font bytes in bounded runs | 2,622.78 | 450.95 |
| 4 | Transfer the admitted program to the renderer | 2,576.07 | 441.56 |
| 5 | Filter winding candidates by row | 1,875.01 | 441.62 |
| 6 | Reuse text group buffers and clear touched ranges | 1,563.15 | 94.67 |
| 7 | Batch JPEG transform work checks | 1,563.15 | 94.64 |
| 8 | Fill constant JPEG blocks directly | 1,460.96 | 94.65 |
| 9 | Exploit zero coefficients and mirrored basis entries | 1,062.76 | 94.65 |
| 10 | Compute sample row offsets once and batch conversion work | 1,037.83 | 94.65 |

The two page-2 renders completed with the standard 100 million renderer allowance and an elevated reader allowance. With both defaults they hit the reader's 10 million `MaxWorkPerOperation`. The four photo pages still exceeded the renderer allowance at 18 dpi. All six exceeded it at 36 dpi. The Grid cover alone used 985.44 million units at 36 dpi.

### Three-run comparison before resolution-aware sampling

Baseline and final binaries ran in alternating batches, one fresh process per page with six pages in parallel. Each cell gives the baseline and final medians at 18 dpi. Work and memory use decimal millions. Timing includes cold rendering and varies with system load.

| Page | Renderer work (M) | Render seconds | Managed MB | Peak RSS increase (MB) |
| --- | ---: | ---: | ---: | ---: |
| Grid 1 | 925.59 → 440.57 | 34.65 → 7.13 | 101.18 → 24.40 | 43.67 → 40.84 |
| Grid 2 | 1195.56 → 79.26 | 20.83 → 2.41 | 285.65 → 11.38 | 54.67 → 35.57 |
| Grid 3 | 898.60 → 143.10 | 32.71 → 4.50 | 248.88 → 17.47 | 49.00 → 42.19 |
| Leaf 1 | 399.94 → 148.53 | 14.92 → 4.17 | 46.85 → 13.77 | 42.32 → 37.84 |
| Leaf 2 | 614.04 → 71.13 | 15.26 → 2.40 | 166.89 → 10.03 | 45.67 → 34.66 |
| Leaf 3 | 535.46 → 155.24 | 21.53 → 4.70 | 131.79 → 17.55 | 46.77 → 42.18 |

The sum of the six page medians fell from 139.89 to 25.32 seconds (81.9%) and from 981.23 to 94.60 MB allocated (90.4%). The time total represents aggregate page latency across separate processes. Peak RSS increased less on each page, with smaller gains than the managed allocation figures.

Before resolution-aware sampling, the reader counters were 13.37 million for Grid 2 and 16.37 million for Leaf 2. The four photo pages used 101.13 to 234.81 million reader units. Both resolutions incurred the same reader work for each page. Reader charges overlap the renderer counter and should not be added to it.

## Reader work and resolution-aware JPEG trials

The baseline is `9f9b2cd`. Use the rendering-only commands above with identical inputs and the same .NET 10 runtime. Run `trusted` to measure all six pages, then repeat with `renderer` and `defaults` to check the two independent limits. Use a separate directory for each version's RGBA files. Even if a command exits with a limit error, a file from a prior run can still exist.

Each round adds one optimization. All 60 page comparisons at 18 dpi matched the baseline byte for byte. The final build also matched at 36 dpi. Totals exclude copying the returned pixels. Reader work is included in renderer work during rendering.

| Round | Change | Reader work (M) | Renderer work (M) |
| --- | --- | ---: | ---: |
| 0 | Baseline | 586.62 | 1,037.83 |
| 1 | Read raw font data directly into owned storage | 567.94 | 1,019.15 |
| 2 | Avoid redundant initialization of fully overwritten buffers | 558.60 | 1,009.81 |
| 3 | Reuse aligned table words during whole-font validation | 549.29 | 1,000.51 |
| 4 | Read unfiltered encoded image payloads at their admitted size | 521.29 | 972.51 |
| 5 | Skip color conversion for unrequested JPEG rows | 399.65 | 850.87 |
| 6 | Skip color conversion for unrequested columns | 389.84 | 841.06 |
| 7 | Skip inverse transforms on unused component blocks | 263.56 | 714.77 |
| 8 | Calculate vertical transforms only for requested columns | 219.23 | 670.45 |
| 9 | Evaluate sparse vertical taps directly | 215.02 | 666.24 |
| 10 | Store just the selected samples with coordinate maps | 165.45 | 616.87 |

### Three fresh processes per page at 18 dpi

Three alternating batches per build used the same six input pages in parallel. Each value is the per-page median. The sum of the median page times fell from 25.89 to 20.95 seconds. Peak RSS is a process measurement and includes runtime activity. Grid 2 showed a small increase in that measurement.

| Page | Reader work (M) | Renderer work (M) | Render seconds | Allocated MB | Peak RSS increase (MB) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Grid 1 | 234.81 → 58.32 | 440.57 → 264.20 | 7.28 → 5.18 | 24.41 → 8.30 | 38.90 → 33.59 |
| Grid 2 | 13.37 → 7.58 | 79.26 → 73.47 | 2.39 → 2.39 | 11.38 → 11.38 | 35.34 → 35.54 |
| Grid 3 | 101.13 → 26.79 | 143.10 → 68.77 | 4.52 → 3.70 | 17.48 → 11.60 | 42.37 → 36.43 |
| Leaf 1 | 105.84 → 33.17 | 148.53 → 75.91 | 4.30 → 3.50 | 13.77 → 7.27 | 37.68 → 31.40 |
| Leaf 2 | 16.37 → 9.54 | 71.13 → 64.30 | 2.61 → 2.52 | 10.03 → 10.03 | 34.66 → 34.66 |
| Leaf 3 | 115.09 → 30.05 | 155.24 → 70.22 | 4.79 → 3.66 | 17.55 → 10.80 | 42.16 → 35.56 |

Both page-2 thumbnails completed with all defaults. The four photographic pages reached the reader's 10 million work limit. With only the reader allowance elevated, five pages completed and the Grid cover reached the renderer's 100 million work limit. At 36 dpi the renderer required 146.88 to 824.45 million units. All timings use the elevated allowances.

The sampler keeps the original coordinates and both stages of integer rounding. It still parses the entire JPEG entropy stream and charges the full logical decoded size. The selection applies to axis-aligned JPEG XObjects rendered directly to a known device grid. Inline images, auxiliary masks, recorded patterns and transforms with mixed axes keep their ordinary decoding path. The direct byte-range path requires an ordinary memory or file stream without upstream filters, encryption or per-byte observers.

## JPEG entropy and transparency trials

Baseline `40adc77` and the final candidate used the same six gallery pages on Linux x64 with .NET 10. Run the [rendering-only commands](#rendering-work-trials) above. For a focused correctness check, run the following from the repository root.

```sh
dotnet test tests/OpenNetPdf.Tests.Core -c Release --filter FullyQualifiedName~EntropyAndBlendTests
```

Each round builds on the previous trial. The table sums work across all six pages at 18 dpi, before copying pixels. The renderer includes reader work. All 60 trial previews matched the original RGBA bytes.

| Round | Change | Reader work (M) | Renderer work (M) | Grid cover renderer work (M) |
| --- | --- | ---: | ---: | ---: |
| 0 | Baseline | 165.45 | 616.87 | 264.20 |
| 1 | Read JPEG amplitude bits in chunks | 165.45 | 616.87 | 264.20 |
| 2 | Look up short Huffman codes within the current byte | 158.04 | 609.45 | 261.53 |
| 3 | Use one byte of lookahead across entropy bytes | 147.06 | 598.48 | 257.55 |
| 4 | Skip clearing unneeded sequential coefficient blocks | 141.34 | 592.75 | 255.24 |
| 5 | Bypass general blending for normalized RGB Normal paint | 141.34 | 432.88 | 155.09 |
| 6 | Write fully opaque RGB pixels directly | 141.34 | 415.92 | 151.37 |
| 7 | Composite full-coverage translucent spans | 141.34 | 384.33 | 120.29 |
| 8 | Combine four horizontal coverage samples per update | 141.34 | 371.62 | 112.14 |
| 9 | Scan for empty ends of coverage rows | 141.34 | 371.57 | 113.03 |
| 10 | Skip empty ranges when closing a group | 141.34 | 370.69 | 112.95 |
| Final | Selected changes without round 9 | 141.34 | 369.98 | 111.94 |

Round 9 reduced total work by only 0.01% and increased work on the Grid cover. The selected build drops that scan and charges the empty group ranges in round 10 for the entries actually skipped.

### Timing and memory

Each value is a per-page median over five paired runs. Each batch launched both versions for the six pages concurrently, using a fresh process per render. Times cover the rendering call only. The sum of median page times fell from 23.47 to 18.98 seconds (19.1%). A separate three-run comparison alternating baseline and final batches gave 21.06 to 20.03 seconds (4.9%) and slower times on both chart pages. System load affects these cold measurements. Work counts were stable across both comparisons.

| Page | Reader work (M) | Renderer work (M) | Render seconds | Allocated MB | Peak RSS increase (MB) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Grid 1 | 58.32 → 49.36 | 264.20 → 111.94 | 5.78 → 4.05 | 8.30 → 8.31 | 33.66 → 32.84 |
| Grid 2 | 7.58 → 7.58 | 73.47 → 58.02 | 2.62 → 2.55 | 11.38 → 11.38 | 35.52 → 35.54 |
| Grid 3 | 26.79 → 21.28 | 68.77 → 47.57 | 4.02 → 3.26 | 11.61 → 11.61 | 36.48 → 36.68 |
| Leaf 1 | 33.17 → 29.01 | 75.91 → 53.86 | 3.75 → 3.04 | 7.27 → 7.28 | 31.33 → 31.43 |
| Leaf 2 | 9.54 → 9.54 | 64.30 → 48.76 | 3.03 → 2.75 | 10.03 → 10.03 | 34.62 → 34.41 |
| Leaf 3 | 30.05 → 24.57 | 70.22 → 49.82 | 4.26 → 3.34 | 10.80 → 10.80 | 35.75 → 35.27 |

Managed allocations were approximately flat at 59.39 to 59.40 MB in the paired comparison. Prefix tables add scratch storage. The highest page-level median RSS increase went from 36.48 to 36.68 MB.

The Grid cover still required 111.94 million renderer units at 18 dpi. With the reader allowance raised, five pages fit the default renderer limit at 18 dpi and four fit it at 36 dpi. With both defaults at 18 dpi, only the two chart pages completed. The four photographic pages exceeded the reader limit. All 18 final previews at 18, 36 and 72 dpi matched the baseline with elevated allowances. To repeat the larger comparison, include 72 in the dpi loop. Each row below totals all six pages.

| DPI | Original renderer work (M) | Final renderer work (M) | Reduction |
| ---: | ---: | ---: | ---: |
| 18 | 616.87 | 369.98 | 40.0% |
| 36 | 1,624.01 | 722.52 | 55.5% |
| 72 | 5,302.54 | 1,782.62 | 66.4% |

Additional comparisons covered 45 JPEG variants, 16 blend modes over clipped overlapping shapes and four JPEGs with comment segments large enough to exercise prefix lookup. The tests also compare scalar and lookup decoding on the same truncated progressive scan and check scratch release.
