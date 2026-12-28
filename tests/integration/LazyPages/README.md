# On-demand page access and async validation

Use the repository SDK in Release mode. The first command exercises two generated 500-page classic PDFs without downloading assets. For the second command, first [generate the illustrated reports](../../../samples/OpenNetPdf.Samples.ReportSamples/README.md).

```sh
mkdir -p artifacts
dotnet run -c Release --file tests/integration/LazyPages/Measure.cs
dotnet run -c Release --file tests/integration/LazyPages/Measure.cs -- \
  artifacts/report-samples/the-grid-at-dusk.pdf \
  artifacts/report-samples/how-a-leaf-learns-summer.pdf > artifacts/lazy.csv
dotnet test -c Release tests/OpenNetPdf.Tests.Core --filter FullyQualifiedName~DocumentPreviewTests
```

The meter counts calls and bytes returned by a seekable, memory-backed source. Repeated ranges count each time. This isolates parser requests from disk and network costs. Fixture loading is outside the measurement. Allocation is process-wide managed allocation, excluding the fixture and meter. The first iteration of each workload is discarded. Timings are sensitive to JIT and machine load. Byte counts were stable across repetitions.

## Ten rounds on Linux x64 with .NET 10

Baseline commit `22d61e9`. For validation, first acquire an all-page preview, then reset the meter immediately before `ValidateAsync`. Both versions use a 100 million work limit. Grid is 2,451,824 bytes and Leaf is 2,536,815 bytes. Regenerating the reports with different assets may change the results.

| Trial | Grid calls | Grid bytes | Leaf calls | Leaf bytes |
| --- | ---: | ---: | ---: | ---: |
| Baseline | 2,002 | 8,185,072 | 1,648 | 6,739,388 |
| 1. Resume unfiltered content by offset, 4 KiB | 825 | 3,364,080 | 584 | 2,381,244 |
| 2. One 2 KiB block | 1,312 | 2,683,616 | 953 | 1,949,116 |
| 3. One 1 KiB block | 2,240 | 2,292,448 | 1,726 | 1,766,110 |
| 4. Two 2 KiB blocks | 966 | 1,976,688 | 757 | 1,549,022 |
| 5. Two 1 KiB blocks | 1,903 | 1,948,016 | 1,602 | 1,639,791 |
| 6. Two 512 B blocks | 3,774 | 1,932,144 | 3,035 | 1,553,630 |
| 10. Split the 4 KiB buffer when resuming raw content | 838 | 2,005,728 | 692 | 1,583,181 |

Round 10 kept most of round 4's byte savings while reducing the number of calls and preserving the initial 4 KiB read pattern. Round 1 minimized calls. Filtered content still reconstructs decoder state by replaying its prefix. The optimization checks the member identity, frame, length and header before resuming. Validation still starts a fresh strict open. Warm validation allocation stayed near 842 KB and 1.59 MB.

## Rounds 7–9 on 500 pages

Opening and requesting page index 499 includes the initial index read. The branched tree has 20 groups of 25 pages. The preview baseline resolves every page. Both paths verify the requested media box.

| Trial | Flat bytes | Branched bytes |
| --- | ---: | ---: |
| All-page preview | 60,104 | 224,338 |
| 7. Skip subtrees by declared counts | 60,104 | 35,922 |
| 8. Direct lookup when child count equals page count | 27,336 | 31,826 |
| 9. Also retain the last geometry | 27,336 | 31,826 |

Round 9 eliminated rebuilding geometry on repeat lookups. The final harness measured zero additional source reads and zero managed bytes over 100 consecutive requests for the same page. Median managed allocation for opening and requesting the last page fell from 563,448 to 71,104 bytes on the flat tree and from 585,480 to 86,256 bytes on the branched tree. These results measure geometry access only. The retained index grows with document complexity and visited objects remain subject to storage limits.

## Compatibility check

An additional comparison covered 520 repository fixtures and eight locally generated comparison PDFs under 1 MB. Strict async open returned the same page count or error on all 528 inputs. The 383 files accepted by the original geometry preview produced matching page information for all 1,402 pages when queried in reverse order through both lazy access modes.

Across those 528 inputs, async source calls fell from 2,409 to 1,378 and bytes from 6,052,764 to 2,773,088. The change is workload dependent. Nine files required one to four extra calls, including five tagged form fixtures that each read an extra 2,048 bytes. Keeping the original 4 KiB block on short streams lost the improvement on the repeated-form fixture. Delaying the split until a second resume moved regressions to other inputs. Neither adjustment was retained.

The repeated-form case is available without external assets.

```sh
dotnet run -c Release --file tests/integration/LazyPages/Measure.cs -- tests/fixtures/I12/extraction-form-repeated.pdf
```
