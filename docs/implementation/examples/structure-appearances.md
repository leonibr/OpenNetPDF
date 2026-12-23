# Structure in native annotation appearances

I46-03B is **implemented — verification deferred**. The integrated
appearance section of `/structure/streams` contains eighteen fixed native
journeys and five native refusal controls, plus separate generated-appearance
authoring journeys. No handler or executable check has run.

Reader GetStructure/GetStructureAsync and builder GetStructure expose ordered
marked-content items in AnnotationAppearance scope. Each detached item identifies
its current PageIndex, MCID and snapshot-local StreamIndex, plus AnnotationIndex,
AppearanceKind (Normal/Rollover/Down) and optional raw AppearanceStateName bytes.
A null state means a direct AP stream; an empty name is distinct from null.
These are observations, not editing handles or output object numbers.

MCR.Stm names the actual appearance Form stream. Its StructParents owns the
array-valued inverse ParentTree entry. Optional StmOwn names the exact physical
annotation, including a widget or Link; it does not move the inverse array onto
that annotation. An annotation can separately have scalar StructParent/OBJR
ownership. Those two relationships remain distinct and cannot authorize nested
execution of structural content items.

Every admitted N/R/D and named state has its own lexical domain and unique actual
annotation/slot owner. AS never discards inactive-state semantics, invents a
selection or proves that all states render together. No viewer event behavior or
accessibility coverage is inferred. Absent explicit StmOwn can be preserved when
one real AP slot proves the same unique owner. Stored owner absence is not
replaced with guessed source object numbers.

Shared tagged streams across AP slots/annotations, nested tagged AP Forms,
ordinary rendering of a tagged AP root and unselected owners retain the explicit
I46-appearance-stream-owner-domain boundary. These are closed implementation
profiles, not claims that the PDF standard universally forbids such documents.
Incorrect required owners/inverses or missing asserted MCID witnesses have the
owning malformed diagnostic; unsupported profiles are not relabeled as generic
appearance failures.

Native admission validates every appearance and resource state before completion.
Detached facts, actual stream/annotation identity and admitted resource closures
survive source closure, canonical imports and frozen sync/async save plans.
Repeated semantic occurrences clone tagged streams and annotation owners;
immutable payload sharing does not collapse semantic identity. Retained inverse
arrays include sparse/trailing null slots. Reorder, rotation, crop, BoxOnly and
unrelated removal retain the selected owners and current indices.

Original fixed inputs cover Text, Link and unsigned text-widget owners, normal/
rollover/down/state appearances, absent owner, escaped state names, unmatched AS,
sparse inverse arrays and separate whole-annotation relationships. Lifecycle
journeys close the source/input before destination edits, import repeated note
occurrences, save twice and reopen after builder disposal. Widget DA-only font
metadata uses the existing exception and adds no painted or host-acquired font.
Reports include raw state bytes and detached annotation/structure observations;
they contain no roundtrip or rendering assertions.

Existing structure, annotation, resource, parser, work, storage and deadline limits
cover owner contexts, copied names, domains and snapshots before allocation.
Tagged Fill/Flatten/annotation-edit holds remain. Native AP preservation does not
by itself provide semantic AP authoring.
Stored Marked claims do not establish accessibility or PDF/UA. The Batch 41
checkpoint built both test roots and ran both suites; see the status ledger for
failure totals. Output checks, rendering, independent-reader checks and CPU/memory
measurements remain unverified.

## Generated pushbutton rollover and down appearance authoring

`AssociateStructureWidgetAlternateAppearance` associates one existing direct,
current, canonical library-generated pushbutton `/R` or `/D` Form stream with a
live `Form` structure element that already owns the exact widget OBJR. Call once
per kind; the widget OBJR remains first, and appearance MCRs follow association
call order:

```csharp
builder.AssociateStructureAnnotation(form, pageIndex, widgetIndex);
builder.AssociateStructureWidgetAlternateAppearance(form, pageIndex, widgetIndex,
    PdfStructureAppearanceKind.Rollover);
builder.AssociateStructureWidgetAlternateAppearance(form, pageIndex, widgetIndex,
    PdfStructureAppearanceKind.Down);
```

Each MCR uses MCID 0, the actual direct Form stream and the widget as `StmOwn`.
Each stream has its own `StructParents` key and ParentTree inverse. Fill/regenerate
stages replacements by widget identity and appearance kind; a dropped or reshaped
associated slot refuses before commit. Save-time wrapping preserves the stream's
content, resources and BBox. Repeated saves do not append duplicate MCRs or keys.

For the exact I66-96 scale profile, associate the direct generated normal stream and
every present rollover/down stream before calling `ResizePage` with
`PdfPageResizeMode.ScaleContent`. Each present alternate must have its own distinct
MCR; an unassociated, aliased, stale or reshaped R/D slot causes `PDF-041` before
the page or annotation changes. Scaling only transforms the widget rectangle: it
does not rewrite appearance bytes, resources, BBoxes or content, and it keeps the
Form OBJR, MCR child order and each independent ParentTree inverse. Missing R/D
slots are allowed when the widget has no such AP entry. Other page resize profiles,
named-state maps, copied/arbitrary AP streams, non-pushbutton widgets and multiple
fields/widgets remain unsupported.

The `/structure/streams?handler=AppearanceReport&recipe=generated-widget-alternate`
journey demonstrates Normal, Rollover and Down, duplicate-kind refusal, regeneration,
scale, repeated save and reopen without returning captions or form values. It then
removes the single generated widget through `SetForm(null)`, clearing the Form OBJR,
all associated Normal/Rollover/Down MCRs and their ParentTree domains while retaining
the Form structure element. The current public builder API does not allow children
under an authored Form element. Save/reopen reports
no remaining widget or appearance association. An unassociated present alternate
refuses atomically with PDF-041. Missing, aliased, copied, arbitrary or named-state
profiles remain unsupported for removal. This does not model viewer state events,
visual selection, accessibility or PDF/UA conformance. Verification is deferred.

## One semantic owner for a multi-widget button field

I66-122 supports one authored `Form` structure element for a single builder-authored
checkbox or radio field with multiple widgets. Associate each exact widget once,
then associate its generated normal-appearance state streams:

For each widget, obtain its current page and annotation index from the builder's
annotation snapshot, then call `AssociateStructureAnnotation` and
`AssociateStructureWidgetNormalAppearance` with that index. The association is
made against the actual current widget object, not its form-list ordinal.

The field must be one checkbox or radio field, not pushbuttons, unrelated fields,
imported fields or arbitrary appearance dictionaries. Each widget owns its own OBJR;
each generated `/AP /N` state stream has its own MCR, widget owner and ParentTree
inverse. Fill and normal-appearance regeneration remap by widget and exact state
identity. Ambiguous, missing or changed streams refuse atomically. The fixed shared
journey at `/structure/streams?handler=MultiWidgetButtons` demonstrates checkbox
and radio fields through fill, regeneration and save/reopen; it reports counts only
and includes a mixed-field refusal. Viewer activation, visual fidelity, state-name
disclosure, accessibility and PDF/UA are not asserted. Removal, replacement and
geometry transforms keep their existing explicit support limits. Verification is
deferred.

I66-133 adds `SetForm(null)` for this same multi-widget checkbox/radio profile.
Each widget must retain exactly two distinct direct generated `/AP /N` streams:
`/Off` and that widget's one on-state. Each state stream needs its own normal MCR
and ParentTree domain under the same `Form` owner as every widget OBJR. Removal
validates the complete group before changing the builder, then removes all OBJRs,
state MCRs and their domains while retaining the empty `Form` and unrelated
annotations. Missing, duplicate, aliased/shared, copied, stale, filtered,
noncanonical, extra-state, mixed-owner, rollover and down-appearance profiles
remain refused. The shared journey at
`/structure/foundation?handler=MultiWidgetButtonRemoval` shows checkbox and radio
fields across pages, exact state-to-stream mappings, sync/async save/reopen and an
incomplete-group refusal. It makes no viewer, visual, accessibility or PDF/UA
claim. Verification is deferred.

I66-134 applies the complete multi-widget button profile to
`SetForm(replacement)`. Each old widget's OBJR is rebound by field ordinal and page;
all old Off/on MCRs and ParentTree domains are retired. The caller regenerates and
explicitly associates the replacement's state streams, so replacement state names
may differ. The Foundation journey at
`/structure/foundation?handler=MultiWidgetButtonReplacement` demonstrates checkbox
and radio replacement across pages, state reassociation, sync/async save/reopen and
an incomplete-group refusal. Incomplete, mixed-owner, mismatched type/cardinality/
field identity/page, aliased/shared, copied, filtered, noncanonical, extra-state and
alternate profiles remain refused. No visual, viewer, accessibility or PDF/UA
claim is made. Verification is deferred.

I66-135 extends `ResizePage(..., ScaleContent)` to one multi-widget checkbox or
radio field whose widgets span pages. Each widget must have one unique generated
`/AP /N` Off/on state map, one normal MCR per stream, and one Form OBJR under the
same `Form` element. Resizing one page changes only that page's widget geometry;
every state MCR, OBJR and ParentTree domain remains. The shared Structure Streams
journey at `/structure/streams?handler=MultiWidgetButtonScale` shows checkbox and
radio fields before and after each page-local resize, then save/reopen and an
incomplete-group refusal. Mixed-owner, copied, shared, filtered, noncanonical,
extra-state and alternate appearance profiles remain refused. Verification is
deferred; no visual or accessibility result is implied.

I66-136 allows a complete tagged multi-widget checkbox/radio prefix to be
replaced while appending one or more trailing widgets. Each old widget must remain
at its field ordinal and page. The replacement remaps those OBJRs and retires the
old state MCRs and ParentTree domains; appended widgets receive no structure
relationship until the caller explicitly associates them. The shared Foundation
journey at `/structure/foundation?handler=MultiWidgetButtonTailReplacement` shows
checkbox and radio groups, prefix reassociation, an untagged tail through
save/reopen, and atomic refusal to truncate a tagged widget. Verification is
deferred.

## One semantic owner for a multi-widget text field

I66-124 supports one authored `Form` structure element for one current-builder text
field with multiple widgets and direct generated `/AP /N` streams. Add one annotation
OBJR for every widget before associating each widget's normal appearance:

```csharp
foreach (var widget in widgets)
    builder.AssociateStructureAnnotation(form, widget.PageIndex, widget.Index);
foreach (var widget in widgets)
    builder.AssociateStructureWidgetNormalAppearance(form, widget.PageIndex, widget.Index);
```

Each direct stream gets one MCR owned by its widget; it has no appearance-state name.
Fill and regeneration preserve each widget/stream relationship. A missing, aliased,
changed-shape or ambiguous stream refuses atomically. Imported fields, copied or
arbitrary streams, state-map `/N`, mixed fields and replacement profiles outside
I66-132 retain their existing explicit limits. I66-131 separately supports normal-only
`SetForm(null)`
removal for a multi-widget text field whose distinct direct appearance MCRs and
widget OBJRs share one Form owner; see the shared Structure Foundation journey.
I66-132 applies the same profile to `SetForm(replacement)`: each OBJR is remapped
by field ordinal and page, old direct normal-appearance MCRs and ParentTree
domains are removed, and the caller explicitly associates the regenerated
replacement appearances.
The shared
`/structure/streams?handler=MultiWidgetText` journey shows changed-value fill,
regeneration, save/reopen and a mixed-field refusal with bounded count-only output.
It does not expose field names, values or PDF bytes, and makes no visual, viewer,
accessibility or PDF/UA claim. Verification is deferred.

For the same exact single-field, single-widget authored pushbutton profile,
`SetForm(replacement)` validates the existing generated normal MCR and every present
rollover/down association before replacing anything. It removes the old appearance
MCRs and their independent ParentTree domains, remaps the Form OBJR to the new widget,
and retains the Form element. The current public builder API does not allow children
under an authored Form element. The new widget has
no appearance associations until the caller regenerates and explicitly associates
its generated streams:

```csharp
builder.SetForm(replacementForm);
builder.RegenerateFormAppearances();
var replacementWidget = builder.GetAnnotations(pageIndex).Items
    .OfType<PdfWidgetAnnotationInfo>().Single();
builder.AssociateStructureWidgetNormalAppearance(form, pageIndex, replacementWidget.Index);
builder.AssociateStructureWidgetAlternateAppearance(form, pageIndex, replacementWidget.Index,
    PdfStructureAppearanceKind.Rollover);
builder.AssociateStructureWidgetAlternateAppearance(form, pageIndex, replacementWidget.Index,
    PdfStructureAppearanceKind.Down);
```

Call only for kinds generated on the replacement. Do not assume an old association
was transferred. A present but unassociated, stale, malformed, aliased or otherwise
unsupported old alternate makes replacement fail before mutation. Multi-widget
replacement is supported only for the I66-132 text profile; other multi-widget,
imported, named-state, copied/arbitrary AP and other replacement profiles remain
held. This relationship preservation does not claim visual fidelity, viewer behavior,
accessibility or PDF/UA conformance. Verification is deferred.

## Generated Link normal appearance authoring

`AssociateStructureLinkNormalAppearance` authors one MCID-0 MCR for the
builder-generated, direct, unfiltered `/AP /N` Form stream of a live Link
annotation. The selected structure element must have resolved `Link` role and
already own the same annotation's Link OBJR:

```csharp
int linkIndex = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
    new PdfLinkAnnotation(new(60, 540, 360, 590),
        new PdfUriTarget("https://example.org/fixed"), "Open the referenced section")));
var document = builder.AddStructureElement(new("Document") { Language = "en-GB" });
var link = builder.AddStructureElement(new("Link"), document);
builder.AssociateStructureAnnotation(link, 0, linkIndex);
builder.AssociateStructureLinkNormalAppearance(link, 0, linkIndex);
```

The call wraps existing generated content and preserves its resources and stream
identity. Sync/async serialization and native structure import retain the MCR and
Link owner. Same-subtype `ReplaceAnnotation` regenerates the Link appearance and
remaps the MCR and inverse while retaining the Link semantic identity and OBJR.
Removing a supported associated Link atomically removes its OBJR and appearance
MCR while retaining the Link structure element and its other children.
Same-count `SetPageLinks` replacement also preserves associated Link OBJRs and
`/K` positions while remapping their MCRs and inverses to each new generated
direct normal AP. A retained-prefix edit may replace a multi-Link list, grow it,
or trim unassociated trailing links when every associated Link remains at its
original position.
Traversal and retained data follow `MaxAnnotationNodes`,
`MaxStructureContentItems`, `MaxStructureParentTreeEntries`, `MaxStructureNodes`,
`MaxContentBytesPerStream`, `MaxAnnotationAppearanceBytes`,
`MaxFormAppearanceBytes`, `MaxIndirectObjects`, `MaxAccountedStorageBytes` and
`MaxWorkPerOperation`; cancellation remains active through staging. Duplicate
associations, removing or shifting an associated Link, page removal and resize
operations other than the supported `ScaleContent` Link path refuse before
mutation while they cannot preserve the association. State-map or copied AP
streams, `/R` and `/D` slots, and other unsupported shapes remain fail-closed.
Wrong-owner/role and duplicate-association attempts use argument/operation
exceptions; an unsupported AP profile is `UnsupportedFeature` for PDF-055, and an
edit hold is `UnsupportedFeature` for PDF-043.
This records caller-supplied Link semantics; it does not establish visible
appearance, viewer behavior, accessibility or PDF/UA conformance. Verification is
deferred.

## Generated markup annotation normal appearances

`AssociateStructureAnnotationNormalAppearance` adds an MCID-0 MCR for a
builder-generated direct `/AP /N` Form stream on a markup annotation. Associate
the selected annotation's OBJR with a live `Annot` structure element first:

```csharp
int highlightIndex = builder.AddAnnotation(0, new PdfHighlightAnnotationDefinition(
    new(60, 540, 360, 590),
    [new(new(60, 550), new(350, 550), new(350, 580), new(60, 580))])
{
    Contents = "Caller-authored highlighted passage"
});
var document = builder.AddStructureElement(new("Document") { Language = "en-GB" });
var annotate = builder.AddStructureElement(new("Annot"), document);
builder.AssociateStructureAnnotation(annotate, 0, highlightIndex);
builder.AssociateStructureAnnotationNormalAppearance(annotate, 0, highlightIndex);
```

The initial supported set is generated Text, Highlight, Underline, StrikeOut,
Squiggly, Ink, Line, Square, Circle, Polygon, PolyLine and Stamp annotations.
Widget and Link appearances use their dedicated structure APIs. Popup, imported
or caller-provided AP streams, state-map `/N`, and `/R` or `/D` slots are refused.
The MCR retains the actual annotation owner and stream identity; save-time
wrapping preserves existing appearance bytes, resources and BBox. Same-subtype
`ReplaceAnnotation` regenerates the AP and atomically remaps the MCR to its new
stream while preserving the Annot OBJR, structure owner and `/K` order. Sync/async
save, repeated save, reopen and import retain the relationship. `ScaleContent`
preserves supported generated AP relationships while transforming annotation
Rect and subtype geometry. Subtype changes, page removal and other unsupported
geometry changes still refuse with PDF-043. Removing
the associated markup annotation atomically removes both its OBJR and AP MCR while
retaining the `Annot` structure element and its other children.

Traversal, retained state, MCRs, inverse entries, wrapper bytes, output objects and
work follow existing annotation, structure, content-stream, appearance, storage
and cancellation limits. A stored relationship does not assert visual output,
viewer behavior, accessibility or PDF/UA conformance. The shared Web
`generated-annotation-normal` journey demonstrates generated Highlight AP
replacement/remapping and removal of the matching OBJR/MCR pair. Verification is
deferred.

The shared Web `generated-link-form-stream-edit` journey covers a page that contains
an unrelated tagged ordinary Form XObject MCR and two tagged generated Link
appearances. `SetPageLinks` may replace the list, append unassociated Links, or trim
unassociated trailing Links while each associated Link stays at its original position.
The Form MCR, Link OBJRs, and generated AP MCRs survive save/reopen and source-closed
import. Removing an associated Link or shifting its position still refuses before
mutation. Non-Form stream MCIDs and incompatible appearance profiles remain held.
This relationship-preservation claim does not establish visual fidelity, accessibility,
or PDF/UA conformance. Verification is deferred.
