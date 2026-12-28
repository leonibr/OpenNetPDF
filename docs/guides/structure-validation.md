# Source structure inspection sample

Open the shared Web sample at `/structure/validation`. It uses fixed in-memory PDF
fixtures and accepts no uploaded files or caller-provided PDF values.

The nested parent-backlink journey is available at:

`/structure/validation?handler=AggregateParentBacklinks&recipe=aggregate-parent-backlinks`

Its valid control returns a structure snapshot with no findings. The mismatch fixture
contains two nested structure elements whose `/P` references each point to a different
admitted element than the parent implied by `/K`. Inspection reports
`ElementParentMismatch` in element preorder, using `ExpectedElementIndex` for the
`/K` parent and `ActualElementIndex` for the referenced element. These indices are
local to that parsed snapshot; indirect object numbers and PDF content are not
returned.

The demo also shows a one-issue cap, strict `GetStructure` failure at the first
mismatch, and a later malformed `/P` value. The malformed value keeps the generic
`MalformedStructure` refusal and discards earlier partial findings. Missing, direct,
unresolved and non-element `/P` values remain generic failures. The reader only
reports these safe mismatches; it does not repair parent links or assess PDF/UA
conformance.

## Dangling indirect `/K` children

The `/structure/validation?handler=AggregateDanglingChildren&recipe=aggregate-dangling-children`
journey inspects fixed in-memory PDF bytes with indirect `/K` arrays. It reports
only a child item that is itself an indirect reference and whose bounded existing
resolver returns `Null`. Each `BrokenStructureChildReference` issue contains
`StructureParentElementIndex` (the snapshot-local preorder owner, or `null` for
the `/StructTreeRoot`) and `StructureChildIndex` (the zero-based ordinal in that
owner's `/K` sequence). A scalar `/K` item has ordinal zero; an indirect reference
to a resolved `/K` array itself does not affect child positions. Literal `Null`
children are ignored while still occupying their ordinal, and valid siblings
continue to be inspected. An unresolved reference stored directly as `/K` stays
on the generic fail-closed path because it cannot be distinguished safely from a
missing indirect `/K` container.

The sample shows multiple locations, a two-issue retention cap, and strict
`GetStructure` refusal at the first dangling reference. A later reference that
resolves to an unsupported non-null value returns only the generic
`MalformedStructure` issue and discards partial findings. Other resolution
errors, malformed references, non-null unsupported children and unsafe structure
profiles remain fail-closed. The diagnostic does not repair references or expose
object numbers, generations, raw values or document content. Its indices are
local to the parsed snapshot and do not establish accessibility or conformance.
