# Contributing

Start with the [repository contributor instructions](AGENTS.md). Folio Report Studio is maintained in its own repository. Keep the library and its samples independent of the Studio checkout.

See the [repository naming map](docs/naming.md) for project paths and package names.

Use the .NET SDK pinned in global.json and PowerShell 7. Run `pwsh ./release.ps1` from a clean checkout. It restores locked dependencies, builds OpenNetPdf.slnx, runs both test suites, packs Core and Layout and runs console examples using only the generated feed. It does not publish. Use an empty artifacts directory for each run.

GitHub Actions runs the same verification on Windows and Linux. When both jobs
pass, download `nuget-candidate-<commit>` from the workflow run. It contains the
Linux-built Core and Layout packages already exercised by the consumer checks,
plus `SHA256SUMS`. Run `sha256sum -c SHA256SUMS` in the extracted directory.
The workflow uses read-only repository access. Publication is a separate step
using the reviewed packages from the successful run.

Exercise public behavior with small licensed or synthetic fixtures. Cover failure and resource limits, preserve sync and async behavior, and update the shared Web sample and relevant guide. Keep Core dependency-free. Call out public API changes explicitly.

The test report lists skipped measurement and tagged structure cases separately. Those behaviors remain outside the preview. Historical measurement collection is unavailable in this source distribution.

## Publish with NuGet Trusted Publishing

The **Publish NuGet packages** workflow verifies a successful **Build and
test** run and uses the archived packages built by that run. Dispatch it from
`main` with the CI run ID and leave **Publish** unchecked for a dry run.

Once per NuGet.org owner account, create a Trusted Publishing policy for
`leonibr/OpenNetPDF`, workflow file `publish-nuget.yml`, and environment
`nuget`. Choose the owner for the two packages and grant new-package and
new-version publishing for the OpenNetPdf package prefix. In GitHub, set
`NUGET_USER` in the `nuget` environment to the NuGet.org profile name.
See [NuGet Trusted Publishing](https://learn.microsoft.com/en-us/nuget/nuget-org/trusted-publishing).

For publication, create the version tag on the verified CI commit after it is
part of `main`. Dispatch the same workflow with **Publish** checked.
The job obtains a short-lived credential, publishes Core and waits for it
to resolve before publishing Layout. If an upload succeeds but publication
stops, check both package IDs and versions on NuGet.org before retrying.
If Core is available and Layout has yet to be uploaded, use **Resume after Core**
with the same CI run ID. It compares the public Core payload with the CI package
before uploading Layout alone.

## Review public API changes

After a Release build, run `dotnet run --project tools/OpenNetPdf.Tools.ApiReview -c Release` at the
repository root. The tool reads both package assemblies with the pinned SDK's Roslyn
libraries. A removed signature prints with `-` and an added signature with `+`.
The release check fails for either, for duplicate entries or for missing classifications.

For an intentional change, use `dotnet run --project tools/OpenNetPdf.Tools.ApiReview -c Release -- --list`
to write unclassified signatures under `artifacts/`. Edit only the affected entries
in `api-baselines/OpenNetPdf.txt` or `api-baselines/OpenNetPdf.Layout.txt`. Keep overloads under their
declaring type and assign each entry S, E or I according to the
[public API review](docs/public-api-audit.md). Explain changes to support status and
consumer migration in the review. Update the corresponding XML member IDs and summaries
in `src/OpenNetPdf/OpenNetPdf.xml` or `src/OpenNetPdf.Layout/OpenNetPdf.Layout.xml`
for supported APIs, then rerun the check.

The release script treats build warnings as errors. It installs each local package in
a separate console project, checks for IntelliSense XML and runs the repository
quickstart and the four package examples. The preview example reads drawing.pdf from the preceding Core example.
