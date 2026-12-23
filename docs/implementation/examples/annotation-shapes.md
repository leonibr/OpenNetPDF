# Square and Circle annotations

I45-08 and I45-09 are **implemented — verification deferred**. The shared Web
`/annotations/shapes` page offers fixed journeys and refusal controls for each
subtype, with `shape=square` or `shape=circle`. Automated public-boundary tests
cover selected cases; current build/test results and remaining failures are in
the execution ledger.

```csharp
builder.AddAnnotation(0,
    new PdfSquareAnnotationDefinition(new(60, 540, 500, 720))
    {
        Border = new(3, PdfAnnotationBorderStyle.Dashed, [6, 3]),
        InteriorColor = new([.2, .6, .8]),
        Contents = "Independent caller-supplied comment"
    }, token);
builder.AddAnnotation(0,
    new PdfCircleAnnotationDefinition(new(90, 300, 470, 480)), token);
```

The page already exists. Square paints an inset rectangle; Circle paints an
ellipse with four cubic arcs and does not require equal dimensions. The complete
stroke and fill fit Rect. Black solid outlines and transparent interiors are the
defaults. Explicit Solid/Dashed borders, device colors and Normal opacity select
the canonical artwork. Zero width or empty outline color paints no outline;
explicit interior fill can remain. Comments are metadata, not painted captions.

Typed native snapshots preserve IC, BS/legacy Border, optional RD and raw BE
facts separately from N/R/D artwork and state selection. RD order is left, top,
right, bottom; finite nonnegative differences must leave a positive inner box.
HasBorderEffect distinguishes absence from an empty dictionary. Missing S/I stay
absent; solid BE intensity is retained as an ignored fact. Cloudy/unknown effects,
measurement and external-data semantics have explicit unsupported boundaries.

Authoring, whole same-subtype replacement, removal with owned popup, native
preservation, source-close repeated import and selected page/save lifecycle are
integrated. Replacement deliberately selects a complete canonical design.
Uniform fallback scaling transforms stored style and RD; if neither BS nor Border
was present, it can materialize the scaled implicit width-one solid border.
Nonuniform fallback scaling refuses, as do nonuniform changes to nonzero scalar
styles that cannot represent their affine image. Native AP framing remains
independent of stored style facts.

The fixed journeys include fill/dash/opacity/zero-width designs, popup edits,
native metadata and fallback, RD scaling with and without AP, source closure,
page reorder/rotation/crop/resize/removal, two saves and reopen after builder
closure. Narrow controls expose owning geometry/quota/type/profile diagnostics;
an orphan structure key belongs to PDF-055 strict annotation inventory. Unexpected errors and
cancellation propagate. Reports are observations without output assertions.

Finite annotation, resource, import, output, work, storage and deadline limits
apply before publication. Locked/reply/group/tagged editing holds remain binding;
popup children are not independent editable members. Removing an annotation is
not redaction or secure erasure. Independent rendering, interoperability and
performance remain unverified.
