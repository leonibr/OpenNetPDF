# Structure inside ordinary Form streams

I46-03A is **implemented — verification deferred**. The shared Web
`/structure/streams` page contains ten ordinary-Form journeys and fourteen
controls, including bounded unassociated, missing, orphan, unobserved and mismatched stream
ParentTree findings. Core, import/save lifecycle and the Web consumer are integrated; none
of the handlers or executable checks has run.

```csharp
var page = builder.AddPage(new(612, 792));
var document = builder.AddStructureElement(
    new("Document") { Language = "en-GB" }, cancellationToken: token);
var figure = builder.AddStructureElement(
    new("Figure") { AlternateDescription = "Blue triangular marker" }, document, token);
var recording = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 100, 100) }, token);
recording.BeginStructure(figure, pageIndex: 0, cancellationToken: token);
recording.SetFillRgb(.1m, .35m, .8m, token);
recording.MoveTo(10, 10, token);
recording.LineTo(90, 10, token);
recording.LineTo(50, 90, token);
recording.ClosePath(token);
recording.Fill(PdfFillRule.Nonzero, token);
recording.EndStructure(token);
var group = recording.Complete(token);
page.DrawTransparencyGroup(group, 1, 0, 0, 1, 50, 500, token);
```

Begin resolves the current destination page index to its stable identity. All
internal MCIDs in that group name the same page; successful Begin order establishes
logical K order. Stream-local MCIDs are independent of page/other-stream IDs.
Snapshots expose effective PageIndex, FormXObject scope and snapshot-local
StreamIndex, never an output object number or mutable stream handle.

A structured Form requires exactly one actual ordinary invocation on its declared
page. Calls through nested groups count execution multiplicity; resource aliases
and validator visits do not prove a single invocation. A second Do on the same
page also refuses. For repeated painting, wrap each ordinary Do in page-associated
BeginStructure/EndStructure and keep the Form internally unstructured. Structural
MCIDs and whole-object items cannot nest inside another structural content item.

Balanced Complete can return a handle before placement. GetStructure and Save
throw InvalidOperationException while a structured domain remains unfinished or
unplaced. Invalid owner/page, unbalanced/crossing recording, repeated/wrong-page
or nonordinary use has the owning explicit diagnostic. Invalid proposed placement
refuses PDF-055 I46-stream-rendering-domain before mutation. Default associated
page removal retains its structure-removal boundary. Explicit
[assembly projection](structure-assembly.md) supports associated removal and
retires a tagged completed group after its sole placement is removed.

Native admission preserves actual Stm/MCR references, stream StructParents and
the full inverse array, including sparse/trailing null slots. Effective Pg and
lexical MCID witnesses must agree. Form resources, Group, BBox, Matrix, OC and
admitted bytes stay owned through source closure. Closed-component imports clone
tagged stream identity per semantic occurrence, remap ancestors/domains and emit
frozen mixed ParentTree entries in sync/async saves. Sparse identical MCID values
in distinct streams remain distinct associations.

Reorder, rotation, crop, selected content scaling, unrelated removal and unchanged
revision preservation retain the selected identities. Explicit partial assembly
is implemented with verification deferred under its separate contract. Direct
association-aware content editing remains required. I66-105 introduced the
save-time relocation profile for page MCIDs when a builder-owned page is saved
through a generated framed-pattern Form. I66-108 extends it to any number of
qualifying pages in one save, within the configured page, structure, object,
MCID, content, storage, work, deadline and cancellation limits. On each page,
add the page and admitted pattern, frame the page, then author its page MCIDs.
MCIDs must be well-formed and unique within each page; equal values on different
pages are independent.

Save stages all eligible page-to-Form mappings and ParentTree updates before
emitting output. It preserves the authored builder snapshot and moves each
emitted MCR to that page's actual generated Form `/Stm` and `/StructParents`
domain, retaining element owners, MCID order and `/Pg`. Each Form receives a
distinct ParentTree key and inverse. The page-domain inverse is omitted when
all MCIDs were relocated; it remains only if another admitted page-domain
relationship still needs it. Repeated saves do not accumulate keys or MCRs.
If any page is malformed, ambiguous, unsupported, over a limit or cancelled
during staging, the complete save is refused and no subset of relocations is
published as a successful PDF. Failed staging does not mutate authored
structure.

Copied/imported pages, native or mixed associations, stamps, flattening, nested
or multiply invoked generated Forms, and ambiguous domains remain outside this
profile. Adding a frame or pattern after page structure authoring remains held.
The `multi-page-generated-pattern-page-mcid-relocation` journey demonstrates
the same MCID on two pages, separate reopened Form domains and ParentTree keys,
the absence of stale page domains, repeated saves and the late-frame refusal.
Its reports are detached observations; they do not establish independent
reader, visual or accessibility correctness. Automated verification remains
deferred under the current execution policy.
Native [AP-owner structure](structure-appearances.md) is also integrated in its
separate shared section. A nonpage inverse owner with no actual MCR
association remains explicitly unsupported; it is not malformed or stripped.

## Generated widget normal appearances

I66-67 adds a narrow authoring path for a library-generated widget normal
appearance. Create and fill/regenerate the form first, create a live `Form`
structure element, and associate the existing widget OBJR before associating its
normal appearance:

```csharp
var widget = builder.GetAnnotations(0, token).Items
    .OfType<PdfWidgetAnnotationInfo>().Single();
var document = builder.AddStructureElement(new("Document"), null, token);
var form = builder.AddStructureElement(new("Form"), document, token);
builder.AssociateStructureAnnotation(form, 0, widget.Index, token);
builder.AssociateStructureWidgetNormalAppearance(form, 0, widget.Index, token);
```

The API records every generated `/AP /N` stream. A direct stream produces one
MCR; a named-state dictionary produces one MCR per actual state, in dictionary
order and with the exact state-name bytes. Each stream gets its own
`StructParents` inverse domain and MCID zero. The MCR identifies the actual
appearance stream and widget owner (`Stm` and `StmOwn`); the existing widget OBJR
remains first in the Form element's `/K`. A save-local `/Form <</MCID 0>> BDC`
wrapper and matching `EMC` preserve the appearance's original bytes and
resources.

`FillForm` and `RegenerateFormAppearances` map associated streams by the actual
widget and state names. The complete candidate is staged before publication. A
missing or changed state, unsupported AP shape, source-copied/arbitrary stream,
or quota/cancellation failure rejects the entire operation without publishing
new values or appearances. The supported profile is builder-owned, generated,
mutable, unfiltered normal appearances. Rollover and Down slots, arbitrary AP
editing, source appearance authoring, rendering, viewer-state behavior,
accessibility and PDF/UA conformance are outside this API. Replacing one authored
field/widget with the same field and page remaps its Form OBJR and removes the old
AP MCR/inverse atomically because the replacement widget has no AP until filled.
After fill/regeneration, the caller explicitly associates the new direct AP.
`SetForm(null)` supports atomic removal for one authored form with one generated
widget and one direct `/AP /N` MCR, including optional tagged Rollover and Down
streams under the single-widget alternate-appearance contract.

I66-131 extends normal-only removal to one builder-authored text field with
multiple widgets, including widgets on different pages. Every widget must have a
distinct direct generated `/AP /N` stream, one matching MCR and one OBJR under the
same Form element. `SetForm(null)` removes those associations and ParentTree
domains together while retaining the empty Form element and unrelated structure.
The `/structure/foundation?handler=MultiWidgetTextRemoval` journey reports counts
before removal, after removal, after reopen and for an incomplete-group refusal.
Alternate/named-state, shared, copied and unsupported appearance profiles remain
refused. The journey does not render the page or assess accessibility.

`ResizePage(..., ScaleContent)` preserves the AP/OBJR/MCR relationship while
transforming the widget rectangle only for one builder-authored field, one
widget, and one supported direct normal AP. The AP stream and resources remain
unchanged. Named-state, imported, multiple-widget and unsupported flag/rotation
profiles retain their refusal behavior.

Wrapper bytes count against `MaxContentBytesPerStream`,
`MaxAnnotationAppearanceBytes`, and `MaxFormAppearanceBytes`; stream states,
MCRs, inverse entries, work and retained storage follow the existing form and
structure limits. The shared `/structure/streams` journey `generated-widget-normal`
shows the relationship before and after regeneration, then replaces the
single-widget form, explicitly associates its newly generated AP, and removes the
form. It reports the retained structure after save/reopen/import at each final
state. It also reports that a duplicate association is refused. The sample reports
stored structure observations only. Its checks and all other automated
verification remain deferred.

All structure/resource/parser/work/storage/deadline limits cover retained domains,
lexical witnesses and actual invocation traversal before allocation/publication.
Source-close, repeated import, two saves, independent inverse domains, page
lifecycle and revision rotation have fixed consumers. Reports are detached
observations, not assertions. Native mark claims do not establish accessibility
or PDF/UA. The Batch 41 checkpoint built both test roots and ran both suites;
see the status ledger for failure totals. Output checks, rendering, independent-reader
checks and performance measurements remain unverified.

## Generated Link normal appearances

The `/structure/streams#appearance-associations` section also contains the
`generated-link-normal` journey. It associates the builder-generated direct,
unfiltered Link `/AP /N` Form stream under the same Link element that owns its
OBJR. Same-subtype `ReplaceAnnotation` and `SetPageLinks` replacement preserve
the OBJR and remap the MCR atomically. The retained-prefix edit supports
same-count multi-Link replacement, growth and trailing shrink with multiple
tagged Link AP MCRs when all associated Links and other associated OBJRs remain
at their original positions. Removal
clears both relationships; removing or shifting an associated Link and page
removal remain held. `ScaleContent` preserves the generated Link AP relationship
while scaling its rectangle; unsupported appearance geometry edits remain held.
Native AP preservation and this
generated-Link authoring path are separate capabilities.

## Scale a tagged multi-widget text field

The `/structure/streams?handler=MultiWidgetTextScale` journey builds one
caller-authored text field with one widget per page. A single `Form` StructElem
owns one annotation OBJR and one direct normal-appearance MCR for each widget.
Each `ResizePage(..., ScaleContent)` call validates the complete field relationship
group but transforms only the selected page's widget geometry. Stream identities,
MCRs, OBJRs and per-widget ParentTree domains remain associated. The report shows
bounded rectangles and relationship counts before, between and after the two
resizes, and after save/reopen.

The fixed refusal uses an incomplete relationship group: the second widget lacks
its OBJR and appearance MCR. Scaling refuses before mutation. Multiple fields,
alternate or named-state appearances, shared/copied streams and other unsupported
shapes remain refused. The journey does not render the page or assess viewer or
accessibility behavior.

## Replace a tagged multi-widget text field

The `/structure/foundation?handler=MultiWidgetTextReplacement` journey replaces
one builder-authored text field with two widgets on separate pages. `SetForm`
maps each existing widget OBJR to the replacement widget with the same field
ordinal and page, then retires the old direct normal-appearance MCRs and
ParentTree domains. The caller fills and regenerates the replacement and
explicitly associates its new normal appearances. The report shows counts before
replacement, after MCR retirement, after re-association and after save/reopen.

Incomplete appearance relationships and changed page mappings refuse atomically.
Other multi-widget, alternate/named-state, imported, shared/copied or
noncanonical appearance profiles remain refused. The journey does not reveal
field values or claim visual fidelity, viewer behavior, accessibility or PDF/UA.
