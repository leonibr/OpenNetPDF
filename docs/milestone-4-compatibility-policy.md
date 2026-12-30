# OpenNetPDF stable compatibility policy

This is the proposed first stable contract for Core and Layout. Its supported
workflows and profiles are listed in the [support matrix](milestone-4-support-matrix.md).
The existing package documentation continues to describe the preview. Release
sign-off activates this policy for the selected stable version. The plan and
the [release procedure](../CONTRIBUTING.md) govern that decision.

## Releases and upgrades

- A stable patch preserves source and binary compatibility for supported
  APIs and profiles. It may correct behavior that contradicts the
  documented contract. Document the affected input, error or output when
  the correction is observable to consumers.
- A stable minor release can add supported APIs and profiles. Check source
  binding against existing calls, including named arguments, null and
  default literals, and overload choice. Exercise already-built consumers
  with candidate assemblies as well as recompiling their source.
- Make intentional breaking changes to supported behavior in a major
  release. Introduce a replacement before removal where feasible. Document
  the previous behavior, the migration path and the release that removes
  or changes it. Review any urgent exception explicitly with a migration
  or mitigation and a release note.
- Keep supported PDFs readable within their documented profiles. Compare
  page count, geometry, text order and metadata as applicable with the
  baseline. Promise byte identity only for an API that explicitly requires
  it. Treat a new refusal, changed resource default, changed ownership or
  exception behavior as an observable contract change.
- Document preview upgrades separately. A stable commitment takes effect
  only for the workflows and overloads explicitly included at stable
  release. The compatibility gate retains the published alpha.1
  source, compiled consumer and output fixtures as transition evidence.

## API dispositions

| Surface | Release decision |
| --- | --- |
| Supported inventory entries used in the matrix | Apply the compatibility policy within the specified workflow and resource profiles. Require a linked check for the relevant guarantee. |
| Public experimental APIs | Retain their current availability and classification. Keep them out of stable examples. Promotion needs a documented contract, scoped verification and review. This includes recovery, forward writing, tagged authoring and the existing security-sensitive experimental surfaces. Supported preview and lazy validation use the default null password. |
| `PdfException.ResourceLimit` and `PdfException.UnsupportedFeature` | Keep both public with their existing signatures for assembly compatibility. They remain implementation-only factories. Consumer examples use `PdfException` diagnostics and catch the error at the workflow boundary. |

Across supported operations, preserve caller ownership and documented
`LeaveOpen` behavior, cancellation and matching sync/async outcomes.
Publish completed saves from a separate destination and discard partial
output after failure. The [consumer guide](guides/r1-guide.md#streams-failure-and-host-boundaries)
documents the preview limits and ownership model underlying this contract.

## Platform, deployment and accessibility claims

- The packages target .NET 10. The candidate requires the Windows and Linux
  release jobs, plus the Linux source and binary package comparison.
  These checks support the exercised managed runtime workflows.
- The first stable contract excludes trimming and Native AOT guarantees.
  The [experimental AOT results](../tests/integration/DatabaseReports.ColdStart/README.md)
  exercise a separate research application. A future claim needs an actual
  published package consumer run for each advertised workflow and target.
- PDF accessibility conformance and end-to-end tagged authoring are outside
  the first stable contract. The
  [structure inspection guide](guides/structure-validation.md) documents
  parser-local relationship checks. The
  [semantic advisory guide](guides/structure-semantic-validation.md)
  documents checks of detached structure data.
  The [reviewed case inventory](../tests/integration/PreviewCompatibility/reviewed-skips.json)
  records the deferred tagged-structure tests. These checks do not exercise
  an accessibility verifier or assistive technology workflow.

## Evidence at sign-off

Record the source commit, package versions, archive hashes, OS and SDK,
supported workflows, test results and approved exceptions in the candidate
record. Run the [package gate](../tests/integration/PreviewCompatibility/README.md)
against the verified feed and review all changed outcomes. Review source,
binary and saved-output evidence together before approving the contract.
Release version selection and NuGet publication follow separate sign-off.

The milestone candidate uses the existing alpha.3 version. Before qualifying
an unsuffixed release, update the version selection in [release.ps1](../release.ps1)
to handle an empty suffix and rerun the release and package checks for the
chosen version. The replay from alpha.1 to alpha.3 exercises the shared
assembly version `0.1.0.0`. Verify assembly binding again if the chosen
release changes that identity. Refresh the package examples and versioned
installation instructions, including the lazy source lifetime stated in the
support matrix.
