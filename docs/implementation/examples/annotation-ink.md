# Ink paths

I45-06 is **implemented — verification deferred**. Typed native inventory,
bounded path capture, authoring/replacement/removal, actual appearances and page/
import/save lifecycle are integrated with the Web consumers. Automated
public-boundary tests cover selected cases; current build/test results and
remaining failures are in the execution ledger.

The shared Web project exposes `/annotations/ink`, with fixed journeys and
narrow refusal controls. Console examples come later.

## Authoring contract

```csharp
builder.AddAnnotation(0,
    new PdfInkAnnotationDefinition(new(30, 630, 230, 740),
        new PdfAnnotationPoint[][]
        {
            [new(45, 650), new(100, 700), new(200, 660)],
            [new(60, 720), new(190, 720)]
        })
    {
        Border = new(3, PdfAnnotationBorderStyle.Dashed, [6, 3]),
        Contents = "Independent caller-supplied comment",
        Opacity = .5m
    }, token);
```

The target page must exist. Each caller stroke has at least two finite points in
unrotated default user space, within the authoring coordinate envelope. Straight
segments connect points without implicit closure; independent strokes remain
independent. Round caps and joins apply to actual painting. The full painted
width fits Rect; invalid geometry refuses before publication. Path collections
and their points are snapshotted under work/storage/point budgets.

Solid and Dashed are the selected authoring border styles. Black is the default;
empty color is explicitly transparent. Opacity is applied by the appearance's
actual graphics state. No handwriting recognition, smoothing, pressure inference
or invented author/date is performed. Contents, rich XML and popup comments
remain independent data, not painted text.

Border.Width zero means no ink painting, not a PDF graphics hairline. Selected
dash components are nonnegative and at most 1000, with a nonempty/non-all-zero
array for Dashed. Missing or unmatched usable normal AP retains native fallback
during unchanged read/copy/save, but nonidentity scaling refuses that profile
until its fallback transform is explicitly supported.

## Preservation, editing and demonstrations

Native inventory retains InkList path order, admitted markup metadata, stored
BS/legacy Border facts and distinct N/state/R/D appearance facts. Existing AP
programs are retained without claiming they match the stored paths. Odd native
coordinate counts are malformed and refuse during Open/OpenAsync; valid
unselected degenerate path profiles remain explicit unsupported profiles.

Whole same-subtype replacement selects new canonical paths/metadata/AP and keeps
the parent's slot. Removing a parent removes its owned Popup. Current annotation
indices are local positions, not durable handles. Locked, reply/group, tagged,
signed and external-reference edit holds remain binding. Other Link, Widget,
note and annotation owners retain their ordered slots.

Fixed journeys prepare independent paths, dashed painting, opacity, transparent
color, owned popup, replacement/removal, original native paths/AP states,
source-close repeated import and page lifecycle. Lifecycle includes reorder,
rotation, crop, supported scaling and unrelated-page removal. Two saves are
reopened for detached projections after sources and builders close. Reports are
observations without equality, rollback, rendering or interoperability assertions.

Controls isolate no paths, one-point paths, outside geometry, stroke overflow,
unsupported authoring border, invalid opacity, locked removal, point limits and
native odd coordinate counts. Only the owning expected failure is caught;
unrelated failures and cancellation propagate.

Annotation count/node/point/text/AP/depth caps combine with ordinary source,
content/import/output, work/lifetime/storage and deadline limits.
Independent rendering, interoperability and performance remain unverified.
Removing ink is not secure erasure, redaction or sanitization. These journeys do
not establish annotation flattening, accessibility conformance or viewer popup UI.
