# Logical structure foundation

I46-01 is **implemented — verification deferred**. Actual page-associated source
admission, reader/builder inventory, element/MCID authoring, canonical import,
sync/async save and bounded page/revision lifecycle are integrated with the Web
journeys. This does not establish accessibility or interoperability.

The shared Web route is `/structure/foundation`, with forty-three original journeys and
eight narrow refusal controls. No request, build, test or output check has run.

## Authoring contract

Callers supply logical relationships and meaningful language/alternative text.
The library does not recover meaning from painted coordinates or invent tags.
The settled API records actual marked-content sequences for explicit elements:

```csharp
var document = builder.AddStructureElement(
    new("Document") { Language = "en-GB" }, null, token);
var paragraph = builder.AddStructureElement(new("P"), document, token);
page.BeginStructure(paragraph, token);
page.DrawText(ownedFont, "A caller-authored paragraph", 36, 700, 12, token);
page.EndStructure(token);
```

The target page/font belong to the same builder. Each root requires explicit
language; children may override it. Figure requires caller-supplied alternate
description. Initial authoring and role edits accept the complete standard-role
name set already recognized by the reader, including structural, list, table,
quote, code, ruby and annotation roles. `SetStructureRoleMap` can install a direct
custom-name-to-standard mapping once on an owned structure with an empty map;
mapped names are then valid for element authoring and role edits. The `custom-roles`
journey maps `AMParagraph` to `P`, changes a live paragraph and authors a second
custom-role paragraph, reporting stored and resolved roles. Mapping replacement,
removal and authoring chains are
unsupported. `Form` remains creation-only and `Figure` requires non-whitespace
alternate text. Role names do not validate semantic parent/child conventions. The
`standard-roles` journey demonstrates marked-content `Quote` and `Code` under a
caller-authored `BlockQuote`.
Sequences must balance and structural content items cannot
nest; hierarchy comes from the element tree. Ordinary OC/ActualText nesting
retains its separate semantics and must not cross sequence boundaries.

`SetStructureDocumentLanguage(language, cancellationToken)` sets the catalog
document language independently of element-level `Language`. It requires an
existing authored or imported structure state and replaces only the document
language. The bounded accepted syntax is ASCII alphanumeric subtags of 1–8
characters joined by single hyphens; this is not complete BCP 47 validation or
normalization. Invalid input, cancellation or a resource-limit failure leaves
the prior language unchanged. The `document-language` Web journey reports the
before/after and reopened values, including the unchanged `en-GB` root element
language beside the new `fr-CA` document language.
`ClearStructureDocumentLanguage(cancellationToken)` clears only catalog `/Lang`
on an existing structure state. It preserves element-level language and the
structure tree; clearing an already absent value is an idempotent no-op after the
normal cancellation check. The `document-language-clear` journey sets and then
clears `fr-CA`, and its reopened snapshot shows a null document language alongside
the unchanged `en-GB` root element language.
`SetStructureElementLanguage(element, language, cancellationToken)` updates one
live authored element's language without changing catalog language or other
elements. It accepts the established bounded language syntax and replaces only
the selected element metadata. `ClearStructureElementLanguage(element,
cancellationToken)` clears a non-root authored element's language; root language
remains required and imported-only nodes cannot be edited. The `element-language`
journey sets catalog language to `fr-CA`, then sets one paragraph to `es-MX`; the
`element-language-clear` journey shows and clears a paragraph override. Both reopened
snapshots report language values independently.
`SetStructureMarkInfo(marked, suspects, userProperties, cancellationToken)` records
the caller's MarkInfo claims on an existing structure state; passing all nulls
clears them. This is stored metadata, not a structural validation or PDF/UA result.
The `mark-info` journey records `true/false/false` after authoring and reports the
reopened values. A later structure mutation downgrades a `Marked=true` claim to
false while preserving the other supplied flags.
`SetStructureElementAlternateDescription(element, description, cancellationToken)`
updates only a live authored element's `/Alt`. A Figure requires a non-whitespace
valid Unicode description; other roles accept any valid Unicode scalar sequence,
including empty and whitespace-only strings. It does not judge semantic quality.
`ClearStructureElementAlternateDescription(element, cancellationToken)` clears
that field on any live authored element; clearing an already-empty value is a
no-op. Neither operation edits imported-only nodes or infers semantic text. The
`figure-description` journeys replace/clear the original Figure wording, while
`element-alt-set` and `element-alt-clear` demonstrate the paragraph case; each
reports before/after and reopened observations.

`SetStructureElementActualText(element, actualText, cancellationToken)` and
`ClearStructureElementActualText(element, cancellationToken)` edit only a live
authored element's replacement text. The setter accepts every valid Unicode scalar
sequence, including empty or whitespace-only strings, matching initial structure
authoring. An empty string is present metadata and remains distinct from clearing
the value to null. These APIs do not edit `/Alt` or claim semantic correctness. The
`actual-text-set` and `actual-text-clear` journeys show before/after and reopened
observations.

`SetStructureElementExpandedText(element, expandedText, cancellationToken)` and
`ClearStructureElementExpandedText(element, cancellationToken)` edit only a live
authored element's expanded-text metadata. As with initial structure authoring, a
valid Unicode string may be empty or whitespace-only; an empty value remains
distinct from a cleared value. Neither API edits `/Alt` or `/ActualText`, and the
caller is responsible for semantic meaning. The `expanded-text-set` and
`expanded-text-clear` journeys report before/after and reopened observations.

`SetStructureElementTitle(element, title, cancellationToken)` and
`ClearStructureElementTitle(element, cancellationToken)` edit only a live
authored element's title. Valid Unicode strings may be empty or whitespace-only;
an empty title remains distinct from clearing the value. The `title-set` and
`title-clear` journeys report before/after and reopened observations.

`MoveStructureElementBefore(element, beforeElement, cancellationToken)` changes
logical K order for two live authored siblings, including root siblings. It keeps
their parent, handles, subtrees and content associations; cross-parent movement is
not supported. The `element-order` journey moves the second paragraph before the
first while leaving their visual page positions unchanged.

`SetStructureElementRole(element, role, cancellationToken)` changes the stored
role of a live authored element. Direct marked-content K items are supported: the
matching BDC marker roles on their owning pages or recorded structure streams are
updated with `/S`, preserving MCIDs and painted content. A direct whole-object K
item remains unsupported. The selected authoring role allow-list applies, `Form`
remains creation-only, and changing to `Figure` requires existing non-whitespace
alternate text. The `role-set` journey changes the root from `Document` to `Part`;
`role-set-content` changes an MCID-bearing paragraph from `P` to `Span` and reports
the before, after and reopened structure snapshots. `MoveStructureElementToParent`
moves a live authored subtree under another live authored parent or to the root
sequence; the `element-reparent` journey moves the first paragraph beneath an
authored `Div` and reports its before, after and reopened hierarchy. The move keeps
content associations and subtree order, updates affected attribute revisions, and
requires an explicit language before a node can become a root. Local metadata is
preserved, while inherited language or attributes can change with the new parent;
callers supply any needed local overrides.

Initial authoring and role edits support the standard list roles `L`, `LI`, `Lbl`
and `LBody`. The `list-structure` journey records a caller-authored label and body
as actual marked content under one list item. The library stores the supplied
hierarchy; it does not enforce every list-child convention or infer that arbitrary
content is a valid list.

Table element roles are supported for both authoring and role edits. The
`PdfStructureElementDefinition.TableScope` property sets `/Scope` on a newly
authored `TH` to `Row`, `Column`, or `Both`; other roles and invalid enum values
are rejected before publication. A scoped `TH` cannot be changed to another role.
The `TableHeaders` property supplies exact IDs of previously authored `TH`
elements on a new `TD`; missing, repeated or non-header IDs are rejected before
publication. `SetStructureElementTableHeaders` and
`ClearStructureElementTableHeaders` apply the same exact-ID rules to live authored
`TD` edits; referenced IDs cannot be changed or cleared, and a referenced `TD`
cannot be changed to another role. `RowSpan` and `ColumnSpan` author positive
`/RowSpan` and `/ColSpan` values on TH/TD cells; invalid values and use on other
roles are rejected. Cells carrying table attributes cannot change to a role that
would orphan those attributes. The `table-structure` journey records two column
scopes and header IDs, then references each header from a marked data cell; reopened
`HeaderElementIndices` reports both resolved targets.
`PdfStructureElementDefinition.TableSummary` writes an optional caller-supplied
Unicode `/Summary` only on a newly authored `Table`; null omits it, while an empty
string remains present. The text is charged to the existing structure node,
text-byte and storage limits. A Table with a summary cannot change to another role.
The journey reports the summary before and after reopen. This does not infer table
meaning, validate the grid or claim PDF/UA conformance; callers supply the summary
and cell semantics. The `table-summary-edit` journey replaces a Table summary, then
clears it and reports both the intermediate and reopened final value.
`SetStructureElementTableSummary` and `ClearStructureElementTableSummary` operate on
live authored Table handles only. Set accepts valid Unicode, including an empty
string; clear is an idempotent no-op when the value is absent. Both preserve other
Table attributes, enforce the structure node/text/storage budgets, and invalidate
the cached snapshot after a change.

`SetStructureElementTableHeaders` and `ClearStructureElementTableHeaders` update
`/Headers` on one live authored `TD`. Each replacement ID must resolve exactly to a
live authored `TH` with an ID, and repeated IDs are refused. The setter copies
caller-owned ID bytes and preserves `/RowSpan`, `/ColSpan`, and other Table
properties. Both operations enforce the existing structure node, text, work and
storage budgets, publish atomically, and invalidate the cached snapshot after a
change; clearing an absent value is a no-op. The `table-headers-edit` journey
records a single-ID set, a two-ID replacement, clear, and reopened observations.
This does not validate a table grid or infer semantic header relationships.

`SetStructureElementTableScope` and `ClearStructureElementTableScope` edit
`/Scope` on a live authored `TH`, accepting only Row, Column or Both.
`SetStructureElementTableCellSpans` replaces `/RowSpan` and `/ColSpan` values
on a live authored `TH` or `TD`; each present value must be positive, and a null
individual value clears that span. At least one span must be supplied to set;
`ClearStructureElementTableCellSpans` clears both. Both preserve `/Headers`,
`/Summary` and unrelated attributes, update structure node accounting, and
invalidate the cached snapshot after publication. Clearing absent values is a
no-op. The `table-properties-edit` journey records scope/span changes, clears them,
restores the values and saves/reopens the final state. It does not validate table
grids or infer semantics.

`BeginArtifact` and `EndArtifact` on a page or transparency-group builder emit a
generic `/Artifact BMC` marker or a typed `/Artifact` BDC property list with no MCID
or structure-tree entry. The PDF 1.7 Type values are Pagination, Layout, Page and
Background; selected subtypes are Header, Footer and Watermark. Subtypes require
Pagination. Background artifacts require a `/BBox`. Arbitrary extension names
and profile conformance are unsupported. A typed artifact may include a
caller-supplied `/BBox` with finite coordinates in [-1,000,000, 1,000,000], no
more than six decimal places and lower-left values no greater than upper-right
values; bounds are not inferred from drawing commands or checked against page
geometry. PDF 2.0-only artifact names require
output-version negotiation, which is not implemented. Artifacts may be
inside authored structure content, but structure markers cannot start or end while
an artifact is open; nesting artifacts is unsupported. Each span must be balanced
within one stream before save. The `artifact-content` journey draws a decorative
generic line and a typed Pagination/Header line with caller-supplied bounds and
Top/Bottom `/Attached` sides after a tagged sentence, leaving the structure
snapshot unchanged. `/Attached` accepts only the PDF 1.7 edge names Top, Bottom,
Left and Right on Pagination and Background artifacts. Background still requires
`/BBox`; the caller supplies bounds representing its full-page use. Attachment
metadata does not validate placement or accessibility. No PDF/UA claim is made.

Page and transparency-group builders preserve the original typed
`BeginArtifact(type, subtype, cancellationToken, boundingBox)` overload and add
`BeginArtifact(type, subtype, attached, cancellationToken, boundingBox)`. Combine
`PdfArtifactAttachment` flags to name the sides. `None` omits `/Attached`.

`SetStructureElementId(element, id, cancellationToken)` and
`ClearStructureElementId(element, cancellationToken)` edit the exact caller-owned
identifier bytes for a live authored element. IDs remain unique in the builder.
Replacement or clearing refuses while a retained table `/Headers` value references
the old ID; the library does not rewrite dependent header values. Set and clear
journeys report identifier bytes before, after and after reopen.

Logical child order is independent of page coordinates and visual page order.
Reordering pages does not silently reorder logical elements. Handles belong to
their builder; detached snapshot indices are not durable editing handles.

## Inventory and preservation

Reader `GetStructure`/`GetStructureAsync` and builder `GetStructure` expose the
inspection contract. Null means no root, distinct from an empty root.
Ordered K items distinguish child elements, actual MCID associations and later
whole-object profiles. Stored role and resolved standard meaning stay separate.
Element PageIndex reports stored Pg only; effective content page references are
reported on their items. Missing native language/Alt stays absent. IDs retain
exact bytes. Marked/Suspects/UserProperties are stored claims, not validation.

Source admission checks parent topology, K/ParentTree/actual-sequence agreement,
page and MCID domains, name/number trees, IDs and edition-aware RoleMap. Sparse
inverse arrays are bounded at their full length, including null holes. Artifact
content stays separate; this profile refuses Artifact+MCID. XML, schema, network,
host language/font discovery and executable behavior are not enabled.

Ordinary import owns its semantic data before the source closes. Repeated IDs,
component cuts, incompatible catalog language/mark claims or changes to effective
role meaning refuse before publication. Standalone catalog Lang/MarkInfo or
StructParents without a real root remain explicit unselected profiles. Selected
native absence is not replaced with guessed values or an invented empty tree.
Whole-object annotation/image/Form associations are also integrated; see
[whole-object structure](structure-objects.md). Ordinary Form-stream MCIDs are
also integrated; see [Form-stream structure](structure-streams.md). Native
[appearance ownership](structure-appearances.md) is integrated too. Explicit
[partial assembly and associated page removal](structure-assembly.md) are also
implemented with verification deferred. Native standard
[attributes and classes](structure-attributes.md) are also implemented with
verification deferred; human semantic and AP authoring remain later scope.

Authored foundation content does not automatically set Marked=true. Claim-invalidating
additions stage a false variant while retaining Suspects/UserProperties. `FillForm`
and `RegenerateFormAppearances` preserve existing widget object relationships when
the structure contains no stream-associated MCIDs; the `tagged-form-fill` journey
shows a `/Form` object association surviving both fill and appearance regeneration.
Stream-associated MCIDs still
refuse because their appearance content may change. Associated form replacement
has a bounded retained-prefix contract described below; flattening and
associated-content edits retain their existing holds. An unassociated
markup annotation can be replaced while preserving its native identity; an
associated markup note may be replaced only when exactly one `/Annot` binding owns
it. These operations refuse when authored structure contains non-page stream
MCIDs. Link replacement/removal and markup removal remain limited to unassociated
annotations; successful edits preserve existing structure relationships and
downgrade `/Marked true`. A structure tree is not PDF/UA compliance, logical-order
extraction or accessibility remediation.

`RemoveAnnotation` may remove an unassociated markup annotation when no other
annotation replies to it. The `annotation-remove` journey removes a note between
an associated note and an unrelated survivor; popup retirement follows the
existing parent-removal behavior. Associated notes and incoming reply targets
remain protected.

The `annotation-associated-replace` journey replaces an associated markup note
with the same subtype while retaining its `/Annot` relationship through save and
reopen. A non-page stream MCID, multiple object bindings or a different owning
role remains a PDF-043 refusal.

The `annotation-associated-remove` journey removes an associated markup note and
its `/Annot` object binding together, retaining the owning element and unrelated
notes through save and reopen. Incoming reply references, incompatible bindings
and non-page stream MCIDs remain refusal boundaries.

`AddAnnotation` may add a supported markup note to an owned structure. It does
not auto-tag the note; callers can associate the returned index explicitly.
The `annotation-add` journey does so and reports `/Marked true` downgraded after
the add. Link/widget additions remain held, and the two authoring calls are not
one atomic transaction.

The first non-null `SetForm` is allowed when no Form-stream MCIDs or existing
`/Form` object bindings conflict. The `tagged-form-create` journey installs the
form, associates its new widget explicitly, and reports `/Marked true`
downgraded. Associated form replacement is limited to one old form part with
unique matching bindings. For each field with a `/Form` association, the field
name and exact type must remain, and every old widget through the greatest
associated ordinal must remain at that ordinal on the same live destination page.
Unassociated widgets strictly after that prefix may be added or removed; an
associated or intervening widget cannot be removed, inserted, reordered or moved
across pages. Fields with no associated widget may be added or removed under the
existing replacement rules. Foreign or duplicate bindings, ambiguous field
names, changed field types, missing prefix entries and non-page stream MCIDs
remain refusal cases. The `form-import-associated-tail-add` journey closes a
tagged source before import, adds one unassociated trailing widget, and reports
before/after/reopened widget counts, annotation inventories and structure
snapshots without field values. Flattening remains held.

`AddAnnotation` also permits a link definition in an owned structure. The
`annotation-link-add` journey explicitly associates the new link under a `Link`
element after adding it; widget additions remain held, and the calls are not
one atomic transaction.

An unassociated link annotation may also be removed. The `annotation-link-remove`
journey preserves a separate associated link and its `/Link` relationship;
associated removal and link addition remain outside that journey.
The `annotation-link-associated-remove` journey removes an authored link and its
single `/Link` object binding together, leaving the structure element and
unassociated sibling link in place through save and reopen. Imported copied-object
bindings and non-page stream MCIDs remain refused.

An unassociated link can also be replaced in an owned structure. The
`annotation-link-replace` journey changes one link while preserving the separate
associated link and its `/Link` relationship. The
`annotation-link-associated-replace` journey also replaces an authored link
associated through its live navigation identity, keeping its `/Link` relationship
through save and reopen. Imported copied-object bindings, non-page stream MCIDs,
link addition remains outside that associated replacement scope.

`SetPageLinks` may replace an owned page's link collection when none of its
current links is structure-associated. The `annotation-page-links` journey adds
a fixed link beside an associated note and reports that the new link is not
automatically added to the structure tree. Pages with a referenced existing link
remain protected; callers can explicitly associate new links afterward.

Successful annotation mutations invalidate the cached structure snapshot and
downgrade an authored `/Marked true` claim. An empty `SetPageLinks` call on a page
with no existing links is a no-op and leaves the structure state unchanged.

## Prepared journeys and remaining work

Journeys cover caller logical order versus visual position, Figure and paragraph
Alt text, original native topology/RoleMap/IDTree with a Contents array, source closure and
page reorder/Rotate/Crop/BoxOnly transforms, plus widget association preservation
through form fill and replacement with a trailing widget added. Each successful journey prepares two
saves and detached reopened projections. Controls cover orphan MCID, inverse
disagreement, hierarchy cycle, IDTree mismatch, used role-map cycle, element cap,
component cut and repeated-ID collision. Reports are observations, not assertions.

Default page removal refuses when stored Pg or an actual MCID association refers
to the removed page; unrelated page removal remains supported. Explicit
ProjectRemainingPages removal preserves the hierarchy and removes the excluded
page's associations under the separate assembly contract. Pattern/frame
serialization that would relocate page MCIDs into a Form stream also refuses;
stored Pg alone does not trigger that boundary. Tags and inverse mappings are
never silently dropped or reinterpreted to make an unsupported edit succeed.
Selected content edits on pages with actual MCIDs retain their explicit edit
hold; stored Pg alone does not trigger it. Incremental revision page removal
also refuses a native StructParents domain with an all-null inverse, whereas a
full builder rewrite may drop that unreferenced empty domain.

Six finite structure limits combine with ordinary source/build/content/import/
output/work/storage/lifetime/deadline limits. Independent
reader/output evidence, interoperability, accessibility review and performance
measurements remain pending. Console examples follow the shared Web sample.

| Structure limit | Default |
| --- | ---: |
| MaxStructureElements | 65536 |
| MaxStructureNodes | 524288 |
| MaxStructureDepth | 64 |
| MaxStructureContentItems | 262144 |
| MaxStructureTextBytes | 4194304 |
| MaxStructureParentTreeEntries | 262144 |

All are positive configurable limits on open/build. Sparse inverse arrays charge
their full length, including null slots. Imports combine source/destination
limits; these caps do not replace ordinary resource and work budgets.

