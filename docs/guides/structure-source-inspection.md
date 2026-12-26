# Source structure inspection

`PdfDocument.ValidateStructure` and `ValidateStructureAsync` wrap the existing
bounded structure-acquisition paths and leave `GetStructure` behavior unchanged.
They return a detached supported snapshot, the absent state, or fixed structure
diagnostics. Safely classifiable unsupported terminal-role and cyclic RoleMap
findings are aggregated first in structure-element preorder, followed by bounded
hierarchy-edge findings in `/K` traversal order, then page-content and
ordinary Form-stream MCID/MCR findings, then OBJR and other
ParentTree findings by numeric key and array index, then IDTree findings in
deterministic key order. Page
findings use ascending page index and marker traversal order; Form-stream findings
follow in bounded inventory order and marker traversal order. An unsafe or ambiguous relationship
discards earlier aggregate findings and returns only its fixed refusal:

```csharp
var inspection = await document.ValidateStructureAsync(cancellationToken);
if (inspection.Issues.Count != 0)
{
    Console.WriteLine($"Structure findings: {inspection.TotalIssueCount}; truncated: {inspection.IsTruncated}");
    foreach (var issue in inspection.Issues)
    {
        Console.WriteLine(issue.Code);
        if (issue.Code == "UnsupportedStructureRole" && issue.ExpectedElementIndex is int index)
            Console.WriteLine($"Unsupported role in structure element {index}.");
    }
}
else if (inspection.Structure is { } structure)
{
    var advisories = structure.ValidateSemantics(cancellationToken: cancellationToken);
}
else
{
    // No structure tree was present. This does not prove that all content is tagged.
}
```

The result has no validity, completeness, success or conformance Boolean.
`Issue` remains a source-compatible alias for the first retained issue;
`Issues`, `TotalIssueCount` and `IsTruncated` describe the bounded report. The
default `PdfOpenOptions.MaxStructureInspectionIssues` is 256 and must be positive.
The cap bounds retained issue storage, while existing structure work and storage
limits bound traversal and comparison. Issues contain fixed codes and optional
source offsets supplied by the parser. Page-content findings include their zero-based page index
and validated nonnegative MCID; ordinary Form-stream findings usually include the validated MCID and
withhold page and stream identity. `DuplicateObservedMarkedContentId` is the bounded exception:
it includes the executing page index, MCID and optional snapshot-local stream index. Tree-mapping findings may include bounded, snapshot-local
preorder element indices. Generic refusals leave location/index fields null.
The issue never contains PDF strings, ID bytes, object numbers or parser messages.

| Parser refusal | Stable issue code |
| --- | --- |
| Page-content MCID has no admitted association | `UnassociatedPageMarkedContent` (also includes zero-based `PageIndex` and `MarkedContentId`) |
| Page MCR has a valid inverse but no matching observed page marker | `UnobservedPageMcr` (also includes zero-based `PageIndex` and `MarkedContentId`) |
| Admitted ordinary Form-stream MCID has no matching MCR association | `UnassociatedStreamMarkedContent` (also includes validated `MarkedContentId`) |
| A valid MCID is observed more than once in admitted page content or an ordinary Form stream | `DuplicateObservedMarkedContentId` (includes the executing page index and MCID; ordinary Form streams also include the bounded source `StreamIndex`) |
| One admitted structure element repeats an MCR association for the same page or ordinary Form-stream MCID | `DuplicateSameOwnerMcrAssociation` (includes the owning snapshot-local `ExpectedElementIndex`, repeated `/K` `StructureChildIndex`, page and MCID; Form-stream cases also include `StreamIndex`) |
| A later admitted structure element repeats an existing page or ordinary Form-stream MCR key owned by another element | `DuplicateMcrAssociationAcrossOwners` (includes first-owner `ExpectedElementIndex`, repeated-owner `ActualElementIndex` and `StructureParentElementIndex`, repeated `/K` `StructureChildIndex`, page/MCID, and optional `StreamIndex`) |
| A direct or resolved String, Boolean or Name appears as a child of the admitted StructTreeRoot or StructElem `/K` sequence | `InvalidStructureChildValue` (includes only nullable owner `StructureParentElementIndex` and zero-based `StructureChildIndex`) |
| A direct null is a child of the admitted StructTreeRoot or StructElem `/K` sequence | `NullStructureChild` (includes only nullable owner `StructureParentElementIndex` and zero-based `StructureChildIndex`; an indirect reference resolving to null remains `BrokenStructureChildReference`) |
| A StructTreeRoot or StructElem `/K` child resolves to a dictionary with an unsupported `/Type` Name | `UnsupportedStructureChildProfile` (includes only nullable owner `StructureParentElementIndex` and zero-based `StructureChildIndex`; the type name and dictionary content are withheld) |
| An admitted `/MCR` child has a missing, null, non-integer, negative, or out-of-range `/MCID` | `InvalidMarkedContentReference` (includes only the owning `StructureParentElementIndex` and zero-based `StructureChildIndex`; the supplied value is withheld) |
| An admitted `/MCR` has a non-null, non-reference `/Pg` value or a present non-reference `/Stm` value (including null) | `InvalidMarkedContentReference` (includes only the owning `StructureParentElementIndex` and zero-based `StructureChildIndex`; the supplied value is withheld) |
| Admitted ordinary Form-stream MCR has a valid inverse but no marker observed in the actual invocation | `UnobservedStreamMcr` (also includes validated `MarkedContentId` and owning snapshot-local `ExpectedElementIndex`) |
| Page ParentTree slot references a different admitted element than the owning page MCR | `PageParentTreeElementMismatch` (also includes zero-based `PageIndex` and `MarkedContentId`) |
| Admitted page MCR has a valid page ParentTree array, but its MCID slot is null or beyond that array's length | `MissingPageParentTreeEntry` (also includes zero-based `PageIndex` and `MarkedContentId`) |
| Admitted stream-domain MCR has an admitted inverse array, but its MCID slot is null or beyond that array's length | `MissingStreamParentTreeEntry` (also includes validated `MarkedContentId` and owning snapshot-local `ExpectedElementIndex`) |
| Admitted stream-domain MCR has no inverse array in an otherwise admitted ParentTree | `MissingStreamParentTreeArray` (also includes validated `MarkedContentId` and owning snapshot-local `ExpectedElementIndex`) |
| Non-null stream ParentTree slot points to an admitted element without a matching stream MCR | `OrphanStreamParentTreeEntry` (also includes validated `MarkedContentId` and bounded target `ActualElementIndex`) |
| Stream ParentTree slot and admitted stream MCR reference different admitted elements | `StreamParentTreeElementMismatch` (also includes validated `MarkedContentId` and bounded expected/actual element indices) |
| Non-null page ParentTree slot references an admitted element but no admitted page MCR exists for that slot | `OrphanPageParentTreeEntry` (also includes zero-based `PageIndex` and `MarkedContentId`) |
| IDTree key matches one admitted element ID but its value references a different admitted element | `IdTreeElementMismatch` (also includes snapshot-local `ExpectedElementIndex` and `ActualElementIndex`) |
| IDTree key matches no admitted element ID, but its value references an admitted element | `IdTreeKeyWithoutElementId` (also includes the bounded target `ActualElementIndex`) |
| IDTree is absent while one or more unique admitted element IDs exist, or a present tree has fewer entries than admitted IDs and every existing key/value pair matches | `MissingIdTreeEntry` (also includes each safely classified missing element's snapshot-local `ExpectedElementIndex`; duplicate IDs use their first element index) |
| A matching IDTree key in an equal-cardinality tree references an admitted non-element or resolves indirectly to `Null`/a scalar | `IdTreeValueNotElement` (also includes only the matched element's snapshot-local `ExpectedElementIndex`) |
| An admitted structure element repeats an `/ID`, or an IDTree key repeats with the same admitted target | `DuplicateStructureIdentifier` (includes the first and repeated target element indices only) |
| Admitted OBJR scalar ParentTree value references a different admitted element than the OBJR owner | `ObjrParentTreeElementMismatch` (also includes snapshot-local `ExpectedElementIndex` and `ActualElementIndex`) |
| Admitted OBJR has no scalar entry in an otherwise admitted ParentTree | `MissingObjrParentTreeEntry` (also includes the owning snapshot-local `ExpectedElementIndex`) |
| Admitted integer `/ParentTreeNextKey` is not greater than the greatest admitted ParentTree domain key | `ParentTreeNextKeyNotGreaterThanExistingKey` (fixed code only; source value is not returned) |
| `MalformedInput` for feature `PDF-055` | `MalformedStructure` |
| Each admitted element with an unsupported terminal structure role or cyclic RoleMap resolution | `UnsupportedStructureRole` (also includes only that element's snapshot-local `ExpectedElementIndex`) |
| StructElem reached through root or nested `/K` has malformed `/P`, or `/P` resolves outside the admitted StructElem identity map | `BrokenStructureParentBacklink` (includes only the affected element's snapshot-local `ExpectedElementIndex`) |
| Integer MCID, MCR or OBJR directly in the resolved `StructTreeRoot /K` sequence | `RootStructureContentChild` (includes a null `StructureParentElementIndex` and the original zero-based `StructureChildIndex`) |
| A `/K` edge resolves to an indirect StructElem reference already visited in this hierarchy | `RepeatedStructureElementReference` (includes the first occurrence's `ExpectedElementIndex`, the repeated edge's nullable `StructureParentElementIndex`, and its zero-based `StructureChildIndex`) |
| Other `UnsupportedFeature` refusals for feature `PDF-055` | `UnsupportedStructureProfile` |

Generic refusals have null location fields. `UnsupportedStructureRole` reports
each safely resolved unsupported terminal role or cycle, in element preorder,
using only its already bounded index; it never returns role text or mapping
details. Inspection continues through independent structure relationships, but
if attribute validation would depend on an unresolved role, it returns a generic
refusal and discards the accumulated role findings. Malformed RoleMap entries,
wrong-typed values, and other role-map constraints remain generic refusals. This
specific diagnostic does not establish support for additional standard roles.
`RootStructureContentChild` reports only safely classifiable integer MCIDs and
`/Type /MCR` or `/Type /OBJR` dictionaries directly in the root child sequence.
The issue does not expose an MCID, dictionary contents, names or object identity.
Array ordinals include ignored null entries; a direct single child has ordinal
zero. Content items beneath a StructElem remain on their existing supported
paths. Unknown `/Type` names on resolved dictionaries report
`UnsupportedStructureChildProfile` with only the safe child coordinates; wrong-
typed `/Type` values and other unsupported shapes retain generic refusal behavior. Strict
`GetStructure` remains fail-closed, and any later unsafe input discards earlier
findings.

An admitted `/MCR` with an invalid `/MCID`, a direct non-reference, non-null `/Pg`,
or a present non-reference `/Stm` field reports `InvalidMarkedContentReference` using only the owning
element and child ordinal. Unresolved references and invalid `/StmOwn` ownership
semantics remain generic refusal cases.
`RepeatedStructureElementReference` is reported for repeated root children,
sibling references, references reached under another parent, and cycles to an
active ancestor. Its expected index identifies the first preorder occurrence;
its nullable parent and child index identify the repeated edge without exposing
the indirect reference. Inspection keeps the first occurrence and subtree and
does not traverse the repeated edge again. Distinct indirect identities remain
distinct even when their dictionaries match. Strict acquisition remains
fail-closed, and a later unsafe input discards earlier findings.
`BrokenStructureParentBacklink` reports a StructElem reached from the root or a
nested `/K` edge when `/P` is missing, direct (including direct `Null`), not an
indirect reference, dangling, points to a different object for a root child, or
resolves outside the admitted StructElem identity map. Its expected index identifies
the affected element reached from `/K`; the report does not expose the raw parent
value or target identity. A different valid admitted StructElem remains an
`ElementParentMismatch` for nested children. Strict acquisition still fails closed,
and a later unsafe element discards earlier accumulated findings.
These diagnostics cover only the listed relationship directions; they do not
enumerate every orphaned or untagged content case. Outside the explicit `/P`
backlink and IDTree target cases above, a non-null malformed or foreign slot,
reference outside the admitted structure-element map, absent page/stream mapping
or array, duplicate inverse or invalid key retains the generic refusal. Other
relationship directions and malformed tree structures are not classified by
these diagnostics. A
non-null admitted page slot without a matching page MCR is the one exact inverse
orphan reported by `OrphanPageParentTreeEntry`; it says nothing about actual page
content or intended ownership. The
IDTree finding reveals only bounded preorder indices, never ID bytes or PDF object
numbers. `IdTreeKeyWithoutElementId` does not identify the missing or intended ID;
it reports only the admitted target index. Unsorted keys, duplicate keys with
conflicting or unadmitted targets, malformed IDs/keys, and non-reference,
unresolved or foreign values retain their generic refusal. Safely admitted
duplicate element IDs and repeated keys with the same admitted target produce
`DuplicateStructureIdentifier`; the two indices identify the first and repeated
target, while identifier bytes remain private. `MissingIdTreeEntry` is limited to a lower-cardinality tree whose
existing entries all match their element IDs and owners; expected indices identify
each safely classifiable omitted ID in sorted order. Wrong-owner or unmatched
entries in an incomplete tree and over-count trees remain generic.
`IdTreeValueNotElement` applies only to equal-count trees when a matching key's
reference resolves to an admitted page, annotation/object, stream or structure
root, or resolves indirectly to `Null` or a scalar value. Non-reference,
unresolved, dictionary-valued unadmitted or otherwise ambiguous references retain
the generic refusal; the report does not reveal which non-element object was
referenced.
These IDTree findings describe only their exact relationships and do not
establish IDTree completeness.

For `ObjrParentTreeElementMismatch`, the expected index is the element owning
the admitted OBJR and the actual index is the element named by the scalar
ParentTree value. This object-domain finding is separate from page-array
ParentTree findings. Non-reference, unresolved/foreign, outside-map, or already
consumed inverse values remain generic; the issue exposes no object identity.
For `MissingStreamParentTreeEntry`, the expected index is the admitted stream
MCR's owning structure element and the MCID is its validated marked-content
identifier. It is emitted only when the corresponding stream inverse array was
admitted but that association still has no inverse. An absent ParentTree root or
stream array, malformed tree, invalid non-null slot, or foreign value retains the
generic refusal. The finding does not disclose stream or ParentTree key identity.

For `MissingStreamParentTreeArray`, the expected index is the admitted stream
MCR's owning element and the MCID is its validated identifier. It is emitted
only when the ParentTree root and its present entries are admitted but the MCR's
stream domain has no inverse array. An absent ParentTree root, malformed entry,
or stream domain without an MCR retains its existing refusal. The finding does
not disclose the stream or ParentTree key.

For `UnobservedStreamMcr`, the expected index is the stream MCR's owning element
and the MCID is its validated identifier. It is emitted only after the ordinary
Form stream was invoked once and traversed, with a valid inverse array but no
matching marker. Non-invoked or multiply invoked streams, appearance-owner
refusals, invalid inverse data and malformed content retain their existing
results. The finding does not disclose stream or ParentTree identity.

For `UnassociatedStreamMarkedContent`, the MCID is the validated identifier from
the admitted ordinary Form stream. It is emitted only after that stream's bounded
content traversal reaches a marker with no matching MCR association. The finding
does not disclose stream, object or ParentTree key identity. Other unsupported
stream profiles and malformed content retain their existing refusal.

For `OrphanStreamParentTreeEntry`, the MCID is the validated array index and the
actual element index is the admitted element referenced by that non-null slot.
It is emitted only when the stream domain and target element are admitted and no
matching stream MCR association exists. Null slots, invalid or foreign values,
and page-domain entries retain their existing behavior. The finding does not
identify the stream or ParentTree key.

For `StreamParentTreeElementMismatch`, the expected index is the admitted stream
MCR's owning element and the actual index is the admitted element referenced by
its ParentTree slot. The finding is emitted only after both targets and their
stream domain are admitted. Invalid, unresolved, foreign, page-domain and
malformed relationships retain their existing results. Stream and ParentTree
identities are not exposed.

For `MissingObjrParentTreeEntry`, the expected index is the admitted OBJR's
owning element. It is emitted only after the present ParentTree and its entries
have been admitted, when that target still has no inverse. An absent ParentTree
root, malformed tree, wrong-type/non-reference/unresolved/foreign value, or
present scalar that points to another admitted element keeps its existing
generic refusal or the separate `ObjrParentTreeElementMismatch` finding. This
bounded finding does not claim that the whole ParentTree is complete.

The listed page-content and ordinary Form-stream marker/MCR, ParentTree and IDTree
relationship findings are aggregated only when each relationship is independently
classifiable within the admitted profile. Repeated observed MCIDs in page content or
ordinary Form streams report `DuplicateObservedMarkedContentId` with the executing
page, MCID and, for a Form stream, its bounded `StreamIndex`; duplicate
appearance-stream MCIDs remain generic refusals. Repeated MCR associations are
reported for same-owner repeats and for repeats under another admitted structure
element, limited to the same page or ordinary Form-stream domain and MCID. The
cross-owner finding identifies the first and repeated owners and repeated `/K`
child ordinal; neither finding exposes source strings or object identity. Direct or
resolved String, Boolean and Name values in an admitted root/element `/K` sequence
report only the owner and child ordinal, never the scalar type, bytes or value. An admitted integer `/ParentTreeNextKey`
that does not advance past the greatest domain key reports the fixed
`ParentTreeNextKeyNotGreaterThanExistingKey` code only; wrong-type, negative and
out-of-range values remain generic. Role findings precede content findings;
content findings precede ParentTree findings, which precede IDTree findings.
ParentTree issues are ordered by numeric
key then array index (OBJR scalar issues use their numeric key). The cap retains
this deterministic prefix while `TotalIssueCount` remains
exact. If a later ParentTree or IDTree entry is malformed, duplicate, unresolved,
foreign, wrong-typed, over-counted or otherwise unsafe, the result contains only
the generic refusal; no earlier finding or partial snapshot escapes. Other
relationship diagnostics remain first-refusal reports. Resource-limit failures, cancellation, I/O,
disposal and unrelated failures propagate unchanged. Existing parser limits,
source ownership and cleanup behavior remain in force. `GetStructure` and
`GetStructureAsync` retain their strict first-failure behavior.

Successful acquisition can be followed by `PdfStructure.ValidateSemantics` for
the separate missing-language and Figure/Formula alternatives advisories. That
API still does not validate every structure relationship, prove all content is
tagged, assess reading order or certify PDF/UA. An absent tree, a successful
admission, or an empty advisory report is not a conformance judgment.

The shared Web journey at `/structure/validation` shows one fixed supported
source, one fixed unsupported profile, one page-content MCID without an admitted
association, one valid-inverse page MCR without a witnessed marker, one page
ParentTree slot pointing to the wrong admitted element, one null page slot with
an admitted array and a correct-slot control, one non-null page slot without an
MCR, a correct IDTree control, one IDTree entry pointing to the wrong admitted
element, one unmatched IDTree key pointing to an admitted element, one
lower-cardinality IDTree with otherwise matching entries and one IDTree value
pointing to an admitted page, a correct
OBJR scalar control, one OBJR scalar pointing to a different admitted element
and one admitted OBJR with no scalar entry. Its `aggregate-idtree` journey shows
a valid control, two ordered IDTree mismatches, exact count and truncation at a
one-issue cap, a later malformed-entry refusal that discards earlier findings,
and the unchanged strict `GetStructure` failure. Its `aggregate-duplicate-identifiers`
journey reports safe duplicate element `/ID` and IDTree-key conflicts using only
the first and repeated target indices; it also shows cap/truncation, a later-unsafe
discard, and the unchanged strict acquisition failure. Its
`aggregate-missing-idtree` journey reports every unique admitted element ID missing
from an absent IDTree, shows the deterministic capped prefix, and preserves strict
acquisition refusal. The no-ID/no-tree case remains valid. Its `aggregate-parenttree`
journey combines a page-array mismatch and missing OBJR inverse, shows the ordered
report and cap, then demonstrates a later unsafe-entry refusal discarding earlier
findings while strict `GetStructure` still fails. I66-123 extends this journey with
a valid next-key control, the fixed non-advancing-key code, an issue cap, and a
strict refusal while withholding the source value. The Form-stream sample at
`/structure/streams` shows unassociated and unobserved markers, missing stream
slots and arrays, orphan inverses and owner mismatches alongside their supported controls, and the
separate semantic-advisory flow. Source inspection does not accept uploaded PDFs
and does not claim comprehensive structure validation or PDF/UA conformance.
Scalar values at known page or Form-stream ParentTree keys report
`InvalidParentTreeValue` with only the domain index. Unrecognized keys, dictionaries,
object/OBJR mapping defects, and unsafe ParentTree/IDTree inputs retain generic refusal
behavior. The `/structure/validation` `aggregate-unsupported-roles` journey shows
an unsupported terminal role and a cycle, a supported control, preorder indices,
exact count/truncation, a later malformed IDTree value that discards the role
report, and unchanged strict `GetStructure` behavior.
The `aggregate-root-content-children` journey shows a supported StructElem
control alongside a direct root integer MCID, MCR and OBJR. It reports their
value-safe root ordinals, including an ignored null slot, shows truncation at a
two-issue cap, discards findings after a later unsafe root child, and preserves
strict `GetStructure` failure. It does not diagnose valid nested content items.
The `aggregate-repeated-structure-references` journey shows a valid control, one
repeated root edge with value-safe coordinates, strict first-failure behavior,
and a later unsafe child that discards the repeated-edge finding. The focused
Core cases also cover duplicate siblings, a repeated descendant under another
parent, an ancestor cycle, distinct equal dictionaries and issue truncation.
It accepts no uploaded PDFs. Verification remains deferred.
The `aggregate-broken-parent-backlinks` journey shows missing and direct
non-reference nested `/P` values, affected child indices, issue truncation, a
supported valid-parent control, strict refusal, and discard after a later unsafe
element. The neighboring `aggregate-parent-backlinks` journey continues to show
valid-target mismatches separately. It accepts no uploaded PDFs.
