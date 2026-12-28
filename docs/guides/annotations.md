# Text notes and owned popups

I45-01 is **implemented — verification deferred**. Models, seven vector-icon
appearances, reader/builder APIs, native preservation and page/import/resource
lifecycle are integrated with the shared Web section. No rendering or
interoperability claim has been established.

The shared Web route is `/annotations/notes`, with fixed journeys and narrow
refusal controls. Automated public-boundary tests cover selected cases; current
build/test results and remaining failures are in the execution ledger.

## Authoring and inventory contract

The settled API appends, replaces or removes annotations by their current page
Annots index. The Text parent owns its optional Popup; direct Popup editing is
refused. Whole replacement keeps the parent identity/slot, stages a new canonical
appearance and replaces the owned popup atomically. Changing subtype requires
remove/add. Indices are local to the current sequence or detached snapshot.

```csharp
int index = builder.AddAnnotation(0,
    new PdfTextAnnotationDefinition(new(30, 650, 54, 674))
    {
        Name = "sample-note",
        Contents = "A caller-supplied comment\rSecond paragraph",
        Author = "Sample author",
        Icon = PdfNoteIcon.Note,
        Popup = new(new(65, 490, 285, 640), Open: true)
    }, token);

var annotations = builder.GetAnnotations(0, token);
```

The target page already
exists. Caller-supplied Contents uses CR paragraph separators; LF is an explicit
authoring refusal. Native admitted strings remain unchanged. Name/NM is metadata,
not object identity. Author, dates and identifiers are never fabricated. The
optional rich body is inert admitted XML; it need not equal plain Contents and
is not painted as note text. XML markup and URI data stay encoded/inert in reports.

Reader `GetAnnotations`/`GetAnnotationsAsync` and builder `GetAnnotations` return
detached immutable ordered snapshots. Link and Widget slots retain their actual
owners alongside Text/Popup. Widget annotation metadata grants no field-value
editing authority. Text snapshots retain stored icon name, author/subject/dates,
RC/DS, opacity/color, reply/state/intent and popup indices as admitted. Actual
N/R/D/AS presence and state names do not prove appearance fidelity. Separate
stored legacy Border and BS values remain distinct.

## Appearance, ordering and lifetime

The canonical note design paints one of Comment, Key, Note, Help, NewParagraph,
Paragraph or Insert as a bounded vector icon. It paints no comment text and uses
no installed font or external resource. Empty color means transparent, distinct
from black. Native missing AP/unknown icon names retain admitted viewer fallback;
Core does not claim to reproduce a viewer's popup window or opening behavior.

Text notes intrinsically use fixed-size upright icons regardless of stored
NoZoom/NoRotate flags. Supported page scaling moves the upper-left anchor while
keeping icon and popup UI dimensions. Stored flags remain truthful metadata,
separate from those intrinsic note semantics. Crop/Rotate preserve default user
coordinates and visibility/OC rules. Unsupported transforms must refuse before
mutating any page/form/link/annotation owner.
[Styled links](annotation-links.md) now stage native widths/dashes/radii with
ScaleContent and expose actual annotation-index edits. Nonuniform nonzero scalar
styles retain `I45-link-nonuniform-border-scaling`; an AP does not waive that limit.

One page-owned Annots sequence preserves interleaved links, widgets, note parents
and popups. SetPageLinks and SetForm must change only their owned slots. Ordinary
imports and repeated selected pages preserve independent note/popup/reply graphs,
remapping page/backlinks while safe AP resources can share owned payloads. The
PDF source can close before later edits/saves. Resource removal must consider
other annotations, fields and flattened ordinary page paints before retirement.
Common removal/replacement now retires newly unreachable live annotation/AP
objects and exact font/image uses before atomic publication. Shared surviving
payloads keep their generation's conservative allocation floor, registered font/
image handles still own source data, and imported metadata retains existing
accounting. Lifetime work/text budgets do not reset. See
[resource lifetimes](annotation-retirement.md) for bounded edit journeys.
No measured CPU or memory reduction is claimed.

Locked members, direct popup edits, reply/group members and external semantic
references impose explicit edit holds. No implied cascade deletion or review
approval occurs. Removing a note changes current reachability; source bytes,
revisions, old snapshots and other copies may retain its comment data. It is not
redaction or sanitization. Tagged, signed and executable-role boundaries remain
under their existing owning contracts.

## Prepared Web journeys and remaining evidence

Recipes: note, all seven icons, popup, rich comment, opacity, transparent color,
hidden flag, replacement/removal, mixed Link/Widget/Text order, source-close
repetition, fixed-view page scaling, native missing-AP fallback, unknown icon and
native reply/state metadata. The lifecycle journey includes reorder, Rotate,
Crop, ScaleContent and page removal. Downloads save twice, close their builders
and reopen both outputs for detached projections; those reports are observations.

Controls isolate LF comments, invalid rectangle/icon/flags, locked removal or
replacement, direct popup removal, referenced reply members and the point cap.
Setup precedes the narrow expected exception/diagnostic catches. No upload,
external URI launch, secret input, host path/font lookup or executable action.

Finite annotation count/node/point/text/AP/depth limits combine with existing
owner/content/import/output/work/storage/lifetime/deadline budgets. Automated
tests exercise selected Core and public HTTP workflows, including saved/reopened
snapshots. Independent rendering, interoperability and performance remain
unverified. Other delivered subtypes have separate guides for
[markup](annotation-markup.md), [ink](annotation-ink.md), [lines](annotation-lines.md),
[shapes](annotation-shapes.md), [paths](annotation-paths.md),
[stamps](annotation-stamps.md) and [links](annotation-links.md).
