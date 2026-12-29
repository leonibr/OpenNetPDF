# OpenNetPDF first public preview

Version **0.1.0-alpha.1** targets .NET 10. Start with the
[GitHub prerelease](https://github.com/leonibr/OpenNetPDF/releases/tag/v0.1.0-alpha.1),
[installation instructions](../README.md#install), or
[public gallery](https://leonibr.github.io/OpenNetPDF/examples/).
Unchecked items below record work that still needs separate verification.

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
- [x] Confirm access to the GitHub repository and verify its visibility, default branch, and public links.
- [x] Confirm the published Core and Layout package IDs and version, and match the public package payloads to the CI packages built from the release tag.
- [ ] Review tracked files and history for credentials, private data, generated output, large binaries and redistributable assets. Reconcile pending work separately. Include license notices and attribution for all published fonts, photographs and fixtures.
- [x] Enable [private vulnerability reporting](../SECURITY.md), check release permissions, and verify that issue templates discourage uploading confidential PDFs.
- [ ] Review branch protection settings.

## 2. Give developers one clear starting point

- [ ] Lead the [README](../README.md) with a report preview, a one-sentence description, supported .NET version, license, build status, and links to the gallery, packages and limits.
- [ ] Replace the blank-page introduction with a short example producing visible content. Keep the bounded input and output guidance linked nearby. Update the script that extracts README code if the example layout changes.
- [ ] Organize the guides around creating, opening, editing and paginating PDFs. Separate experimental features and development notes from supported workflows. Verify links from GitHub and from each package README.
- [x] Update the [changelog](../CHANGELOG.md) with the naming migration, metadata support, known limitations, upgrade instructions, and published preview links.

## 3. Build the public sample page

Use a static page suitable for GitHub Pages. Keep the existing Web application as the local developer catalog. The public page needs no upload endpoint or running server.

- [ ] Feature **The Grid at Dusk** and **How a Leaf Learns Summer** from the [report samples](../samples/OpenNetPdf.Samples.ReportSamples/README.md). Show a cover and interior spread, page count, file size, techniques, source and PDF download for each.
- [ ] Include a smaller copyable example and a Layout table spanning multiple pages. Give each a direct link to the versioned code and corresponding package.
- [ ] Reproduce each featured sample with the release packages from a clean consumer project. Flag any experimental dependencies or substitute a supported example. Verify licensed assets and remove machine-specific paths.
- [ ] Check mobile and desktop layout, keyboard navigation, alt text, contrast, PDF downloads and source links. Provide HTML descriptions for readers unable to preview a PDF.

## 4. Prepare the benchmark for publication

- [x] Use the [verified package comparison](benchmarks/README.md) for the preview. The report and tables label the archived SQLite and Native AOT experiments separately and record their source checksum.
- [ ] Rerun the public package cases from the release candidate. Record commit, OS, CPU, runtime, library versions, editions, fixture hashes, warmup, repetitions and validation checks. Record changes in workload or omitted cases. Separate exploratory builds from package results.
- [ ] Separate strict opening from deferred preview, existing-file delivery from generation, and one field from ordered rows. Explain differences in validation, native allocations, RSS growth, font embedding and evaluation limits. Compare only matching page counts.
- [ ] Show rank and units per metric, share ties, leave failures unranked and check highlights against the underlying data. Include a concise findings page and the limitations. Avoid a single overall winner.
- [ ] Publish a versioned PDF and text tables with reproducible commands. Credit the benchmark renderer separately from the OpenNetPDF-generated samples. Check links and page bounds and inspect the rendered pages.

## 5. Verify the NuGet packages

- [ ] Add matching package icons, project and source URLs, tags, versioned release notes and concise package-specific descriptions. Inspect the packed README, MIT license, third-party notices, XML documentation, repository commit and debugging information.
- [x] Verify the exact candidate passed the [Windows and Linux release jobs](https://github.com/leonibr/OpenNetPDF/actions/runs/52308839128). See the [preview release notes](guides/release-notes-0.1.0-alpha.1.md#known-limits) for skipped cases and scope.
- [ ] Verify Core has no NuGet dependencies and Layout resolves the matching Core version. Install from a fresh local feed and run the README, package examples and gallery examples with no source-tree references. Open the resulting files in an independent reader.
- [ ] Confirm the experimental build is excluded. Exercise published Native AOT consumers for any workflows advertised as AOT-compatible. Keep the Linux native package experiment separate.
- [ ] Produce one immutable set of release artifacts and checksums from the reviewed commit. Validate both archives and rehearse the release using a private or local feed.

## 6. Publish after approval

- [x] Confirm the commit, tag `v0.1.0-alpha.1`, package IDs, version, release notes and public destinations.
- [x] Verify clean installs of Core and Layout from NuGet.org and the extracted offline bundle. Run the chart and table examples and open the output with MuPDF.
- [x] Publish the GitHub prerelease and verify the signed-out downloads, checksums, gallery and badge links.
- [ ] Collect feedback for the next preview.
