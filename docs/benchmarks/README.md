# Comparing OpenNetPDF packages

The package comparison measures two-page documents with eight readers and seven writers. Each adapter opens the same files, then reports page count. Writer output uses the same rectangle grid on two Letter pages. The benchmark installs the actual Core NuGet archive and checks its bytes against the package feed. The published report records results for `0.1.0-alpha.1`.

## Reproduce the comparison

Use Linux x64, the SDK in [global.json](../../global.json), PowerShell 7, Python 3, Node.js and Chromium. Start in a clean checkout. Review the [adapter versions and editions](../../tests/integration/DocumentComparison/Adapters.cs) and applicable evaluation terms. GemBox runs in free mode. The two-page size keeps its results comparable to those of the other adapters.

```sh
pwsh ./release.ps1
p=tests/integration/DatabaseReports
npm ci --prefix "$p"
"$p/node_modules/.bin/playwright" install chromium
# Choose one logical CPU allowed by your environment.
taskset -pc $$
BENCH_CPU=0 VERSION=0.1.0 FEED=artifacts/packages bash tests/integration/DocumentComparison/run-package.sh
node "$p/package-report.mjs"
```

Open `artifacts/preview-benchmark/index.html` or `comparison.pdf`. The accessible text tables in `results.md` include SHA-256 hashes for the package and inputs. Only these three files are intended for the release gallery. The same directory also contains raw measurements, validation outputs and an isolated package cache. Keep those local.

## Deferred validation

The deferred-validation section reports `OpenPreview` and `OpenPreview` followed immediately by `Validate`. Compare these separately from the full-reader rankings. A preview checks the page tree and geometry while deferring content checks. Immediate validation adds a second pass. The raw `preview-*.json` and `promote-*.json` measurements are in the same output directory as the full reader results.

## Include archived streaming experiments

To add the historical SQLite results, pass the combined experiment's
`results.md` when rendering the verified package results.

```sh
node tests/integration/DatabaseReports/package-report.mjs --experiments artifacts/combined/results.md
```

The summary labels package and archived measurements separately. The additional
pages include matched two-page and 1,000-page SQLite report generation and the
500 MB existing-file delivery test. The specialized streaming writer and Native
AOT host were experimental implementations. The benchmark records the SHA-256
of the archived source so readers can trace the results. See the
[combined experiment instructions](../../tests/integration/DocumentComparison/README.md)
for how the archived measurements were collected.

## Read the numbers

- **Open** includes opening a document, getting the page count and disposing the reader. The inputs are OpenNetPDF’s vector output and the [two-page image fixture](../../tests/fixtures/I08/mupdf-default-images.pdf). Readers differ in validation and deferred parsing. OpenNetPDF uses the public full reader. No rendering time is included.
- **Create** times drawing and saving into a new memory stream. PdfPig checks page and subpath counts on a warmup file. File sizes include each library’s metadata and default compression. This check does not establish visual equivalence.
- **Managed bytes** count process-wide managed allocations during the call. Native allocations and resident memory are separate measurements. PDFium performs work outside this counter.
- **Ranks** use displayed precision within each metric. Equal results receive the same rank. The renderer checks sample counts, ranks and page bounds. A failed operation prevents publication of the comparison.
- The benchmark uses separate processes, a single pinned logical CPU, workstation GC and a two-processor .NET limit. Timing differences on a shared host can vary. The report records runtime, SDK, CPU and adapter versions.

The [larger research suite](../../tests/integration/DocumentComparison/README.md) covers SQLite, browser downloads, deferred preview and experimental streaming. Its specialized builds and workloads have separate results. The comparison PDF itself is printed from HTML by Playwright and Chromium.
