# PDF redaction

Status: **implemented — verification deferred**. The initial outcome is
permanent removal of selected ordinary path units through a new full rewrite.
Literal text and whole-image-unit removal are also implemented in the selected
profile. Broader content closure and pixel replacement remain required outcomes.
No redaction, PDF generation/reopen, build, test or execution check ran during
authoring. See the [shared Web example](../../docs/implementation/examples/path-redaction.md).

This optional .NET10 package references Core, Text and Graphics and introduces no
external package or native dependency. Core keeps zero package references and no
reverse dependency. The source is an already opened, caller-owned `PdfDocument`;
the operation leaves that document immutable and reusable.

```csharp
// source, destination, hostScratchFactory and cancellationToken belong to the host.
var report = await PdfRedactor.RedactAsync(source, destination,
    new PdfRedactionOptions
    {
        Regions = [new PdfRedactionRegion(0, new PdfPageBox(10, 10, 80, 80))],
        AsyncScratchFactory = hostScratchFactory,
        LeaveOpen = true
    }, cancellationToken);
```

The synchronous entry point is `PdfRedactor.Redact` with `ScratchFactory`.

Additional selected requests are **implemented — verification deferred**:

```csharp
var textReport = await PdfRedactor.RedactAsync(source, textDestination,
    new PdfRedactionOptions
    {
        TextMatches = ["SECRET"],
        AsyncScratchFactory = hostScratchFactory,
        LeaveOpen = true
    }, cancellationToken);

var imageReport = await PdfRedactor.RedactAsync(source, imageDestination,
    new PdfRedactionOptions
    {
        ImageRemovalRegions = [new(0, new PdfPageBox(10, 10, 80, 80))],
        AsyncScratchFactory = hostScratchFactory,
        LeaveOpen = true
    }, cancellationToken);
```

TextMatches selects exact ordinal decoded text document-wide, including approved
invisible content. It removes complete contributing shows and associated approved
ActualText units, preserving necessary numeric positioning state. No normalization,
regular expressions or fabricated whitespace is used. Affected original font/code/
mapping/program closure must retire; a surviving shared font that cannot be safely
rewritten causes I63-font-closure. This is not region-based glyph removal, reflow,
font substitution or a promise that unrelated metadata contains no matching text.
RequestedTextMatches, MatchedTextOccurrences, RemovedTextShows and RetiredFonts
remain distinct counts. See [14 journeys/21 controls](../../docs/implementation/examples/text-redaction.md).

ImageRemovalRegions selects whole image paint units using conservative transformed
unit-square bounds in unrotated page-default space. Physical shared uses propagate;
independent duplicate objects remain independent. The initial unmasked Gray/RGB
profile uses explicit1/2/4/8/16-bit headers and exact ordinary/inline framing.
Masks, unproved nested/semantic roots and omitted JPX facts refuse. Report.Images
keeps actual requested/inspected/removed/retired-resource facts separate from path
and text counts. Pixel replacement, permanent crops and broader codec/mask closure
remain required later outcomes. See [24 journeys/23 controls](../../docs/implementation/examples/image-unit-redaction.md).

The path Regions, TextMatches and ImageRemovalRegions collections have distinct
selection scopes. Their supported composition shares one guard, request ceiling,
resource pool, staged full rewrite and mandatory final-inventory audit. An unremoved
image intersecting a requested path region cannot be silently skipped. Neither
example above has been executed or accepted; both demo sections retain their
integration-pending status until the actual source outcome is released.

Both modes require matching explicit host scratch; there is no implicit disk
store, public parser/COS callback or background worker. The default destination
LeaveOpen is false; the source lifetime always stays with its caller. Set finite
limits and deadlines appropriate to the host; defaults are ceilings, not promised
memory usage or simultaneous maximum capacity.

Regions use unrotated page-default coordinates and positive finite rectangles.
CropBox and Rotate do not convert or clamp them. A conservative envelope touching
a region selects the complete compound fill/stroke unit. Curves and transformed
nonzero-width strokes can overselect; minimal fragment removal is not promised.
Hairline, singular and uncertifiable geometry refuse the operation.

`RemoveAllAffectedUses` is the shared-content default: the same selected physical
program unit is removed wherever that program survives. `RefuseShared` rejects
such sharing. Independent duplicate programs do not become selected by byte
resemblance. Reports expose removed units, collateral pages, rewritten/retired
programs, output bytes, CleanupFailed, scope and exclusions without removed text
or raw source bytes.

The selected profile admits clear, unrestricted, untagged ordinary page paths,
the documented literal text profile and unmasked Gray/RGB image units.
Unsupported clips, Forms, appearances, tiling/semantic programs, image masks and
unpreserved catalog roots refuse before emission. A refusal is not a partly
successful redaction. Wider text, image, annotation/field, structure and hidden
program support remains in the roadmap; no generic forensic-secret absence claim
is made for metadata, attachments or independent unselected content.

One source guard and aggregate budget cover acquisition, conservative selection,
canonical rewriting, private full Save, the actual final serializer-inventory
audit, scratch and final copy. The mandatory runtime audit occurs before the
first caller-output byte. An annotation, overlay, clipping-only edit, incremental
revision or rasterized page is not a substitute. Original affected program bodies
cannot survive through another output alias. Ordinary `RemovePath` retains its
ordinary editing contract and is not permanent removal.

Before final copy, failure leaves output empty. Final write, flush or cancellation
can leave a prefix of the audited candidate and returns no successful report.
Destination-only disposal failure after complete output reports CleanupFailed;
source/scratch failure remains fatal. Cleanup wipes owned private buffers, never
caller source backing, and does not promise physical erasure of external storage.
Providers and host scratch remain cooperatively bounded.

Unsupported removal uses PDF-053 and `PdfLibrary.RedactionReason`; resource
failures use PDF-080 and the exact Max property under Redact/RedactAsync. Invalid
options use ArgumentException with options; destination and acquired scratch keep
their established argument boundaries. Unrelated source, I/O and cancellation
errors retain their real failures.

The shared Web sample provides `/redaction` (23 journeys/24 controls),
`/redaction/text` (14 journeys/21 controls) and `/redaction/images`
(24 journeys/23 controls), with fixed sources, independent public operations,
reopened artifact inventories and ownership observations. These authored consumers
are not independent correctness evidence. Interoperability, decoded-resource,
extraction/visual/adversarial checks and CPU/allocation/peak-memory measurements
remain deferred until requested. Product/release acceptance is not established.
