# Unicode document flow

Seat: Implementer. I30-01..06 are reserved under the
operative contract.
**I30-01..06 implemented — verification deferred.** Layout source, the `/Flow`
consumers, Core line-fragment/error seams and usage documentation are integrated.
This does not establish successful execution, correctness or acceptance.

The optional `PdfLibrary.Layout` package extends the same Web sample with lists,
columns, reusable components, contents/page references, footnotes and source-linked
diagnostics. Existing ASCII paragraph/table APIs keep their established behavior.
The new flow model preserves literal Unicode text and uses the Core paragraph
shaper and Unicode17 line-break opportunities.

## Same-app recipes

`/Flow` offers these fixed positive presets, each with HTML plan inspection,
JSON/extracted-text observations and a PDF download:

| Preset | Consumer behavior |
| --- | --- |
| `lists` | Decimal9/10, alphabetic z/aa, Roman3998/3999, nested bullets, mixed Latin/Arabic and Japanese |
| `columns` | Physical left-to-right equal-width columns, continuing lists and an indivisible image |
| `components` | The same declarative definition in root, column and list contexts, with qualified anchors |
| `contents` | All selected heading levels, forward/backward references and labels spanning9/10 |
| `footnotes` | First-use note numbering, full-width note bands and repeated references |
| `diagnostics`, `combined` | One document combining the above and exposing source/context geometry |

`?handler=Inspect&preset=contents` renders actual copied plan placements, resolved
anchor/page links, note reservations and diagnostics in HTML. These are links within
the inspection page, not generated PDF annotations. `?handler=Run&preset=contents`
returns JSON, and adding `download=true` selects the PDF. Plain `/Flow` only displays
the menu; planning starts when a recipe handler is selected.

Negative presets `missing-reference`, `component-cycle`, `footnote-too-tall`,
`attempt-quota` and `relayout-limit` construct fixed bad documents or lower a
specific cap. Only their exact expected Plan error becomes422. An unexpected
successful plan throws. Registration, Emit, Save and reader failures propagate,
including genuine cancellation and I/O exceptions. These source controls still
need eventual runtime verification.

## Public Plan/inspect/Emit shape

The following illustrates the integrated approved API, with caller-registered
same-builder fonts and output stream. It is not a compiled or executed example.

```csharp
var document = new PdfFlowDocument
{
    Fonts = new[]
    {
        new PdfFlowFontBinding
        { Key = "body", Font = font, Profile = PdfParagraphTextProfile.Latin }
    },
    Blocks = new PdfFlowBlock[]
    {
        new PdfFlowParagraph(new PdfFlowText
        {
            Inlines = new PdfFlowInline[]
            { new PdfFlowLiteral("Flow preserves  literal spaces.\r\nNext line.", "body") }
        })
    }
};
using (var plan = PdfFlowLayout.Plan(builder, document, flowOptions, token))
{
    var pages = plan.Pages.ToArray();
    var sourceLocations = plan.Text.Select(line => line.Source).ToArray();
    PdfFlowLayout.Emit(plan, token);
}
await builder.SaveAsync(output, saveOptions, token);
```

Font bindings are explicit finite keys into registered resources. Arabic in the Web
sample supplies an ordered fallback from the Latin primary to a fixed Amiri handle;
Japanese uses its fixed named profile. There is no OS font search or resolver callback.
The fixed licensed resources use explicit Subset with full existing notices retained.
Recipes use12point text with24point line height. Source-table inspection of Amiri's
OS/2 typo metrics gives a21.096point ascent/descent extent at this size; this choice
leaves room for those metrics rather than assuming the Latin font's line height.
That asset inspection is not evidence of runtime font admission or layout correctness.

Plans retain final shaped paragraphs. Wrapping tries actual legal endpoints with
the entire paragraph context; it does not reverse text, trim spaces, assume widths
are monotonic or shape each visual line as a fresh paragraph. A typed endpoint
rejection can discard only that candidate. Other font, ownership, argument, quota
and cancellation failures retain their actual meaning.

Emit uses selected complete paragraph-line fragments. Their exact original logical
ranges partition the source across pages/columns, with independent retained drawing
snapshots after plan disposal. Plan and previously retrieved views expire when the
plan or destination is disposed; copy values needed for later reports while live.

## References, notes and failure ownership

Components are immutable declarative definitions with explicit instances, finite
expansion and active-path cycle detection. They execute no user code. Relative
anchors are qualified by the instance; root references are explicit. Contents and
page references require a confirming fixed-point pass with actual shaped labels.
They cannot publish the last unconverged approximation. FirstPageNumber9 in the
Web sample exercises multiple-digit labels without needing a large download.
The implementation compares the actual previous-pass state for confirmation and
uses the hard RelayoutLimit cap. Optional retained cycle-state caching is not
enabled; it does not promise an earlier RelayoutCycle diagnosis.

Notes are numbered by first logical reference. Each complete note stays on that
reference's page in a shared full-width bottom band; later references reuse its
number. Body-prefix and note allocation are resolved together under finite attempts.
An oversized indivisible note fails; no silent conversion to an endnote or splitting
by glyph occurs. Columns advance physically left to right independently of bidi.

Plan publishes no partial plan or drawing commands. Its Core measurements can
consume nonrefundable owner work. Emit deliberately has the existing partial-emission
contract: a later failure may leave earlier pages/commands committed. The sample
uses a fresh builder and returns a PDF only after successful Save. On failure that
builder is disposed; an application retry needs newly registered resources and a
new plan, rather than pretending a rollback happened.

## Finite sample and deferred evidence

The source uses at most8pages, a1MiB PDF ceiling, two fixed1MiB save slabs plus one
detached output, 16384input code units,1024lines,20000attempts,8passes and128retained
diagnostics. Layout work is capped at100million and logical storage at128MiB.
Independent Core budgets, font/image limits and lifetime work also apply.
Nested shaping reserves a conservative131072+1024×UTF16 work allowance (up to10million)
and1MiB+2048×UTF16 storage (up to16MiB). Those reservations cover overlap with retained
results; they are not measured costs and do not reset the enclosing work/deadline caps.
RequestAborted flows through planning, emission and real awaited font/image/save/
open/extraction I/O, with operation deadlines and an overall180-second ceiling.
Responses use no-store/nosniff and fixed content types. No uploads or runtime assets
are accepted. These ceilings are logical accounting, not measured memory or CPU.

The full implementation still needs independent evidence for legal break choices,
actual metrics/source partitions, continuation, reference convergence at digit
boundaries, coupled footnotes, diagnostics/disposal, failed-operation cleanup,
repeat emission/save/read/import, synchronous/asynchronous equivalence, trusted
rendering and allocation/CPU/process peaks. No tests, builds, HTTP/output checks,
rendering or performance measurements have run for these new consumers.
