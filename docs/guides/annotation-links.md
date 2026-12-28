# Styled links and annotation-index edits

I45-13 is **implemented — verification deferred**. Core, Web and docs are integrated.
The shared `/annotations/links` consumer has fixed journeys, author/edit controls
and a native nonuniform-style control. Automated public-boundary tests cover
selected cases; current build/test results and remaining failures are in the
execution ledger.

```csharp
var link = new PdfLinkAnnotation(new(60, 540, 520, 700),
    new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit)),
    Contents: "Independent caller-supplied comment");
int index = builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(link)
{
    Border = new(4, PdfAnnotationBorderStyle.Dashed, [6, 3]),
    Color = new([.1, .4, .7]),
    HighlightMode = PdfLinkHighlightMode.Outline
}, token);
builder.ReplaceAnnotation(0, index, new PdfLinkAnnotationDefinition(link)
{
    Border = new(3, PdfAnnotationBorderStyle.Underline)
}, token);
builder.RemoveAnnotation(0, index, token);
```

The page exists. Link supplies the immutable rectangle and existing I35 target.
Its comment, Print and optional-content values initialize inherited definition
metadata; explicit definition initializers can override those metadata values.
There is one navigation owner and ordered Annots sequence, not a second link
store. Indices describe the current complete sequence including notes/widgets.
Local, named and inert URI targets retain I35 validation. No target is followed
and no visible caption is inferred from Contents.

Border defaults to width zero, Color to black, HighlightMode to None and Quads
to empty. Actual canonical APs support all five styles. Solid/Dashed rectangles
are inset by half width; Underline paints the bottom segment with butt caps.
Beveled and Inset use four filled trapezoid bands with opposite top/left versus
bottom/right lighting. Device components mix halfway toward white or black for
this explicit generated design; it is not a native-viewer fidelity claim.
Empty color or zero width paints nothing. There is no interior background.
Complete vector geometry fits the bounded Rect, with exact inward inset proof.

Caller quads are copied and validated as bounded convex counterclockwise hit
regions. They do not change the Rect border. Native raw quad order and actual
AP/state/resources remain separate preserved facts. Four highlight modes map
None/Invert/Outline/Push to viewer N/I/O/P metadata; generated R/D interaction
artwork and runtime event simulation are not implied.

Basic SetPageLinks remains invisible and uses the same owner with explicit
Border[0 0 0]/HNone and a real q/Q-only normal AP. A unit BBox/empty Resources
preserves its existing broad finite-positive Rect domain without new vector
operands or Rect-span arithmetic. New PdfLinkAnnotationDefinition retains its
bounded vector profile. Bulk replacement honors Locked/LockedContents; it cannot
bypass annotation-index editing restrictions.

Supported resize stages actual BS/legacy Border widths, dash values and radii
together with Rect/quads and detached metadata. Nonuniform nonzero scalar styles
refuse PDF-043 I45-link-nonuniform-border-scaling before mutation. Native artwork
identity remains intact. Caller replacement deliberately chooses complete new
canonical artwork, rather than silently redesigning a retained native AP.
Retirement of unshared obsolete authored Link APs is staged against retained
typed roots before publication/refunds; shared native resources are not guessed
unreachable. Existing structure ownership and unsafe-action holds remain binding.

Fixed journeys cover styles/colors/highlighting/quads/targets, explicit metadata
overrides, mixed basic links and notes, wide basic rectangles, bulk/index edits,
original native BS and legacy Border, uniform scaling, source-close repeated
imports, page edits and two saves. Reports reopen after source/builder closure
and contain observations without assertions. Narrow controls isolate the owning
edit or native-style ResizePage diagnostic; cancellation/unexpected errors propagate.

Finite navigation/annotation/source/content/import/output/work/storage/deadline
limits apply before publication. Removing links is not redaction or secure
erasure. Independent rendering, interoperability and CPU/memory performance
remain unverified.
