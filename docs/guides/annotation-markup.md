# Text markup annotations

I45-02 Highlight, I45-03 Underline, I45-04 StrikeOut and I45-05 Squiggly are **implemented —
verification deferred**, including native admission/inventory, authoring,
replacement/removal, actual APs, source-independent import and page/save lifecycle.
Each subtype has fixed Web journeys and refusal controls. Automated
public-boundary tests cover selected cases; current build/test results and
remaining failures are in the execution ledger.

Squiggly paints an actual oriented triangular wave below P1→P2 with butt caps
and bevel joins. Each half wavelength alternates offset amplitude/zero along the
right normal; a partial final segment preserves its interpolated phase. Positive
amplitude/wavelength and full stroke fit bind; actual vertex expansion is charged
before allocation. A tiny wavelength can exhaust the point quota rather than
creating an unbounded path. Native wave parameters are not invented from AP data.

The shared Web route is `/annotations/markup`. Each subtype has a section in the
same sample project, with synchronous/asynchronous I/O choices, reports, PDF
downloads and narrow refusal controls. Console examples come later.

## Authoring and appearances

The existing annotation owner appends, replaces and removes supported subtypes
through `AddAnnotation`, `ReplaceAnnotation` and `RemoveAnnotation`. Current page
annotation indices are local positions, not durable handles. Whole replacement
keeps the parent's slot and selects new canonical metadata/geometry/appearance;
changing subtype requires remove/add. A parent owns its optional Popup.

```csharp
var quads = new PdfAnnotationQuad[]
{
    new(new(40, 650), new(210, 650), new(210, 670), new(40, 670))
};
var index = builder.AddAnnotation(0,
    new PdfHighlightAnnotationDefinition(new(30, 640, 220, 680), quads)
    {
        Contents = "A caller-supplied comment",
        Opacity = .4m
    }, token);
```

This Highlight API requires an existing target page. Coordinates use unrotated page
default user space. Caller quads are finite, nondegenerate, convex and
counterclockwise in P1–P4 order, with baseline P1→P2. All geometry and painted
stroke extents must fit the positive-area Rect. Inputs are snapshotted under
finite work/storage/point limits before publication.

Highlight paints the actual quad regions with Multiply blending and a yellow
default. Underline paints solid butt-capped strokes along each oriented P1→P2
baseline, with a black default and explicit `StrokeWidth` greater than zero and
at most 1000. StrikeOut uses that same width/default contract and connects the
P1/P4 and P2/P3 midpoints, producing an oriented center line. No horizontal-axis
assumption replaces a sloped baseline. Nullable
color selects the actual subtype default; an empty color is explicitly
transparent. Opacity affects the generated appearance. Comments, author/date
metadata and inert rich XML are independent data, not painted comment text.

## Native preservation and lifecycle

Native snapshots retain raw QuadPoints in producer order. Common producer layouts
are not normalized into the canonical authoring order and do not receive guessed
replacement artwork. Normal/state/rollover/down appearance facts and retained
programs remain distinct from metadata; their presence proves no visual fidelity.
Native StrokeWidth is not invented by examining appearance contents. For line
markup, missing/unmatched usable normal AP preserves native fallback during
unchanged read/copy/save, but any nonidentity ScaleContent refuses that profile
under `I45-markup-fallback-scaling`; stored border values cannot establish an
unknown viewer stroke construction. Broader fallback scaling remains future scope.

Complete integration must preserve ordered Link/Widget/markup/Popup ownership,
safe resources, native geometry and optional metadata through source closure,
repeated import, replacement/removal, page reorder/rotation/crop/scale and repeated
save. Crop/rotation retain default user coordinates. Stored NoZoom/NoRotate
profiles can impose explicit scaling holds; a note's intrinsic fixed-view
behavior is not applied to all markup. Tagged, signed, locked, reply/group and
external-reference edit holds remain binding.

Limits for annotation counts, nodes, points, text, appearances and depth combine
with content, source/import/output, accounted storage, operation/lifetime work and
deadline limits. Removing an annotation is not secure erasure or redaction.

## Prepared observations and remaining evidence

The fixed journeys cover canonical and oriented geometry, multiple quads,
opacity/transparent painting, owned popups, whole replacement/removal, original
native producer order and appearances, source-close import and page lifecycle.
Reports collect detached snapshots and reopen two saves after builder closure;
they make no equality, rendering or interoperability assertion. Malformed native
quads refuse during actual Open/OpenAsync admission. Caller controls isolate
invalid geometry, opacity/stroke inputs, locked edits and the point quota.

All four selected text-markup subtype paths are integrated. Independent rendering,
interoperability and performance remain unverified. Separate
integrated guides cover [Square/Circle](annotation-shapes.md),
[Polygon/PolyLine](annotation-paths.md), [Stamp](annotation-stamps.md) and
[styled links](annotation-links.md). These examples neither locate text nor
establish accessibility, flattening, sanitization or release readiness.
