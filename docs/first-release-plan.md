# OpenNetPDF first public preview

Proposed version **0.1.0-alpha.1** for .NET 10. The release should let a developer see a finished report, install the package, reproduce a small example and understand the limits before adopting it.

## What ships

| Deliverable | Scope |
| --- | --- |
| OpenNetPdf | Dependency-free Core for the [documented operations](guides/r1-guide.md), including metadata compatibility with the PDFsharp excerpt |
| OpenNetPdf.Layout | Paragraphs and paginated tables, with Core installed transitively |
| GitHub release | Versioned notes, sample PDFs, benchmark report, accessible results tables and checksums |
| Public sample page | Static gallery with previews, downloads and source links pinned to the release |

Keep Report Studio, HTML experiments, the specialized database writer and the native companion package outside the first NuGet release. Use the [first-release support decisions and member inventories](public-api-audit.md#first-release-support-decisions) to identify supported and experimental APIs. Describe support for each showcased feature individually.

## 1. Establish the release identity

- [x] Select `leonibr/OpenNetPDF` and update release links and package metadata. See the [naming map](naming.md#github-and-website).
- [ ] Confirm access to the GitHub repository and verify its visibility, default branch, and public links.
- [ ] Verify availability and publishing rights for both NuGet IDs, the author and owner accounts, and the proposed version. Check the release commit and tag against GitHub and the feeds.
- [ ] Review tracked files and history for credentials, private data, generated output, large binaries and redistributable assets. Reconcile pending work separately. Include license notices and attribution for all published fonts, photographs and fixtures.
- [ ] Check private vulnerability reporting, branch protections and release permissions. Add bug and feature templates that request synthetic reproductions and discourage uploading confidential PDFs.

## 2. Give developers one clear starting point

- [ ] Lead the [README](../README.md) with a report preview, a one-sentence description, supported .NET version, license, build status, and links to the gallery, packages and limits.
- [ ] Replace the blank-page introduction with a short example producing visible content. Keep the bounded input and output guidance linked nearby. Update the script that extracts README code if the example layout changes.
- [ ] Organize the guides around creating, opening, editing and paginating PDFs. Separate experimental features and development notes from supported workflows. Verify links from GitHub and from each package README.
- [ ] Update the [changelog](../CHANGELOG.md) with the naming migration, metadata support, known limitations and upgrade instructions. Retain the unpublished label until publishing succeeds.

## 3. Build the public sample page

Use a static page suitable for GitHub Pages. Keep the existing Web application as the local developer catalog. The public page needs no upload endpoint or running server.

- [ ] Feature **The Grid at Dusk** and **How a Leaf Learns Summer** from the [report samples](../samples/OpenNetPdf.Samples.ReportSamples/README.md). Show a cover and interior spread, page count, file size, techniques, source and PDF download for each.
- [ ] Include a smaller copyable example and a Layout table spanning multiple pages. Give each a direct link to the versioned code and corresponding package.
- [ ] Reproduce each featured sample with the release packages from a clean consumer project. Flag any experimental dependencies or substitute a supported example. Verify licensed assets and remove machine-specific paths.
- [ ] Check mobile and desktop layout, keyboard navigation, alt text, contrast, PDF downloads and source links. Provide HTML descriptions for readers unable to preview a PDF.

## 4. Prepare the benchmark for publication

- [ ] Start with the [matched comparison](../tests/integration/DocumentComparison/README.md) and [ranked PDF generator](../tests/integration/DatabaseReports/README.md#ranked-comparison-pdf). The current PDF combines historical runs, a metadata retest and a separate native lab. Treat it as a draft.
- [ ] Rerun the public package cases from the release candidate. Record commit, OS, CPU, runtime, library versions, editions, fixture hashes, warmup, repetitions and validation checks. Record changes in workload or omitted cases. Separate exploratory builds from package results.
- [ ] Separate strict opening from deferred preview, existing-file delivery from generation, and one field from ordered rows. Explain differences in validation, native allocations, RSS growth, font embedding and evaluation limits. Compare only matching page counts.
- [ ] Show rank and units per metric, share ties, leave failures unranked and check highlights against the underlying data. Include a concise findings page and the limitations. Avoid a single overall winner.
- [ ] Publish a versioned PDF and text tables with reproducible commands. Credit the benchmark renderer separately from the OpenNetPDF-generated samples. Check links and page bounds and inspect the rendered pages.

## 5. Verify the NuGet packages

- [ ] Add matching package icons, project and source URLs, tags, versioned release notes and concise package-specific descriptions. Inspect the packed README, MIT license, third-party notices, XML documentation, repository commit and debugging information.
- [ ] Run `pwsh ./release.ps1` from a clean checkout with the pinned SDK and PowerShell 7. Require the existing Windows and Linux CI jobs to pass for the exact candidate. Inspect API changes, warnings and skipped-test reasons against the promised scope.
- [ ] Verify Core has no NuGet dependencies and Layout resolves the matching Core version. Install from a fresh local feed and run the README, package examples and gallery examples with no source-tree references. Open the resulting files in an independent reader.
- [ ] Confirm the experimental build is excluded. Exercise published Native AOT consumers for any workflows advertised as AOT-compatible. Keep the Linux native package experiment separate.
- [ ] Produce one immutable set of release artifacts and checksums from the reviewed commit. Validate both archives and rehearse the release using a private or local feed.

## 6. Publish after approval

- [ ] Confirm the commit, tag `v0.1.0-alpha.1`, package IDs, version, release notes and public destinations. Keep publishing separate from ordinary push and pull-request verification.
- [ ] Publish the verified Core package, confirm it resolves, then publish Layout. Verify clean installs of both from NuGet.org. If a partial release occurs, pause and inspect feed state before retrying. Use a new version for changed binaries.
- [ ] Publish the GitHub prerelease, gallery and downloadable assets. Verify the public links, installation commands and package badges in a fresh session. Record any known issues and collect feedback for the next preview.
