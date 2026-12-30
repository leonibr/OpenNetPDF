# Milestone 1 · Harden the supported workflows

**Baseline** · Published `OpenNetPdf` and `OpenNetPdf.Layout` `0.1.0-alpha.1`, built from tag `v0.1.0-alpha.1`.

**Deliverable** · A verified next-preview candidate, a repeatable package compatibility suite, runnable workflow guides, and a reviewed skip inventory.

The [preview guide](guides/r1-guide.md) and [public API inventory](public-api-audit.md) define the contract. This milestone covers correctness and usability of those workflows. The roadmap schedules large-document performance and database streaming separately. Publication follows the existing release process after candidate sign-off.

## Work order and exit criteria

| Step | Work and deliverables | Exit criteria |
| --- | --- | --- |
| 1. Freeze the initial cases and capture the source baseline | Map each case below to its fixture, supported API, expected outcome and existing coverage. At tag `v0.1.0-alpha.1`, capture Core and Web TRX results by test case on Windows and Linux, including parameterized results. | The required case list and expected outcomes are reviewable. Test results identify the tag, OS and SDK. |
| 2. Build the package suite and record the published baseline | Add or extend a public-API consumer runner and fixture manifest. Run all required cases on the published packages before changing library code. The source-suite TRX and package behavior reports are separate evidence. | Every required case produces a verdict on the published package pair. Differences from the documented contract are recorded before fixes. |
| 3. Harden workflows and guides | Fix confirmed gaps within the supported profile. Link runnable preview and validation, extraction, merge, and table examples from the common-task index. Exercise the exact examples readers will copy. | Candidate passes the compatibility matrix, and every guide example runs using restored packages alone. The output checks described below pass. |
| 4. Resolve skip dispositions | Inventory the historical measurement and source-evidence cases separately from tagged structure. Start this review after capturing baseline TRX results and run it alongside the compatibility work. | Each observed skipped case has a disposition, rationale, and follow-up where needed. The candidate has no unexplained skipped or missing tests. |
| 5. Review the candidate | Review package versioning, API compatibility, evidence, docs, and limitations. Build and test the exact candidate commit on Windows and Linux using the existing workflow. | Both CI jobs pass. The archived packages and hashes match the candidate tested by the consumer runner. The release notes link to reproducible checks and explain remaining limitations. |

## Compatibility matrix

Assertions apply to the documented subset of unencrypted PDFs. Include sync and
async public entry points wherever the same operation exposes both.

| Case | Scenario | Required result |
| --- | --- | --- |
| C01 | Open a pypdf classic-xref PDF 1.4 input | Exact page count, fixture-defined geometry, known Document Info, content-order text, and literal search match. |
| C02 | Open a MuPDF xref/object-stream PDF 1.7 input | Exact page count, geometry, and content-order text. Check Info fields where the input supplies them through the documented trailer contract. |
| C03 | Refuse an input over a documented read or extraction budget | Match the existing exception type, diagnostic code, and budget name. |
| C04 | Preview and validate | Provisional page count and geometry agree with strict open. The caller-owned seekable input stays available through validation. |
| C05 | Refuse content during validation | A fixture with valid geometry can be previewed. Strict open and validation give the documented refusal when they check its content. |
| C06 | Merge and save from two distinguishable inputs | Reorder and duplicate selected pages. Verify exact page count and order in an independent reader using per-page geometry and text labels. Assert metadata where the import contract preserves it. |
| C07 | Cancel or exceed a save quota | Check cancel and quota outcomes, caller-owned stream lifetime, and that the consumer discards incomplete output. |
| C08 | Paginate a fixed table dataset | Verify page count, repeated headings, all rows in order, and page numbering. |
| C09 | Exceed the table row or page budget | Verify the documented refusal. |
| C10 | Reopen files produced by the published packages | Save the baseline merge and paginated report once using `0.1.0-alpha.1`. Verify both the published and candidate readers recover the same expected page geometry and text. |

Record each sync or async variant under its case ID. The candidate gate
requires a passing result for every required variant of C01–C10, zero
supported regressions, zero unexplained differences, and zero unclassified
skips. Keep the original published-package results when they reveal a gap.

Start with the fixtures and independent checks described in the
[published release notes](guides/release-notes-0.1.0-alpha.1.md#independent-checks-on-linux-x64).
Review the existing [I08 producer fixtures](../tests/fixtures/I08) before
generating new inputs. Reuse [DocumentPreviewTests](../tests/OpenNetPdf.Tests.Core/DocumentPreviewTests.cs)
and [SaveBoundaryTests](../tests/OpenNetPdf.Tests.Core/SaveBoundaryTests.cs)
for detailed failure coverage. Use PdfPig, already in the test project, for
structural assertions where it can read the output. Pin pypdf or MuPDF when a
case needs an additional parser or renderer. For text, assert expected content
and order. For geometry, check points at a documented precision. Use rendered
comparisons only where visual preservation is the assertion, under a pinned
renderer and configuration. Derive expected values from the fixture inputs
and check them with a tool independent of the producer. Use strict parsing
where available and fail on repaired output. Document pinned readers for the
Linux verification run. Required checks fail if the tools are missing and run
offline once their dependencies are restored.

Each new fixture needs provenance, producer version, generation instructions,
license or synthetic origin, SHA-256, and expected results. Reuse existing
fixtures that already exercise the claimed profile. Check in only small,
reviewed inputs and have the runner verify their hashes. Keep generated PDFs,
renders, and reports under `artifacts/`.

## Package and release evidence

- Use versioned `PackageReference` entries in the consumer runner. Restore the
  baseline from NuGet.org and the candidate from the verified CI archive. Use
  separate empty NuGet caches, a NuGet config with one explicit source per run,
  and consumer projects outside the source tree. Test Layout with the matching
  Core version for each preview. Record package hashes, resolved dependencies,
  loaded assembly informational versions, fixture hashes, tools, and commit
  identifiers. Write comparable JSON per case with the expected and actual
  outcomes and the verdict.
- Compile and run the public guide examples for preview and validation,
  extraction, merging, and pagination. Tie their output to the same
  assertions used by C01–C09. Extend the existing package verification where
  practical and document the stricter comparison entry point.
- Classify each difference as a supported regression, pre-existing contract
  gap, intentional fix, unsupported input, or fixture/reader issue. Reproduce
  disputed results with a second reader or a reference assertion. A supported
  regression blocks the candidate. An intentional change needs a regression
  test and a release-note entry. A pre-existing gap in a required scenario
  needs a fix or an explicit maintainer decision on the scope before sign-off.
- Agree on the next prerelease version before final packaging. Review both
  package projects, versioned dependency and lockfile entries, and the version
  assumptions in [release.ps1](../release.ps1). Keep the published baseline
  available for comparison. If public signatures or classifications change,
  follow the API inventory, XML docs, and compatibility workflow in
  [CONTRIBUTING.md](../CONTRIBUTING.md).
- Download `nuget-candidate-<commit>` after both CI jobs pass, run
  `sha256sum -c SHA256SUMS`, and run the package comparison and guide examples
  using those archives. Record the candidate version, commit, CI run, artifact
  hashes, case comparison, and skip reconciliation together.

## Skip review and support decisions

Start with the historical 140 measurement or source-evidence skips and 64
paused tagged-structure skips in the
[release notes](guides/release-notes-0.1.0-alpha.1.md#known-limits). Reconcile
those historical counts with actual baseline discovery. For each case or
parameterized group, record the suite, test identifier, discovered case count,
current reason, disposition, and evidence or follow-up. Compare baseline and
candidate case IDs and counts per OS. Any newly skipped or missing case needs
an explicit disposition at candidate review.

- **Restore to the release suite** when the case asserts supported product
  behavior and its inputs and results are reproducible.
- **Move to tooling** when the measurement or source evidence has reproducible
  inputs and a documented standalone command. Preserve any separate correctness
  assertions in the release suite. Record where the relocated check will run.
- **Keep deferred** when the fixture is unavailable or tagged behavior remains
  outside the supported contract. Record what evidence would reopen the case.

Record whether simple opacity or TrimBox and BleedBox behavior merits a
follow-up. Defer promotion by default. A follow-up needs consumer demand, a
precise supported surface, independent output and failure evidence, inventory
and docs updates, and a maintainer decision.

## Release risks

| Risk | Decision or control |
| --- | --- |
| A tolerance or repair hides malformed output | Use a strict structural check and stop on repair. Record any renderer-specific comparison separately from structural assertions. |
| A build uses a cached or mismatched package | Compare archive hashes and resolved assemblies before starting cases. Fail on a mismatched Core/Layout pair. |
| A case exposes a larger unsupported profile | Reproduce it in the smallest fixture. Escalate contract changes for a maintainer decision before expanding the implementation. |
| A platform quietly loses coverage | Compare required case verdicts and TRX counts per OS. Treat missing required results as a failed gate. |

## Verification commands

Run these commands from the repository root with the SDK in `global.json`.

```sh
dotnet test -c Release tests/OpenNetPdf.Tests.Core
dotnet test -c Release tests/OpenNetPdf.Tests.Web
dotnet test OpenNetPdf.slnx -c Release
# Run release verification in a clean checkout with a fresh artifacts directory.
pwsh ./release.ps1
```

Keep the package comparison command in the Core test README when the runner
lands. If a Web route changes, exercise the actual route and affected response
behavior, including filename, media type, bytes, and cleanup where applicable.
Keep the final review tied to the exact archived packages and record unresolved
issues against the affected contracts.
