# Large-document package baseline

The Linux runner restores only the requested Core package into an isolated
consumer project, verifies its bytes against the supplied archive, and pins
each measurement process to one logical CPU. Run from the repository root
using the pinned SDK, Python 3, and GNU `taskset`.

```sh
mkdir -p artifacts/milestone-2
taskset -pc $$
# Set BENCH_CPU to an allowed logical CPU.
(cd "$FEED" && sha256sum -c SHA256SUMS)
FEED="$FEED" VERSION=0.1.0-alpha.2 BENCH_CPU="$BENCH_CPU" \
  ILLUSTRATED="$ILLUSTRATED" \
  bash tests/integration/LargeDocumentPerformance/run.sh artifacts/milestone-2/baseline
```

Use the verified [milestone 1 candidate archives](https://github.com/leonibr/OpenNetPDF/actions/runs/52658712042).
The illustrated input for this baseline is the gallery's
[The Grid at Dusk PDF](https://leonibr.github.io/OpenNetPDF/examples/the-grid-at-dusk.pdf).
The runner generates a 500-page compact input from the existing LazyContent
fixture generator and a 20-page report with an 8 MiB synthetic attachment.
The attachment workload exercises a documented experimental surface.
Fixture generation runs outside the interval.

For a subsequent run, set `FIXTURES` to the baseline output directory instead
of setting `ILLUSTRATED`. The same PDF bytes are copied and checked against
their manifest. Supply the other package archive directory and version, and
use the same CPU and sample count.

```sh
python3 tests/integration/LargeDocumentPerformance/summary.py \
  artifacts/milestone-2/candidate artifacts/milestone-2/baseline
```

Passing a baseline directory also checks matching fixture hashes, sample
counts, geometry, and text hashes across both runs.

## Measurements

Each sample uses a fresh process and async file I/O. File-system caches may
be warm. Measurements include JIT and runtime work during the interval.
Strict open, preview, and lazy index are separate operations. Selected text
starts after opening the lazy index, and validation starts after acquiring
a preview. The two phase times cannot be added as an observed end-to-end
latency. The documented work allowances in the driver apply only to these
trusted fixtures.

The report prints medians of elapsed milliseconds, process-wide managed
allocations, and the increase in the process RSS high-water mark during the
measurement. A zero RSS increase means the operation did not exceed that
process's earlier peak. The raw records also retain starting RSS and both
high-water values. This is process memory, including runtime and native
memory. The summary checks page count, last-page geometry, and the
selected-text hash against strict open within each run. These assertions
are taken after the measured interval.

Counter definitions are in the .NET 10 documentation for
[total allocated bytes](https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalallocatedbytes?view=net-10.0)
and [peak working set](https://learn.microsoft.com/en-us/dotnet/api/system.diagnostics.process.peakworkingset64?view=net-10.0).


## Initial package comparison

Five fresh processes per operation on Linux x64, .NET 10.0.14, and one
logical CPU of an Intel Xeon E5-2698 v4. The two packages used byte-identical
inputs. Sample counts, page geometry, and selected text matched.

| Workload and operation | Published alpha.1 median | Candidate alpha.2 median |
| --- | ---: | ---: |
| Compact, strict open | 690 ms | 690 ms |
| Illustrated, strict open | 1,493 ms | 1,511 ms |
| Illustrated, preview | 195 ms | 194 ms |
| Illustrated, selected text after indexing | 14,922 ms | 14,953 ms |
| Illustrated, final validation | 1,276 ms | 1,304 ms |
| Attachment-heavy, strict open | 554 ms | 557 ms |

The illustrated text operation allocated 8.15 MB in both packages.
The baseline establishes the workload for the first optimization trial.
