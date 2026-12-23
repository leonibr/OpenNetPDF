# Native AcroForm inventory and minimal preservation

**R2 update (2026-10-26): the selected form workflows have scoped Windows x64
acceptance evidence in the ledger.** Public-API and shared-Web tests cover literal
values/defaults, hierarchy/widgets, inherited and unnamed native fields, password
redaction, rich metadata and atomic refusals. Present-empty and widgetless forms
now save asynchronously without a copied-writer workspace failure; the additional
workspace remains charged to the existing storage ceiling. Actual checks and
limitations are in the ledger.
Filling/appearance and assembly/flattening results are in the same ledger.
This is no independent rendering, broad host or full PDF-041 acceptance claim.
The original implementation notes below predate this scoped acceptance.

I42-01 is integrated at `/forms/inspect`, **implemented — verification deferred**.
This does not establish complete PDF-041 support.

```csharp
PdfForm? form = await document.GetFormAsync(token);
// Dispose the reader before using detached metadata if desired.
```

GetForm is the synchronous counterpart. No non-null AcroForm returns null; an
AcroForm with Fields=[] returns a non-null empty snapshot. PdfForm.Fields reports
all approved terminal field types: text, checkbox, radio, inert pushbutton, combo,
list and unsigned signature. Hierarchy retains native named/unnamed source nodes
and inheritance; compatible unnamed representations share one logical field row
while preserving distinct widgets and topology. No partial-type success is offered.

The seven fixed original recipes expose effective values/flags, widget page/rectangle,
AP state names and domains, radio export ordinals, choice option order/indices,
inherited FT/Ff/V/DV/DA/Q/MaxLen, widgetless fields, mixed links/widgets, inert rich
text, absence and empty forms. DV never supplies a missing V. Duplicate native
choice defaults may be ambiguous; metadata retains that uncertainty. Widgets are
owned by the form and excluded from link navigation. Inventory does not generate
or update appearances, fill or flatten forms, submit data or sign.

Password current/default values and rich XML/style remain redacted in detached
snapshots and the sample's explicit JSON projection, with redaction flags.
`RichTextRedacted` reports nonnull native RV or DS, including empty strings,
independently of the RichText field bit. The `password-rich` recipe includes RV,
style-only, empty-style and absent-rich-data cases. Native private values
can remain in the source and copied graph; preserving a PDF is not sanitization.
The sample contains only synthetic password examples and offers no secret input
or original/generated PDF download. Field strings are metadata, never paths, HTML
or executable instructions. Rich text is inert bounded XML with external entities,
DTD, scripts, URI/style loading and arbitrary CSS excluded; it is not an HTML/XFA
execution engine. Plain fallback and rich XML do not imply visual equivalence.

Minimal native preservation imports every source page once in original order
into an empty destination, closes the source, obtains builder-owned form metadata,
saves twice and reopens the metadata. The sample uses the ordinary import API and
retains its existing navigation policy. Field/widget parents, children and page
backlinks have semantic ownership distinct from resource-copy cycles. AP/DR/MK
resources own bounded copies. Native DA-only Standard14 fonts are admitted as
closed inert form default resources without host lookup or invented metrics;
ordinary content/AP font admission remains unchanged. Broader merge/prefix/page
edit/replacement/removal workflows are delivered by the assembly section below,
with explicit pre-mutation refusals on unsupported affected paths. The authoring
sections cover I42-02–05.

Unsigned signature inventory has no signature bytes, certificate or signing
capability. Signed/seed/lock constraints, actions/calculation/XFA and unsupported
form roles refuse explicitly. Malformed names, hierarchy cycles/parent/page
inconsistency use the form diagnostic; no hostile value is echoed in errors.

Reader/builder form caps apply to all source field dictionaries, widgets, hierarchy,
options, decoded names/values/DA/XML, appearance bytes and nodes, alongside generic
object/reference/content/image/font/work/storage/deadline/cancel limits. This sample
uses fields64, widgets64, depth16, options256, form text/appearance64KiB and nodes4096,
input64KiB, pages2 and finite owner limits. Seven individual quota controls and
nine unsafe-input controls are prepared, with setup before narrow diagnostics.

## Text authoring

I42-02 is **implemented — verification deferred** at `/forms/create`.

```csharp
builder.SetForm(new PdfFormDefinition([
    new PdfTextFieldDefinition("profile.name", new PdfFormTextStyle(font))
    {
        Value = "Initial value", DefaultValue = "Reset value", MaximumLength = 200,
        Widgets = [new PdfFormWidgetDefinition(0, new PdfPageBox(30, 650, 300, 710))]
    }
]), token);
```

The font must already be registered by the same builder with explicit Full
embedding and the supported complete basic printable-ASCII encoding. Subset or
use-dependent Unicode/CID handles without a coherent form encoding refuse
UnsupportedFeature/PDF-041 at SetForm, without silent mode conversion. Form-only
fonts are retained/marked even when never drawn on a page. Complete basic maps
are emitted independently of page glyph usage. Stored Unicode V/DV remain data,
not a guarantee that the initial DA font can display them. I43 owns generated AP.

Eleven fixed recipes cover prefix hierarchy, ordinary/multiline/password-empty/
file-select/comb/common/no-scroll/spell-disabled flags, widgetless fields,
structural Unicode, viewer font-size zero and authored replacement/removal. V and
DV remain independent. MaximumLength counts admitted Unicode scalars; unpaired
surrogates and invalid caller domains refuse. Comb requires a positive length
and compatible flags. File-select values are inert and never opened/submitted.
New password values must be absent/empty. Widgets may span pages with independent
rotation; text captions are invalid rather than ignored.

Canonical DA/DR reference the actual supplied font and decimals. Widgets have no
AP, with NeedAppearances following the structural policy. There is no visible
appearance generation/filling/flattening or viewer-fidelity claim. SetForm replaces
the complete authored form; null removes it, preserving independently owned links.
Native replacement/removal and supported page/optional-graph lifecycle operations
are integrated through I42-06 below. Old registered form-only fonts can remain
owned/funded after removal; generic save marking excludes unused output resources.

Ten narrow controls cover duplicate/prefix collisions, length/comb/password
domains, foreign/Subset fonts and field/widget ceilings. A valid initial form is
established before the rejected candidate; before/after are unexecuted rollback
observations. SetForm caller errors name form; caps report exact MaxForm* names
and PDF-080. Source font acquisition/save/reopen uses real sync/async APIs;
in-memory SetForm stays synchronous. Repeated-save and detached snapshots have
not been compared. The Full ABeeZee input retains its complete OFL notice.

## Buttons

I42-03 is **implemented — verification deferred** in the button section of
`/forms/create`. Eight recipes cover checkbox repeated widgets, ordinal Opt
exports, ordinary/exported radios, unison, NoToggleToOff, inert captioned
pushbuttons and widgetless data. V and DV are independent state names; exports
are separate strings. Opt uses canonical widget ordinals. Without Opt, repeated
checkbox widgets share an on-state. Selected duplicate radio states require
RadiosInUnison. NoToggleToOff requires selected current and reset values.

```csharp
builder.SetForm(new PdfFormDefinition([
    new PdfCheckBoxFieldDefinition("consent.agree", [
        new PdfFormButtonWidgetDefinition(
            new PdfFormWidgetDefinition(0, new PdfPageBox(30, 650, 180, 700)), "Yes")
    ]) { Value = "Yes", DefaultValue = "Off" }
]), token);
```

Each checkbox/radio widget has exactly Off/on AP/N states with empty Form streams.
These are structural placeholders, not visible checks or circles. AS matches the
chosen state. Pushbutton captions are inert and carry no action or generated AP.
Eight narrow controls cover reserved Off, incomplete/nonordinal exports,
inconsistent checkbox states, ambiguous radios, NoToggleToOff, unknown values and
invalid flags. Initial valid state precedes the rejected SetForm candidate.

## Choices

I42-04 is **implemented — verification deferred** in the same page's choice
section. Seven recipes cover combo/editable combo, single/multiple lists, duplicate
options, widgetless/empty fields and already sorted options. Constructors accept
`FullName`, `IReadOnlyList<PdfFormChoiceOption>` and `PdfFormTextStyle`. Combo
Value/DefaultValue use **display strings**, distinct from ExportValue. A
noneditable combo must select one unambiguous displayed option; editable combos
may retain arbitrary admitted Unicode text without a glyph/display promise.

Lists use sorted, unique SelectedIndexes and DefaultSelectedIndexes with explicit
MultiSelect and TopIndex. Current I retains duplicate-option identity. DV stores
display strings; ambiguous native default indices remain unknown rather than
invented. The duplicate recipe demonstrates authored default index1 and reopened
empty default indices with the exact default string retained. Sort requires
already ordinally sorted display labels; it never silently reorders options.
Eleven controls cover ambiguity/export misuse, index/TI domains, flags, sort and
MaxFormOptions. Shared explicit Full/basic fonts and absent AP policy apply.

## Rich text and unsigned signatures

I42-05 is **implemented — verification deferred** in the same page's rich/signature
section. Assign `PdfTextFieldDefinition.RichText = new PdfFormRichText(xml, style)`;
plain V/DV remain independent fallbacks. The bounded inert body/p/span/b/i profile
requires XHTML/XFA namespaces and the declared version metadata. Literal admitted
CSS is preserved without HTML execution, font lookup or resource fetching. The
RichText bit is derived; authored rich text combined with Password is rejected.
Original RV/DS strings are preserved exactly, without visual equivalence claims.

`new PdfUnsignedSignatureFieldDefinition("approval.signature")` accepts common
flags and Widgets. Recipes include visible rectangles, a zero-area widget with
ordinary Print flags, and a widgetless field. SigFlags records signature-field
presence without AppendOnly. There is no V/DV, signature bytes, certificate,
Lock/SV or generated AP, and no signing/verification capability.

Three positive recipes save/reopen rich text, signatures and their combination.
Seven narrow controls cover malformed/out-of-profile/URI/DTD XML, rich-password
combination, signature flags and inverted rectangles. Signed/seed/lock native
boundaries remain explicit. Native password RV/DS is privately preserved while
public RichText is null with RichTextRedacted; preserving bytes is not erasure.

## Assembly and preservation lifecycle

The selected I42-06 profile has public-API and shared-Web regression coverage.
Its shared consumer is `/forms/assembly`, with fixed positive journeys and narrow
refusal controls. Actual acceptance results and limits are in the ledger.
Earlier minimal preservation remains distinct from these broader operations.

`PdfImportOptions.FormFieldNamePrefix` is a single admitted partial name, such as
`"first"`; it does not contain a period or trailing dot. A nonempty prefix becomes
a common ancestor. Repeating an import transaction uses independent fields and
needs collision-free explicit names; no implicit renaming or merge by label.
Within one transaction, representable repeated page occurrences share their
logical field/value and receive distinct widget occurrences. Originally widgetless
fields are included once per transaction, retaining nonvisual data. Unselected
unrelated field branches are pruned. A field split between selected/unselected
widget pages refuses under the strict partial-field policy.

Ordinal button Opt is tied to the native widget/state domain. Duplicating an Opt
widget cannot retain its original ordinal while creating a new physical ordinal;
silently renaming states would change V/DV/AS. Such repetitions refuse atomically.
The all-seven positive fixture places both radio widgets on nonrepeated page0;
the original radio split across pages0/1 supplies the [1,0,1] refusal. No hidden
padding widget, invented unnamed hierarchy or dropped field works around this
constraint. Unrestricted repetition remains named **I42-repeated-button-domain**
work, requiring an explicit projection/remapping contract. This bounded delivery
does not complete the broad form family or unrestricted repeated import.

Reorder, rotation, crop and BoxOnly resizing retain widget identity/default-space
rectangles. ScaleContent stages transformed rectangles with the page/link affine
mapping without changing values or regenerating AP. View-dependent NoZoom/NoRotate
or unsupported widget-rotation mappings refuse affected resizing. Ordinary stamps
remain page content and do not fill, flatten or alter field artwork.

Removing a page removes its widgets but retains logical fields, hierarchy and
values/defaults, even when widgetless. Ordinal button removals that cannot preserve
their state domain refuse. Whole-form SetForm replacement is explicit; null removes
current form data while preserving independent links/page content. Neither operation
erases source buffers, retained snapshots, unrelated copies or historical revisions.
Ordinary rewrite should retire unreachable form objects from output; retention
inside an owner must remain funded until actually released.

Source-close journeys preserve AP/DR/MK and private data, save twice, reopen,
and apply typed Info/rotation revisions. Revision removal of a blank page is
separate from removal of a widget page: the latter refuses because the revision
API has no field-tree update request. Existing revision wrapping reports PDF-004
at SaveRevision[Async]. Signed/tagged/seed/lock/XFA/action/recovery boundaries stay
binding. Downloads contain fixed synthetic password/rich data and may retain
history; public snapshots redact password V/DV/RV/DS independently.
The widget-removal revision control authors an unsigned form without
optional-content catalog state, so the existing indeterminate-signature-impact
guard does not mask the field-tree refusal. The layered original input still
retains its optional-content state and that earlier guard remains binding.
Fixed original lifecycle inputs encode Info strings explicitly as UTF-16BE;
their values and the strict reader's admitted encoding profile are unchanged.

Controls isolate partial fields, name collision, view-dependent scaling, ordinal
button removal/repetition, aggregate widget limits and revision widget removal.
Valid setup precedes the narrowly caught operation; before/after are observations,
not assertions. Owner and import limits fund resource copies, private redacted
data, hierarchy, widgets, AP, work, deadline and candidate overlap.

The original I42 delivery ran no tests, builds, requests, output/appearance/render
checks or performance measurements. The original fixture writer only authored bytes; its literals
are source declarations, not verified library results. Source/demos/docs are
integrated. The current scoped R2 results above supersede that historical execution
state only for their stated coverage; broader release evidence remains separate.
