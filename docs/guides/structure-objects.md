# Whole-object logical structure

I46-02 is **implemented — verification deferred**. Annotation and whole image/
Form relationships include actual authoring, native admission, scalar ParentTree
validation, detached snapshots, source-close import, independent repeated object
identities and sync/async save/lifecycle handling. The same Web foundation page
has thirteen fixed object journeys and fifteen controls. None has been executed.

Place the objects before associating them. Existing annotation/form mutation
holds still apply after structure is present. For a registered same-builder image
drawn on pages 0 and 1:

```csharp
var document = builder.AddStructureElement(
    new("Document") { Language = "en-GB" }, null, token);
var figure = builder.AddStructureElement(
    new("Figure") { AlternateDescription = "A caller-supplied description" },
    document, token);
builder.AssociateStructureImage(figure, image, [0, 1], token);
```

`AssociateStructureTransparencyGroup` accepts an actual completed same-builder
group and its complete rendering-page list. `AssociateStructureAnnotation` takes
an element, current page index and current complete Annots index, immediately
binding stable owner identity. Link, main annotation and Widget authoring use
Link, Annot and Form roles; whole images/Forms use Figure with meaningful Alt.
Direct Popup association remains a named unsupported authoring profile.

One physical object has one scalar structural parent. One OBJR covers all of its
renderings on one page; another rendering page needs another OBJR with the same
owner. The supplied distinct page set must exactly cover ordinary renderings,
including nested groups/Forms. Caller page-list order becomes logical K order.
Association does not draw, infer meaning, assign field values or open URIs.
Duplicate association refuses rather than silently reassigning an object.

Snapshots retain current effective pages, annotation indices and dense local
ObjectIndex identities, separate from output object numbers and stored element
Pg. They grant no editing handles or form-value authority and survive disposal.
Native declared owners, scalar inverse entries, actual Annots membership and Do
witnesses must agree. Missing/extra/overlapping rendering domains refuse; an
unused resource is not proof of a rendering. AP/mask/pattern and structural-MCID
overlap retain explicit unselected-profile boundaries.

Canonical import preserves the existing component, ID, language, RoleMap and
claim rules. Repeated occurrences clone tagged object dictionaries and the
resource-container paths that bind them; safe immutable payloads can share
storage. A retained resource cannot keep an old scalar key for an excluded
semantic component. Frozen save plans emit matching OBJR, scalar/array inverse
rows and actual target keys without mutating live semantic IDs on a second save.

Reorder and supported page geometry preserve bindings. Default removal of a
referenced page, replacing/retiring/retargeting an associated object or drawing it
on a new page refuses before publication. Explicit
[assembly projection](structure-assembly.md) supports associated page removal
while retaining the complete element hierarchy. Same-page repetition is object-wide. Live
copied-image aliases and retained nonordinary definitions can impose an authored
rendering-domain hold; retired unreachable aliases do not. Ordinary
[Form stream MCIDs](structure-streams.md), native [appearance MCIDs](structure-appearances.md)
and explicit partial assembly are implemented with verification deferred.
Native standard [attributes and classes](structure-attributes.md) are also
implemented with verification deferred. Direct semantic reassignment and I66
authoring remain separate scope.

The fixed Web journeys include a note, inert Link, Widget, image, completed group,
nested image, same-page repeat, multi-page coverage, original mixed MCID+OBJR
source and native Form, source closure, page edits and repeated import. Reports
reopen two saves after builders close. Narrow controls isolate caller ownership/
role/page sets, duplicate associations, protected draws/removal, quota, native
inverse/domain/overlap contradictions, component cuts and exact ID collisions.
Valid setup precedes mutation/import catches; unexpected failures propagate.

Six existing structure limits and ordinary resource/content/annotation/form/
work/storage/output/deadline limits apply. A scalar owner charges both its key
and slot. Stored MarkInfo flags are claims, not accessibility, reading-order or
PDF/UA validation. No build, test, handler, output comparison, rendering,
independent-reader or performance measurement ran.
