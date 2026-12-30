# Milestone 4 · Define the stable release contract

Produce a reviewed support matrix, compatibility policy, and release evidence
for OpenNetPDF Core and Layout. Consumers should be able to determine whether
their workflow is supported, which inputs qualify, and what behavior they can
rely on when upgrading. Completing this milestone records a release-readiness
decision. Versioning and publication require separate sign-off.

## Baselines

- Use `0.1.0-alpha.1` as the published compatibility baseline in the existing
  [package gate](../tests/integration/PreviewCompatibility/README.md). Use the
  verified `0.1.0-alpha.3` packages from milestone two as an additional baseline
  for behavior already exercised in previews. Record each package's identity,
  source commit, archive hash, and role in the comparison.
- Start from the [Core inventory](../api-baselines/OpenNetPdf.txt),
  [Layout inventory](../api-baselines/OpenNetPdf.Layout.txt), and
  [public API review](public-api-audit.md). The inventories classify individual
  overloads, options and enum values. The feature guides provide context
  for documenting the supported subset.
- Carry forward the [milestone three delivery and generation evidence](milestone-3-results.md).
  Use the staged SQLite report as a sample of the public save contract. Keep
  the forward writer experimental while a separate matched study and consumer
  requirement are pending.

## Work and deliverables

| Order | Work | Evidence required to finish |
| --- | --- | --- |
| 1 | Map the support boundary. Reconcile the API inventories, XML docs, package docs and consumer guides. Cover strict open, provisional geometry and text, extraction, authoring, page assembly, saving, and Core-backed Layout pagination. | Each supported workflow identifies public entry points, relevant overloads and defaults, supported PDF producer/resource profiles, limitations, and a reproducible fixture or test. Consumer examples use the same contract. |
| 2 | Draft the compatibility policy. Define the supported framework and platform claims, versioning and deprecation rules, and expectations for existing binaries, source, and PDFs. Record a disposition for experimental and implementation-only APIs that ship today. | Review named arguments, overload resolution, defaults, exceptions, ownership and `leaveOpen`, cancellation, resource limits, and sync/async behavior where applicable. Every intentional incompatibility has a migration note and a reviewer decision. |
| 3 | Close the highest-impact evidence gaps. Extend the existing package and source checks only where a proposed guarantee lacks coverage. | Exercise candidate packages from an isolated feed. Compile existing consumer source against the candidate and run a representative consumer binary built against the published baseline with candidate assemblies. Open saved fixtures and compare the documented outcomes with an independent reader. Exercise provisional-to-strict validation, cancellation and incomplete-output handling through the relevant public routes. |
| 4 | Review accessibility and deployment claims. Check the status of tagged-document workflows and any accessibility claims in the public docs. Inventory trimming and Native AOT claims by workflow and platform. | Record scoped accessibility evidence with the fixture, verifier, and what it checks. Keep conformance claims outside the release contract until directly verified. For each advertised AOT workflow, publish and execute a consumer against the candidate packages for the claimed target. Existing AOT experiments can inform the test setup. |
| 5 | Verify the exact candidate and review the release decision. | Windows and Linux release verification passes on the candidate commit. Archive the Core and Layout packages, SHA-256 manifest, release and compatibility results, and any scoped deployment evidence. Reviewers verify the contract against the results and record a disposition for each blocking finding before release sign-off. |

## First implementation slice

The [support matrix](milestone-4-support-matrix.md) and
[compatibility policy](milestone-4-compatibility-policy.md) record the
proposed scope, evidence, and upgrade rules for review.

Run the existing API review and package compatibility checks. Use their
results to build the first support matrix for strict/deferred open, text
extraction, authoring/save and Layout pagination. For each row, capture the
entry point, input and resource profile, guarantee, evidence link and gap.
Start with gaps that could change a support decision. Review producer and
resource profiles separately so a result for one fixture stays scoped to its
PDF version, features and resources.

Keep security-sensitive workflows on their existing experimental support
boundary. Any proposal to promote one requires its own review. Treat public
implementation-only factories as a compatibility decision, including any
consumers or packages that already reference them. Record the reason and
migration implications before changing the shipped surface.

## Verification and closeout

From a clean checkout, build the package assemblies before running the API
inventory tool.

```sh
dotnet build src/OpenNetPdf.Layout -c Release
dotnet run --project tools/OpenNetPdf.Tools.ApiReview -c Release
dotnet test OpenNetPdf.slnx -c Release
```

Use the release procedure in [CONTRIBUTING.md](../CONTRIBUTING.md) and run the
[CI package compatibility gate](../.github/workflows/ci.yml) for the exact
candidate. Recheck the [SQLite report routes](../samples/OpenNetPdf.Samples.SqliteReports/README.md#check-the-routes)
when a save or delivery guarantee changes. Record known exceptions and
remaining experimental workflows with an explicit support disposition.

The milestone passes when every proposed support row has passing evidence
for its stated scope, every intentional compatibility exception has an
approved disposition, and independent review has resolved the release
blockers. If the evidence is insufficient, narrow the proposed guarantee
or keep the release decision open with the specific missing check.

## Closeout

Milestone 4 is complete. The [support matrix](milestone-4-support-matrix.md)
and [compatibility policy](milestone-4-compatibility-policy.md) define the
proposed first stable contract. The verification candidate is
`35015690c3c393a9bd84cdd1f8c86786a2536137` at the existing alpha.3 version.
The [hosted results](milestone-4-support-matrix.md#reviewed-candidate-evidence)
cover Windows and Linux release verification and both package upgrade paths.

Astra reviewed the contract first. The revision corrected the caller-owned
source lifetime through disposal of the validated document and added a
package case checking the destination after an import quota refusal. Fable
then reviewed the revision and conditioned approval on the exact hosted run.
That run passed. The contract records the tested quota boundary and the
shared assembly version used in binary replay. No release version was
selected. Qualifying the chosen stable version and publishing the packages
require separate sign-off.
