# Lines and vector endings

I45-07 is **implemented — verification deferred**. Native inventory/preservation,
authoring, same-subtype replacement/removal, actual appearances and selected
page/import/save lifecycle are integrated. The shared Web `/annotations/lines`
section has fixed journeys and refusal controls. Automated public-boundary tests
cover selected cases; current build/test results and remaining failures are in
the execution ledger.

```csharp
builder.AddAnnotation(0,
    new PdfLineAnnotationDefinition(new(30, 580, 530, 700),
        new(80, 620), new(480, 650))
    {
        Border = new(3, PdfAnnotationBorderStyle.Dashed, [6, 3]),
        StartEnding = PdfLineEndingStyle.Circle,
        EndEnding = PdfLineEndingStyle.ClosedArrow,
        InteriorColor = new([.2, .6, .8]),
        Contents = "Independent caller-supplied comment"
    }, token);
```

The target page exists. Endpoints are distinct, finite and in unrotated default
user space. Full stroke and ending geometry fits Rect. Inputs, border and paths
are snapshotted/funded before publication. Black is the default outline; empty
color is transparent. Solid/Dashed borders have width 0..1000 and bounded dash
components 0..1000. Width zero paints no main line or ending outline, rather than
a graphics hairline. Nontransparent interior color can fill closed endings.

All ten ending styles are real vectors: None, Square, Circle, Diamond, OpenArrow,
ClosedArrow, Butt, ReverseOpenArrow, ReverseClosedArrow and Slash. Ending length
is max(3,3×width), with half that as half breadth. Arrow tips are endpoints;
reverse arrows invert the tangent. Butt is perpendicular and Slash rotates that
breadth line 30 degrees clockwise. Circle endings use actual cubic curves.
Comments are not painted captions; authoring omits native measurement/leader
semantics. Whole replacement explicitly selects this canonical basic design.

Native snapshots preserve stored raw LE names, optional mapped enums, color/IC,
border facts, LL/LLE/LLO, Cap/CP/CO/IT and admitted normal/state/R/D appearances.
Absence stays absent. Unknown ending names require a usable native normal AP.
LL is signed, LLE requires stored LL and is nonnegative, LLO is nonnegative, CP
is Inline/Top and CO is a signed relative pair. Finite native metadata does not
receive an invented absolute-coordinate cap or guessed caption meaning.

Line RD is not a standard Table175 entry. Its selected four-value surface is an
explicit private extension preserved only with a usable AP; it grants no inner
rectangle interpretation and refuses any nonidentity scaling. Measurement,
external-data and border-effect dictionaries retain named unsupported profiles.
Other malformed type/shape/topology and unselected profiles retain owning errors.

Supported resize transforms actual L/Rect and retained AP framing, preserving
stored styles. Uniform scaling multiplies finite leader/caption lengths and
relative offsets without translation. Nonuniform scaling of nonzero such metadata
refuses `I45-line-leader-caption-scaling`; missing/unmatched usable normal AP
retains the common fallback-scaling hold. Tagged, locked, reply/group, popup and
resource ownership constraints remain. Removal is not redaction or secure erasure.

Fixed journeys include all endings, oriented/dashed/filled/transparent/opacity
designs, popup, replacement/removal, original native metadata/fallback/unknown
ending APs, source-close repeated import and page edits. Reports reopen two saves
after source/builder closure; these are observations without assertions. Native
controls isolate their actual owning diagnostics. An orphan scalar structure key
refuses at strict GetAnnotations/GetAnnotationsAsync inventory after source
opening succeeds. Unexpected errors/cancellation propagate.

Finite annotation/source/content/import/output/work/storage/deadline limits apply.
Independent rendering, interoperability and performance remain unverified.
Full library/release evidence remains pending.
