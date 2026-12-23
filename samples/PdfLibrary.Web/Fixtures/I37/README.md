# Original optional-content inventory fixtures

`create-layer-fixtures.py` authors bounded PDF 1.7 inputs directly. It computes
byte offsets without running a PDF parser, renderer or any library operation.
All text and drawing commands are original; no external assets are included.

`layers-inventory.pdf` has two distinct OCG objects with the same display name,
a default and alternate configuration, labeled Order, radio/locked hints, View,
Print, Language and Zoom usage, and an indirect OCMD with policy and VE. A page
Properties dictionary names the membership and one group. A balanced OC-marked
rectangle references the membership. Group metadata includes an inert future
dictionary; inventory does not execute it or equate names with identity. Three
usage applications distinguish omitted OCGs, explicit empty OCGs and one explicit
group. Both omitted and empty lists affect no groups; omission does not mean all.

`layers-missing-name.pdf` omits one required OCG Name for a narrow malformed-input
control. The valid fixture also supplies the group-cap control with a consumer
MaxOptionalContentGroups of one, rather than authoring hostile large inputs.

These are demo inputs. Visibility evaluation, extraction, rendering, native
preservation and diagnostics have not been tested or verified by generating them.

`layers-unknown-category.pdf` changes the specific-group View application's
category to an original future name. Initial mode, Print and the alternate
configuration must remain independently evaluable; affecting interactive View
is the narrow unsupported case. `layers-empty-unknown-category.pdf` puts the
future category on an omitted-target application instead, leaving the specific
View application known. Empty targets cannot cause that unsupported refusal.
The sample reports outcomes after closing the original document and source.
`layers-excluded-unknown-category.pdf` adds an alternate Design-intent
configuration whose unknown-category application targets only the View-only
first group. Its targets are wholly intent-excluded, so that application cannot
cause the unsupported refusal. The default and original alternate remain separate.
