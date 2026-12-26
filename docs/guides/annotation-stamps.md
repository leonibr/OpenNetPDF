# Annotation stamps with supplied artwork

I45-12 is **implemented — verification deferred**. Core, documentation and the
shared `/annotations/stamps` Web consumer are integrated. Fixed
journeys and controls are available; current build/test evidence is in the
execution ledger. Independent visual fidelity remains unverified.

```csharp
// paragraph and image are live handles admitted by this same builder.
builder.AddAnnotation(0,
    new PdfStampAnnotationDefinition(new(60, 540, 520, 700),
        new PdfAnnotationStampText(paragraph, FontSize: 12, LineHeight: 14))
    {
        StampName = PdfStampName.Draft,
        Contents = "Independent caller-supplied comment"
    }, token);
builder.AddAnnotation(0,
    new PdfStampAnnotationDefinition(new(60, 300, 520, 480),
        new PdfAnnotationStampImage(image)), token);
```

The page already exists. Text retains the actual I29 paragraph's logical source,
glyphs, font/fallback selection and metrics in a private owned recording. Supplied
lines must fit inside two-point padding; horizontal centering is per line and
vertical centering uses measured ascent/descent, including actual ink bounds.
There is no wrapping, automatic font sizing, host font substitution or fabricated
glyph. Disposing the caller's paragraph after admission cannot invalidate the AP.

The fixed Latin captions and shared form/stamp handle use the licensed
AMAnnotationSans static ASCII derivative of the existing M PLUS1p input,
explicitly registered Full through the
basic TrueType path. Its original GIDs, outlines, hints and layout closure remain;
the fixed repertoire is not selected from live text. See the
[fixture notes](../../samples/OpenNetPdf.Samples.Web/Fixtures/I45/ANNOTATION-FONT.md).
The existing Korean derivative avoids unsupported redundant legacy identities.
These input choices add no font-profile admission or host-font lookup.

**Owned limitation (AM):** the `arabic` and `fallback-arabic` fixed Amiri journeys
do not currently produce artwork/PDFs. Original inputs exceed ShapeParagraph's
existing MaxWork; reducing their fixed layout repertoire would still retain
joining glyphs with the unsupported rounded-composite ink profile. Both positive
journeys are quarantined with that owner and limitation; active tests retain the
actual current refusal. Text, outlines, component flags and resource ceilings are
unchanged. An eligible licensed input or separately selected ink-profile extension
and passing public-path tests are required before claiming Arabic stamp support.

Text Color chooses actual glyph paint, black by default; empty Color paints no
text while ownership, fit and quotas still apply. An image keeps its admitted
pixels, mask, color and optional-content closure. Annotation Color is independent
metadata for image stamps and does not recolor or suppress their pixels. Opacity
applies to supplied artwork. Image placement uniformly contains and centers in
the full Rect, without text padding, stretching or rasterization. The existing
six-decimal matrix profile uses one shared rounded-down scale; unrepresentable
positive placement refuses rather than painting outside the rectangle.

All fourteen standard stamp names are available. StampName is metadata, not an
authenticity or approval claim, and does not replace the supplied artwork.
Detached native info exposes the stored raw nullable StampName and nullable
RecognizedStampName. Native AP/state/resources remain independent of names and
comments. Contents never becomes an inferred caption. Unknown native names can
retain their unchanged viewer fallback; absent/unmatched usable normal AP refuses
every nonidentity ScaleContent change under I45-markup-fallback-scaling.

Authoring, whole same-subtype replacement, removal with owned popup and selected
native/import/page/save lifecycle are source-integrated. Font recipes and actual
image aliases remain rooted independently of active AcroForm/page painting uses;
resource publication occurs after complete candidate preflight. Actual AP image
use is a nonordinary rendering context for whole-object structure associations,
including when an association is requested after stamp creation.

Common annotation retirement now releases dead stamp AP/font/image uses while
preserving surviving shared consumers and registered handles. See the fixed
[resource lifetime journeys](annotation-retirement.md) and the ledger for actual
selected-path checks; measured memory recovery remains deferred.

Finite text/glyph/point/resource/content/import/output/work/storage/deadline limits
apply before publication. Locked/reply/group/tagged editing and unsafe resource
profiles retain their owning boundaries. Removing an annotation is not redaction
or secure erasure. Annotation stamps remain annotations; AddTextStamp creates
ordinary page content. Current public-boundary build/test evidence is in the ledger;
independent rendering/readers and CPU/memory measurements remain unverified.
