# Preview package compatibility

Run the [milestone 1 cases](../../../docs/milestone-1-plan.md#compatibility-matrix)
and the [stable contract cases](#stable-contract-cases) using public APIs
from packages restored in a temporary consumer project.
Layout brings in the matching Core package. The runner verifies that both
resolved package versions and both loaded assembly versions match the requested
version. Reports include package and fixture SHA-256 hashes, output hashes,
reader and SDK versions, and each case verdict.

## Published baseline

Use the SDK in [global.json](../../../global.json), Python 3.11 or later, and
the pinned pypdf wheel. From the repository root, activate a Python environment
with pip and use a new output directory for each run.

```sh
p=tests/integration/PreviewCompatibility
python3 -m pip install --only-binary=:all: --require-hashes -r "$p/requirements.txt"
python3 "$p/run.py" --version 0.1.0-alpha.1 --output artifacts/milestone-1/published
```

The report is `results.json`. A failing case exits nonzero. Strict pypdf
independently checks saved merge, table, and paragraph outputs. The published
run reopens its own outputs as the control for C10.

## Candidate

Download the verified [CI candidate archive](../../../CONTRIBUTING.md) to
`artifacts/milestone-1/candidate-feed` and check its `SHA256SUMS`. Set the
candidate version to the version in that archive before running:

```sh
(cd artifacts/milestone-1/candidate-feed && sha256sum -c SHA256SUMS)
python3 "$p/run.py" --version "$candidate_version" \
  --feed artifacts/milestone-1/candidate-feed \
  --baseline artifacts/milestone-1/published \
  --output artifacts/milestone-1/candidate
```

C10 reopens the original published merge, table, and paragraph PDFs after
verifying their hashes against the published run report. Regenerate a baseline
that predates the paragraph case. The other cases use the same inputs and assertions
for both package pairs. Use the two `results.json` files to compare outcomes
by case and mode. The candidate run uses the specified local feed for package
resolution.

## Binary upgrade

The published run archives the compiled consumer, its dependency manifest,
and its runtime configuration under `consumer-bin/` and records their
SHA-256 hashes. Use a fresh published run if the earlier report predates
this archive. Compare with a candidate in a new output directory:

```sh
python3 "$p/run.py" --version "$candidate_version" \
  --feed artifacts/milestone-1/candidate-feed \
  --baseline artifacts/milestone-1/published --binary-upgrade \
  --output artifacts/milestone-1/candidate-binary-upgrade
```

The regular run recompiles the same source against the candidate. The binary
check runs the archived application, with its original dependency manifest
and runtime configuration, beside the two DLLs from the candidate restore.
It verifies the loaded candidate versions and independently checks the saved
PDFs. Build, runtime, and case failures fail the command. Binary results and
assembly hashes are in `binary-upgrade/results.json` and the summary report.

## Stable contract cases

C06 also verifies that a copied-byte quota refusal during import preserves
the existing destination pages and appends none. The independent reader
checks the exact five-page merge after the successful retry.

| Case | Public workflow | Pass condition |
| --- | --- | --- |
| C11 | Open the MuPDF fixture with `OpenLazy` or `OpenLazyAsync`, then validate | Pre-canceled selected-page extraction propagates its token and preserves caller ownership. A subsequent lookup retrieves exact geometry and text from the last page. Validation returns the expected page count, geometry, and text for every page and leaves the source open. |
| C12 | Plan and emit a paragraph report, then save through Core | A one-page limit refuses with `ResourceLimitExceeded` and `MaxPages`. With two pages allowed, hard lines paginate three on the first page and two on the second. Strict pypdf checks the page dimensions and exact line order in both saved outputs. |

C11 uses the corresponding synchronous or asynchronous open, lookup, and
validation calls. Paragraph planning and emission are synchronous in both
modes. C12 exercises the sync and async font registration and save calls.

## Fixtures

- [classic.pdf](classic.pdf) was serialized by pypdf 7.4.2 as PDF 1.4 with a
  classic xref table. It copies the synthetic third page from the MuPDF
  embedded TrueType fixture and adds a 216 × 288 point blank page and a
  synthetic title. Regenerate into `artifacts/` with
  `python3 "$p/generate-classic-fixture.py" artifacts/classic.pdf`.
  The embedded ABeeZee font is covered by its [OFL](../../fixtures/I11/OFL.txt).
- The PDF 1.7 xref/object-stream input reuses the
  [MuPDF embedded TrueType fixture](../../fixtures/I08/mupdf-embedded-truetype.provenance.json).
- The deferred-validation case changes a single JPEG marker in memory using
  the [existing image fixture](../../fixtures/I08/mupdf-default-images.provenance.json).
  The checked-in input remains intact.
- The table uses the checked-in
  [ABeeZee static TrueType font](../../fixtures/I11/ABeeZee-Regular.ttf) under
  the [OFL](../../fixtures/I11/OFL.txt).

## Tagged source-test baseline

The [tagged CI run](https://github.com/leonibr/OpenNetPDF/actions/runs/52308839128)
has 2,395 passes and 186 skips in Core, and 2,322 passes and 18 skips in Web,
on each of Windows and Linux. The skips comprise 140 measurement or
source-evidence cases and 64 tagged-structure cases per OS.

```sh
gh run download 52308839128 -R leonibr/OpenNetPDF -p 'results-*' \
  -D artifacts/milestone-1/tagged-ci
python3 "$p/skip-inventory.py" artifacts/milestone-1/tagged-ci \
  --commit "$(git rev-parse 'v0.1.0-alpha.1^{}')" --ci-run 52308839128 \
  > artifacts/milestone-1/tagged-skip-inventory.json
```

The inventory retains each skipped case, reason, and count per suite and OS.
It records the tagged source-test baseline independently of the package case
reports.

## Skip dispositions

The [reviewed case inventory](reviewed-skips.json) records each case name and
count for both operating systems. The release workflow compares fresh TRX
results with this inventory. A skip added, removed, or assigned a different
category requires explicit review. Failing source tests or a drop in the pass
count also fail the check.

| Category | Cases per OS | Disposition and follow-up |
| --- | --- | --- |
| Measurement and source evidence | 140 Core | Defer the historical gate. The cases exercise the experiment collector, receipt and summary contracts. Tool commands remain in the source tree, but the historical capture and source-evidence setup has no verified release workflow. For the performance milestone, start with an isolated tooling run and move cases with reproducible fixtures and independently checked outcomes. |
| Tagged structure | 46 Core, 18 Web | Defer until the tagged-structure workflow is reviewed. Reopen cases when the structure-tree, parent-tree, and appearance relationships they assert can be validated after edit and save. Keep tagged editing outside the advertised preview scope. |

The candidate check runs all four code blocks directly from the
[workflow guide](../../../docs/guides/common-workflows.md), checks their console
output, and verifies the merge and table in strict pypdf. The candidate
archive job runs the binary upgrade and uploads both package comparisons and
the source test inventory.
