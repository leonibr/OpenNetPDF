# Native structure attributes and classes

I46-05 is **implemented — verification deferred**. This outcome
preserves the selected native Layout/List/Table attributes and their class and
revision attachments. I66-141 adds bounded authoring for the standard ListNumbering
property; I66-143 adds caller-authored text-flow Layout properties. Other human
attribute authoring/remediation remains I66 work.
Fixed Web journeys and narrow controls are integrated at
`/structure/assembly#attributes`, using the activated native acquisition,
builder mutation/import and frozen save paths. Actual full-suite results and
AM-owned quarantines are recorded in the ledger.

**Known authoring failures, outside R1:** newly authored List/Layout attributes
can fail serialization, and combining their set/clear operations can understate
or leak the builder's retained-storage charge. Do not rely on these paused
authoring APIs or their save/reopen demos until the R3 repairs and re-enabled
tests pass. The accounting defect can understate unrelated retained storage on
the same builder. Discard any builder used through these affected List/Layout
setters or clear methods before starting a supported R1 workflow; mixing these
excluded calls with R1 has no quota guarantee. The methods remain callable, so
test quarantine is not a runtime guard. The ledger's R44-F2 and R44-C1 findings
retain owner AM and the concrete repair obligations. The authoring sections below
describe intended contracts, not passing serialization or quota guarantees.

Typed detached observations distinguish stored attribute objects, class
definitions, element A/C attachments, optional R and computed effective values.
Absent ClassMap differs from a present empty map; single dictionary/name forms
differ from arrays. Ordered attachments, duplicates, unused classes, optional
revision presence and exact property variants remain visible. Stored objects
have snapshot-local indices; computed views have no stored-object identity.
No raw COS dictionary or mutable attribute object is exposed; authoring uses
purpose-specific immutable values and explicit mutation methods.

```csharp
PdfStructure? snapshot = await source.GetStructureAsync(token);
if (snapshot is not null)
{
    foreach (PdfStructureElementInfo root in snapshot.RootElements)
    {
        long? storedRevision = root.Revision;
        long effectiveRevision = root.EffectiveRevision;
        PdfStructureAttributeAttachmentsInfo? storedAttributes = root.Attributes;
        PdfStructureLayoutAttributesInfo effectiveLayout = root.EffectiveLayout;
        IReadOnlyList<int?>? headerIndices = root.HeaderElementIndices;
        // Inspect root.Children for nested elements and content associations.
        // Header indices identify elements within this snapshot, not page indices.
    }
}
```

The snapshot is detached from source lifetime. RootElements contains roots only;
walk Children when inspecting nested cells or inherited attributes. Use each
element's Index to interpret header links; root-list position is not that index.
Computed values are observations and cannot be passed back as an attribute writer.

Layout includes its selected placement/writing mode, colors, borders, padding,
spacing/indents/alignment, BBox/dimensions, cell defaults, text decoration, ruby,
vertical orientation and column properties. List exposes stored ListNumbering
and recognized meaning separately; unknown names retain the standard effective
None fallback. Table exposes positive RowSpan/ColSpan, raw byte-ID Headers,
Scope and Summary. Integer metadata is not an unchecked allocation/iteration
count. Inert real metadata remains finite binary64 without an invented vector
coordinate or six-decimal cap.

Purpose-specific typed values preserve RGB triples, scalar-versus-edge forms,
allowed no-edge nulls, number-or-Auto dimensions, line-height/orientation variants,
column number/sequence forms and exact byte strings. Computed mixed borders can
distinguish known zero, known no-edge and unknown content-dependent edges.
Unresolved results do not become guessed widths or colors. Effective-view
storage is funded before allocation; detached values need no live source reader.
BorderThickness inheritance keeps the selected declaration separate from an
ancestor's computed border. A parent's None/Hidden style computes its own width
as zero while a Solid descendant can inherit the original declared width.
The four thickness journeys cover direct and class ancestors, multiple levels,
mixed known/no-edge/unresolved edges, local overrides and cell TBorderStyle
fallback through source inventory, partial import and two saves. These are
unexecuted observations; the source remediation counts no additional ticket.

## Authoring ListNumbering

Set and clear the selected standard numbering style on a live authored element
whose resolved standard role is `L`:

```csharp
builder.SetStructureElementListNumbering(list,
    PdfStructureAttributeListNumbering.Decimal, token);
builder.ClearStructureElementListNumbering(list, token);
```

The enum covers `None`, `Disc`, `Circle`, `Square`, `Decimal`, `UpperRoman`,
`LowerRoman`, `UpperAlpha` and `LowerAlpha`. Undefined enum values throw
`ArgumentOutOfRangeException`; a foreign, stale or non-`L` handle is rejected
without publishing a partial mutation. Clearing removes the direct List attribute
object and lets existing class/inherited/default resolution apply. Attribute
attachment order, revisions and unrelated attribute objects are retained. The
intended operation uses the builder's existing work, storage and structure-node
limits; the known storage-accounting failure above remains unresolved.

The shared demo is `/structure/foundation?handler=Report&recipe=list-numbering-edit`;
it shows Decimal, clear/default, final LowerRoman and the saved/reopened snapshot.
`?handler=Control&control=list-numbering-role` shows the fixed wrong-role refusal.
The sample authors the style explicitly; it does not infer numbering from glyphs,
text or layout. The save/reopen journey has the known serialization failure above
and remains quarantined; its presence does not establish working authoring.

## Authoring text-flow Layout properties

Set or clear the supported caller-authored text-flow properties on a live structure
element:

```csharp
builder.SetStructureElementTextFlowAttributes(paragraph, new()
{
    Placement = PdfStructureAttributePlacement.Block,
    WritingMode = PdfStructureAttributeWritingMode.LrTb,
    SpaceBefore = 6,
    StartIndent = 12,
    TextAlign = PdfStructureAttributeTextAlign.Justify,
    LineHeightKind = PdfStructureAttributeLineHeightKind.Number,
    LineHeightNumber = 18
}, token);
builder.ClearStructureElementTextFlowAttributes(paragraph, token);
```

The immutable input covers Placement, WritingMode, SpaceBefore, SpaceAfter,
StartIndent, EndIndent, TextIndent, TextAlign, BlockAlign, InlineAlign and
LineHeight. Each set replaces that supported subset as a group: omitted properties
are removed, while other standard Layout properties and List/Table attribute owners
remain unchanged. Clearing removes only the direct text-flow subset, after which
class and inherited values resolve normally; it removes the Layout owner only when
it has no other properties. BlockAlign and InlineAlign are limited
to TH/TD. Enum, line-height and finite-number validation happens before mutation;
foreign handles and duplicate direct owners are refused atomically.

The shared journey is `/structure/foundation?handler=Report&recipe=text-flow-layout-edit`;
it sets, clears, replaces and reopens values. The
`?handler=Control&control=text-flow-layout-role` route shows the fixed refusal for
cell-only alignment on a paragraph. These values express caller intent; they do
not claim that a viewer renders the page according to them or establish
accessibility conformance. The implementation and demo are integrated but have
the known serialization and combined-owner accounting failures above. Their
quarantined tests are unresolved R3 work, not acceptance evidence.

Resolution uses local A, then local C definitions, then nearest applicable
inheritance, then the specified default. Local A overrides C per property.
Attribute-array order is not first/last-wins precedence. Equal typed values can
resolve together while all attachment provenance remains; conflicting same-tier
properties retain the explicit unsupported precedence profile. Placement,
resolved role and admitted content facts determine applicability. Missing human
content information remains unresolved rather than triggering a second extraction
or rendering pass. Literal defaults do not mask explicit cell fallbacks.

Stored R and each optional paired attachment revision remain separate Int64
facts. Absence has effective zero without fabricated entries. Unequal revisions
are observably not current, including a paired revision greater than R; they
are not silently deleted or updated. Provenance retains stale values. Semantic
projection changes increment affected node/ancestor revisions once while leaving
existing attachment revisions visible; unchanged remapping/save preserves them.
The Web report shows both nullable stored Revision and EffectiveRevision, along
with retained titles, alternate descriptions, actual text and expanded text. These
remain metadata observations rather than proof that declared content is accurate.
An edit refuses the named revision boundary if incrementing R would make a
previously not-current attachment appear current. The revision-freshness control
starts from valid R1/paired2 metadata and attempts to remove its painted page;
unchanged source acquisition, import and save remain supported by the contract.
The separate future-revision journey preserves that valid R1/paired2 source
through reader closure, two unchanged saves and detached reopened reports.

All ClassMap definitions, including unused ones, survive selected imports and
save. Merge checks retained typed definitions and effective meaning, rather than
appearance-only equality. Current table header assertions use actual TH IDs;
stale/overridden/unused declarations remain truthful metadata. Required header
owners can retain metadata-only hierarchy in the same projected layer, with
excluded Pg cleared and no extra pages, MCIDs, resource owners or inverse keys.
Exact ID/global/role conflicts keep their existing boundaries.
HeaderElementIndices provides snapshot-local convenience links in effective
Headers order, including duplicates. A null collection means no effective
Headers; permitted unresolved/stale entries are null. Raw IDs and resolution
currentness remain separate facts, and indices are resolved again after projection.

Malformed attachment grammar, bad required types or explicit range violations
have the owning PDF-055 diagnostic. Unknown owners/properties/selected enum
profiles, streams and incompatible applicability retain named unsupported
boundaries. PrintField/export-format/UserProperties owners remain separate scope;
this feature does not bypass their existing holds. All six structure limits,
parser caps, work/storage/deadline accounting and atomic publication still apply.

The shared Web attributes section exposes original fixed stored/effective,
class/revision, source-close/import/projection and repeated-save observations,
with narrow controls. Stored attributes and Marked claims do not establish
accessibility, layout fidelity or PDF/UA. No handlers, tests, builds, output checks,
rendering, independent-reader checks or CPU/memory measurements ran.
