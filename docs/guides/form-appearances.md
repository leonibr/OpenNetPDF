# Filling and form appearances

The selected I43-01–05 filling and appearance profiles have public-API and shared-Web
automated coverage. Actual R2 row 2 acceptance commands, host, results and limitations
belong in the execution ledger. The shared Web sources are
`/forms/fill` and `/forms/appearances`, backed by atomic Core value/appearance/resource
publication. Independent rendering and visual fidelity remain unverified.
[Selective flattening](form-flattening.md) uses the same appearance planner;
its row 3 acceptance and the named pending extensions remain separate.

## Values and explicit styles

```csharp
builder.FillForm([
    new PdfFormTextUpdate("profile.name", "After fill")
], new PdfFormAppearanceOptions
{
    Styles = [new PdfFormAppearanceStyle("profile.name")
    {
        TextStyle = new PdfFormTextStyle(font, 12, .1m, .2m, .4m)
    }]
}, token);
```

`font` must already belong to the destination builder. Initial authored fields
can retain their eligible style; native DA-only Standard14 resources are inert
preservation data, not available font programs. No host lookup, automatic imported
font re-registration, family guessing or implicit resource fetch is introduced.
The plain-text path uses the registered font's actual metrics/encoding.

Fill resolves exact logical FullNames. Unknown/duplicate names and incompatible
update variants refuse. V changes without changing DV, names, flags, options,
geometry or captions. A null value removes effective V rather than exposing an
inherited old value. ReadOnly/LockedContents protections remain binding. Required
is metadata, not automatic submission validation. New nonempty password values
and rich password updates remain forbidden.

Rich payload updates preserve the existing field flags too. A nonnull current
value in a field with the RichText flag requires a matching `RichText` payload;
omitting it is an `ArgumentException` for `updates`, before mutation. Clear the
current value with null Value/null RichText, or use `SetForm` for structural flag
changes. Stored defaults and previously detached snapshots remain independent.

All widgets of the selected logical fields, including compatible unnamed native
representations, commit values and artwork together. Widgetless values need no AP.
There is no successful value-only fill that leaves stale artwork or merely asks
a viewer to generate it. A failure must preserve the old value, AP/resources,
font-use state and retained snapshots. Filling is an in-memory synchronous operation;
font acquisition, import and save retain genuine async I/O.

## Native design and generated artwork

`RegenerateFormAppearances(options, token)` regenerates selected artwork without
changing values. Its FieldNames null selects all logical fields; empty selects
none. Fill uses update names and requires options.FieldNames null. Styles can
target a field default or a specific current widget ordinal; an override replaces
the complete style rather than silently merging it.

Per-widget styles belong to the widget's appearance resources. Pure widgets do not
receive field-level DA entries: those would change the ownership of noninherited
choice options and rich metadata when reopened. The field DA remains the selected
field-default or first-widget style. Native N/R/D entries that shared one program
retain that sharing within each updated widget.

Default native plain-text editing preserves admitted decoration/resources and
replaces one unique balanced `/Tx BMC … EMC` variable region. Missing or ambiguous
regions, unclassified value-dependent decoration and incompatible R/D artwork
refuse unless the separate canonical replacement permission applies. No old
value-bearing text may remain behind the new value. Native resources receive
collision-free bindings without overwriting an existing name.

Default preservation retains admitted native BBox/Matrix, Group and stream OC.
Generated variable content maps through the inverse ISO appearance transform into
the native coordinate frame and stays inside its retained clipping/ink bounds.
Nonzero origins, reflection, rotation or shear alone are not grounds for redesign.
Noninvertible/nonfinite/unrepresentable mappings and unsafe fit refuse atomically.
The initial native classifier rejects ambiguous marked content/state leaks and
unclassified text/Do/gs/cm/sh/clipping outside the variable region. The supported
font path uses actual conservative TrueType component or CFF Type2 ink bounds.
CFF reuses the existing bounded interpreter's binary64 design-space contract;
this is not independent raster or viewer evidence. Point-attached and device-grid-
rounded TrueType compounds remain explicit unsupported ink profiles.

The form journeys explicitly register fixed licensed
[I43 font derivatives](../../samples/OpenNetPdf.Samples.Web/Fixtures/I43/FORM-FONTS.md).
Sans and Text fixtures contain a fixed basic-ASCII repertoire with outline/layout
closure; Full embeds that entire supplied font, rather than the larger original
source font. The Arabic fixture keeps its named repertoire and joining closure;
the Korean derivative omits the documented unsupported legacy name records.
Original I27/I28/I29 fonts remain unchanged. There is no runtime
normalization, host substitution or Full retry. Core continues refusing unsupported
cmap, table, name and compound-glyph profiles. Basic ASCII rich appearances use
their complete ToUnicode mappings; shaped appearances retain logical ActualText.
Sample builders/reopen settings keep their existing finite caps, including the
1 MiB output cap. Supported text can still exceed a caller's work/content budget;
no larger default or new performance claim follows from these examples.

`ReplaceNativeAppearance = true` explicitly authorizes canonical redesign: white
background, one-point black inside border, two-point additional padding and the
chosen text color. It is not an implicit consequence of selecting a font. Widget
rotation/flags/OC remain meaningful. Normal, rollover and down appearances must
stay consistent; their presence alone does not prove current-value consistency.

The initial demos cover text, alignment, native Tx preservation, explicit redesign,
widgetless data and regeneration. Original byte-authored native inputs also cover
nonzero BBox origins, reflection with shear, quarter-turn Matrix and nonisolated
Group/stream layer metadata, with N/R/D sharing and two widgets. The same Full
licensed ABeeZee program is embedded; their writer uses only Python's standard
library and never parses generated PDFs. Ambiguous Tx and outside-Tx text have
separate narrow controls. These are source declarations, not verified geometry.
A native journey saves/imports into a new owner,
closes the original source, supplies an owned font and edits the imported form.
Later bounded auto-sizing/layout expands this section as implemented. Fixed-size
text must fit; clipping entered characters is not a successful fallback.

## Bounded text layout

I43-02's selected profile has automated behavior coverage. The same fill/appearance pages include nine fixed layout
recipes: multiline, comb, single-line auto-size, Arabic, Japanese, simplified Chinese,
Korean, inert file-select and empty password clearing. Their initial I42 field uses
the eligible Full basic Text fixture; international appearance styles explicitly
register the licensed fixed typography/derived Subset fonts. No silent Full retry or
host fallback occurs. Arabic uses the Latin primary followed by the fixed
Amiri-derived face for the marked `للّه` joining context, with an explicit
RTL/Arabic profile. Other original compound profiles remain refused; the sample's
BEH control exercises that boundary. CJK coverage remains the named
existing I29 profiles, not a universal-script or universal-font claim.

Current generated appearances may use admitted Subset fonts. The declared DA
font remains the chosen field-default/first-widget primary even when a fallback
paints the value; actual AP runs own their font/glyph resources. An unpainted DA
font can retain its valid minimal resource closure. This does not promise that
a viewer can render arbitrary future edits from the subset DA. A later library
fill must admit and plan the actual glyphs again. I42 structural DA-only authoring
still requires the Full/basic profile.

Wrapping follows Unicode17 default legal breaks, preserving hard separators and
text-node whitespace without normalization. Greedy lines reshape at their actual
boundaries without splitting a grapheme/joining context. The entire text must fit;
static AP generation does not add interactive scrolling. Comb admits a single
LTR/nonjoining scalar/grapheme per cell and centers actual advances. Complex
joining/bidi comb profiles refuse instead of separating the context.

Auto-size's initial guaranteed profile is a proven monotonic fixed-plan,
nonwrapping single line or LTR comb, including a fixed clip-containment proof.
It uses 1/64-point candidates from one point to the smaller of 1000 points and
inner height, with at most 16 search trials plus final confirmation. Native
size-zero mapping without that proof refuses while fixed-size geometry remains
supported. Multiline/contextual/fallback auto-size is a **pending required
extension**, with explicit refusal demos; no heuristic sampled size is described
as the largest fitting size. Every
trial, line, widget, glyph, fallback font and candidate shares the operation's
actual work/storage and layout limits. Failed trials retain consumed work; there
is no budget reset per widget or guessed font coverage. File-select remains an
inert value. Password clearing cannot introduce nonempty text or erase DV/history.

## Buttons, choices and rich appearances

The same two Web pages include I43-03 buttons, I43-04 choices and I43-05
rich/push/signature sections, with automated behavior coverage for the selected
profiles. Prepared downloads alone are not verification evidence.

Checkbox requests select native on-state names; null and explicit Off remain
different values. Radio requests use current widget ordinals, preserving export
text, unison and NoToggleToOff rules. The eight button recipes include generated
vector off/on artwork and native state reuse, with four narrow refusal controls.
Buttons use actual marks rather than empty structural placeholders or font glyphs.

Combo values use stored display strings. Lists use exact ascending unique indices,
preserve option order/defaults and retain or explicitly set TI. Eleven choice
recipes include duplicate labels selected by index, scrolling, widgetless data,
empty selection, regeneration and explicit Japanese/Arabic fonts. Ten controls
cover domain, ambiguity, newline and fit boundaries. Fixed-size list rows use
actual font metrics, dark-blue selection backgrounds and white selected text;
the final partial row clips. Static artwork adds no interactive scrolling.
Empty selection still paints visible labels; an Opt-empty visible list has real
background/border and balanced empty variable artwork. Only widgetless fields
omit appearance work. All affected N/R/D streams commit together.
The original ambiguous-list input has duplicate display strings, V without I,
and no AP; regeneration must refuse ambiguity rather than select a row by guess.
Duplicate DV display labels also remain unchanged, but their reopened default
indices are empty when ambiguous: PDF has no separate default-I array. The exact
current selection still has I; native default indices are never guessed from DV.

Nine rich/push/signature recipes use literal admitted styles, actual registered
regular/bold/italic faces, color, alignment, decoration and baseline placement.
Rich RV and plain V must agree exactly. Five controls isolate inconsistent
projection, missing bold-italic face, family mismatch, rich auto-size and native
replacement permission. Push captions have normal/rollover/down variants without
actions. Unsigned signatures use neutral visible boxes, zero-area empty artwork
or widgetless data; no signing, certificate or validity badge is implied. Native
rich replacement requires explicit permission. No synthetic face or host font
lookup substitutes for an absent admitted font.

## Retention and deferred evidence

The shared pages also include seven fixed native password-clearing journeys.
They distinguish nonempty/empty DS, RV+DS and absent rich metadata, with direct
null/empty fill and FDF null clearing. The source closes before editing; an
empty-current-value regeneration, two saves and a redacted reopen projection
follow. Public RichText stays null while RichTextRedacted truthfully describes
remaining private RV/DS presence, including empty DS, independently of V/DV
redaction flags. A nonempty redacted current password still refuses regeneration.
Only synthetic fixed data is used. Automated tests exercise the public reports and
direct fill/regeneration paths; they assert redacted snapshots after source closure,
mutation and reopen, including retained empty/nonempty DS presence.

Filling/regeneration is neither flattening nor sanitization. DV, unrelated fields,
private native data, source buffers, historical revisions and previous snapshots
can retain other values. The later flattening API has explicit visual/data-retention
reports and cannot claim secure erasure. Unsigned signature fields remain unsigned;
tag/signature/seed/lock/XFA/action boundaries are preserved.

Existing form/font/content/object/storage/work/lifetime/deadline/cancellation limits
apply to every candidate, widget, font resource, retained native program and output
stream. All fit/layout attempts share one operation budget. Counted delivery still
requires integrated Core behavior, demos and limitations, followed by the scheduled
unified batch review. The ledger records actual builds and behavior/regression tests.
No independent renderer, visual comparison, benchmark, fuzz or release/package check
is supplied by row 2 acceptance. Prepared reports and downloads alone are not evidence.
