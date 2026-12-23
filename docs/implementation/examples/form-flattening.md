# Selective form flattening

The selected I43-06 profile has public-API and shared-Web regression coverage.
The public implementation and `/forms/flatten` consumer integrate command/depth
accounting, painted AP/font ownership and all-kind appearance transactions.
Actual R2 row 3 commands, results and remaining limitations belong in the
execution ledger. Independent rendering remains deferred.

## Explicit visual and data choices

```csharp
var result = builder.FlattenForm(new PdfFormFlattenOptions
{
    FieldNames = ["profile.name"],
    DataMode = PdfFormFlattenDataMode.RemoveSelectedFields,
    AppearanceMode = PdfFormFlattenAppearanceMode.Regenerate,
    View = PdfFormFlattenView.Screen,
    Appearances = new()
    {
        Styles = [new("profile.name") { TextStyle = new(font, 12) }]
    }
}, token);
```

`font` must be an eligible live font registered with this builder. Selection uses
exact logical FullNames and includes every widget of each selected field across
pages and compatible representations. Null selects all fields; empty selects
none. Unknown/duplicate targets refuse. No form or empty selection has no effect.
Nested Appearances must have null FieldNames; the outer selection owns the scope.

Regenerate is the default and uses the same atomic I43 appearance planner, fonts,
layout limits and explicit native redesign permission as filling. It must not
publish new artwork before the rest of flattening is ready. PreserveExistingNormal
instead deliberately copies admitted normal artwork, selected by AS for button
state maps. It does not prove that native AP agrees with V. It forbids appearance
styles/replacement options and refuses missing/unsafe artwork or prohibited
password material; structural placeholders are not generated appearances.

RemoveSelectedFields removes selected widgets and field representations, including
their live V/DV/RV/DS/options. It prunes ancestors only when no independent surviving
semantics would be lost. RetainSelectedFields keeps selected data/hierarchy as
widgetless fields, without retaining AP as an unnoticed field attachment. Shared
resources still used by ordinary page painting or unselected fields stay owned.
Newly unreachable field/AP resources must leave the ordinary rewrite closure.

The detached result lists FlattenedFieldNames, RemovedFieldNames and
RetainedFieldNames in logical source order. RetainedFieldNames describes all
fields left in the resulting form. PaintedWidgetCount and SuppressedWidgetCount
make annotation handling explicit; UsedExistingNormal distinguishes copying
existing visuals from regeneration. These are API reports, not rendering evidence.

## Painting and refusal boundaries

Each painted widget uses the retained AP BBox/Matrix and ISO four-corner mapping.
Its matrix participates once; page Rotate/CropBox is not a second widget transform.
Existing page scaling must not be applied twice. Painting uses the existing
compositing reset/resource flow and retains admitted group/mask semantics,
including nonisolated groups. A bare Do without that context is insufficient.

Screen suppresses Hidden/NoView widgets. Print suppresses Hidden or Print-clear
widgets. Invisible alone does not hide the standard Widget subtype. ToggleNoView
and visible NoZoom/NoRotate widgets refuse when ordinary page content cannot
preserve their behavior. OC membership remains on painted invocations and inside
their AP; current layer visibility is not evaluated to discard content. Counts
describe selected annotation handling, not visible pixels.

Moving widgets into ordinary page content must preserve annotation paint order.
Selections that would reorder them against retained visible annotation artwork
refuse atomically. Links and other independent annotations remain intact. Tagged,
signed/certified, external semantic reference, XFA/action and locked-state guards
remain binding. An otherwise-empty ancestor with independent metadata that cannot
be represented safely is an explicit pending native profile, not silently erased.

Ordinary inventory traverses flattened AP as actual Form content with owned glyph
provenance. Occurrence editing of the new flattened-stamp representation remains
an explicit PDF-024 unsupported boundary until an owned rewrite is implemented;
it must not edit the wrong copied program. Page transforms, order/removal and
repeated saves still follow the ordinary owned page lifecycle.

## Shared web journeys and retention

The sample stages remove/retain/selective, existing-normal, all-seven field types,
Screen/Print, and original native offset/reflected/rotated/group-layer journeys.
Native sources close before destination edits. Journeys save twice and reopen
after builder closure; reports project detached redacted metadata. Narrow controls
cover selection/options, unavailable artwork, view-dependent flags and ordering.
Eight further lifecycle recipes cover authored/imported APs, form clearing or
replacement, explicit Japanese Subset/CID fonts and removed painted pages.
They exercise surviving AP/OC/font ownership through unrelated page removal
before two saves/reopen; the ledger distinguishes executed coverage from
unverified visual fidelity.
All inputs are fixed originals; no uploads, host fonts or external actions occur.

The fixed ASCII paint recipes, rich text and generated existing-normal source
use the licensed AMFormSans CFF font. Choice captions use AMFormText Regular.
Japanese uses its explicit licensed Subset/CID font, with a separate Latin face
for the English field. The zero-area unsigned signature is explicitly Hidden;
a visible zero-area signature is outside the generated-appearance profile.
Font choices do not relax ink or resource admission. In particular, ABeeZee
rounded-compound ink remains refused. Completed CFF program admission can be
reused for identical resolved font objects within one ordinary reader operation;
ToUnicode checks and per-use mapping quotas still apply. The
sample's bounded producer and reader options are explicit; library defaults stay
unchanged. These journeys do not establish that arbitrary fonts fit those limits.

Flattening is visual conversion, not sanitization or secure erasure. Painted
text remains extractable; retained-data mode deliberately keeps nonvisual values.
Historical source/revision bytes, caller buffers, previous snapshots and unrelated
metadata can retain other copies. No incremental flatten append or signing claim
is offered. Finite content/form/object/font/storage/work/deadline/cancellation
limits cover the whole staged operation, including decoded AP execution graphs.

Regression coverage observes selected field/default/widget facts, retention
reports, source-close/repeated-save ownership and atomic refusals through public
APIs. Deferred evidence includes independent rendering/compositing/geometry,
broad native/font corpora, measured resource behavior and excluded tagged or
signed workflows. Save/reopen through this library is not an independent oracle.
See [form appearances](form-appearances.md) and the status ledger.
