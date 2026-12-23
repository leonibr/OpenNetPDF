# Polygon and PolyLine annotations

I45-10 and I45-11 are **implemented — verification deferred**. The shared Web
`/annotations/paths` page uses `kind=polygon` or `kind=polyline`, with fixed
journeys and refusal controls. Automated public-boundary tests cover selected
cases; current build/test results and remaining failures are in the
execution ledger.

```csharp
builder.AddAnnotation(0,
    new PdfPolygonAnnotationDefinition(new(40, 520, 550, 745),
        [new(100, 600), new(260, 700), new(470, 610), new(360, 570)])
    {
        Border = new(3),
        InteriorColor = new([.2, .65, .85])
    }, token);
builder.AddAnnotation(0,
    new PdfPolyLineAnnotationDefinition(new(40, 300, 550, 500),
        [new(100, 350), new(280, 450), new(470, 380)])
    {
        Border = new(3),
        StartEnding = PdfLineEndingStyle.Circle,
        EndEnding = PdfLineEndingStyle.ClosedArrow
    }, token);
```

The target page already exists. Polygon requires at least three ordered vertices,
closes the last edge and uses nonzero fill. Repeated vertices and self intersections
retain their actual path order. PolyLine requires at least two vertices and stays
open. Its ten ending styles use the first/last nonzero segment directions; explicit
InteriorColor fills closed endings and never fills the open main path. Geometry
is not sorted, smoothed or stretched. Rect contains complete stroke/endings/fill.
Default outlines are black with transparent interiors; solid/dashed borders,
explicit colors and Normal opacity are supported. Zero width omits outlines.

Native inventory preserves ordered Vertices, IC, raw ending names and recognized
values, intent, border-effect presence and optional raw values, popup/reply facts
and actual N/R/D appearances. Polygon LE and PolyLine solid BE are inert stored
facts, not inferred painting. Unknown PolyLine endings require a usable normal
AP. Measurement, external data, cloudy/unselected effects and unknown-ending
fallback retain named unsupported profiles.

Atomic authoring, whole same-subtype replacement, removal with owned popup and
selected import/page/save/resource lifecycle are integrated. Uniform Polygon
fallback scaling transforms styles and can materialize a scaled implicit
width-one solid BS when neither BS nor Border existed. Nonuniform Polygon
fallback scaling refuses. PolyLine without a usable normal AP refuses every
nonidentity scaling. Nonuniform transforms of nonzero scalar styles retain
their separate representation hold, even when native AP exists.

Fixed journeys cover canonical/dashed/filled/transparent/zero-width/opacity and
oriented paths, self intersections or ending vectors, popup and replacement,
native metadata/fallback/scaling, source-close repeated imports, page edits,
two saves and reopen after builder closure. Controls catch only the expected
owning operation diagnostics; valid setup and cancellation stay outside catches.
Reports expose detached observations without assertions or fidelity claims.

Finite point, annotation, source, content, import, output, work, storage and
deadline limits apply before allocation/publication. Locked/group/reply/tagged
editing holds remain; popup children are not independent editable members.
Comments do not become captions. Removal is not secure erasure. Independent
rendering, interoperability and performance remain unverified.
