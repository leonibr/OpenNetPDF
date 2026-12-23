# Form value interchange

I44-01 FDF export and I44-03 XFDF export are **implemented — verification deferred**.
The shared Web consumer is `/forms/interchange`, integrated with the Core codecs.
I44-02 FDF application is also **implemented — verification deferred**, backed
by actual I43 value/appearance transactions. I44-04 XFDF application is also
**implemented — verification deferred**, with its bounded XML codec integrated.

## FDF application

For an input updating the existing `profile.name` text field, provide its explicit
destination-owned font and keep stream ownership intentional:

```csharp
var result = await builder.ImportFormDataAsync(
    source, PdfFormDataFormat.Fdf,
    new PdfFormDataImportOptions
    {
        LeaveOpen = true,
        MissingValueBehavior = PdfFormDataMissingValueBehavior.Preserve,
        Appearances = new()
        {
            Styles = [new("profile.name") { TextStyle = new(ownedFont, 12) }]
        }
    }, token);
```

The target form already exists in `builder`; this operation does not create it.
Supply styles for every updated widget that needs generation. Native redesign
requires explicit `ReplaceNativeAppearance` permission; resource ownership and
font/rights admission still apply. Do not treat a copied style or input filename
as authority to select a different PDF target.

The shared interchange page includes nine FDF import recipes and eight refusal
controls. `ImportFormData`/`ImportFormDataAsync` use the bounded codec, exact typed
target mapper and actual I43 appearance paths under one owner operation. One
publication follows successful source cleanup. Implementation is delivered;
imports and their prepared demonstrations have not been executed or verified.

Recipes cover all seven kinds, native target import/closure with explicit redesign,
widgetless Unicode, named missing-value preservation
or clearing, explicit empty/null values, forward references and classic xref.
Sources are nonseekable with bounded short reads. Target-owned explicit fonts
and rich DS remain independent of transported values. Choice display-option
witnesses must match exactly; state names and display strings never become export
IDs. Rich RV must match V and cannot enable a previously non-rich target.

Controls isolate unknown/duplicate fields, unknown states, duplicate-display list
ambiguity, rich mismatch, prohibited synthetic password text, external file roles
and input caps. Setup precedes the narrow importer catch. Source fields/values
are untrusted input: invalid domains use PDF-042 rather than caller argument
errors. Foreign font/options errors remain caller errors. No data-file path,
URI, script, resource or action is followed. Passwords remain redacted in reports.

`LeaveOpen = false` requires cleanup before the single commit. Import limits
cover acquisition, parsing, mapping and appearance planning together; failed
attempts retain consumed work. Reports and two-save/reopen journeys are prepared
observations, with rollback, ownership, actual output and interoperability
verification deferred.

## XFDF application

The same page integrates twelve XFDF application journeys and seventeen narrow
controls. Existing import handlers accept `format=xfdf` and use the same typed
mapper, appearance options and one atomic publication as FDF. The actual bounded
XML reader is integrated; no application journey or automated check has run.

Fixed original XML inputs cover all seven field kinds, native-source closure
with explicit redesign, widgetless Unicode, named missing-value policies, empty
text, UTF-8 with optional BOM, UTF-16BE/LE with matching BOM, flat/nested field
names and widgetless multiline CDATA/entities/CR. A prefixed Adobe namespace and
`xml:space="preserve"` carry the closed grammar; repeated values select a list.
Rich text carries one admitted XHTML body and a matching plain value. XML
re-emission preserves admitted meaning, not attribute/entity lexical spelling.

Controls cover unknown/duplicate/conflicting field paths, unknown states,
ambiguous choice displays, rich mismatch or a missing plain counterpart,
prohibited synthetic password text, external file roles, input caps, DTD,
processing instructions, XDP, unknown namespaces, invalid UTF-8 and scalar
cardinality. A separate rich-body CDATA control preserves I42's closed node
profile; only plain value CDATA is admitted. Setup occurs before the exact owning diagnostic catch; unrelated
failures propagate. Input XML, passwords and hostile values are not echoed.

XFDF carries no invented null or private selection-index extension. An empty
`value` is an empty string; a name-only leaf follows the explicit missing-value
policy, including named clearing. Choice display strings need no FDF option
witness. Target defaults/options/style/history stay independent. No resolver,
schema fetch, host codepage, resource access or executable XML feature is enabled.
These prepared sync/async/source-close/two-save/reopen journeys remain unexecuted.

## Export

Reader and builder expose the same selected API:

```csharp
var result = await builder.ExportFormDataAsync(
    destination, PdfFormDataFormat.Xfdf,
    new PdfFormDataExportOptions
    {
        LeaveOpen = true,
        MaxOutputBytes = 65_536,
        FieldNames = ["profile.name", "preferences.combo"]
    }, token);
```

The synchronous counterpart is `ExportFormData`. Both append at the destination's
current position without seeking, truncating or taking its Length. LeaveOpen
defaults to true; false transfers cleanup responsibility, including on failure.
Publish the output only after successful completion. Preflight checks selection,
representability, exact escaped size and quotas before the first write; actual
I/O/cancellation can still leave an invalid partial prefix that must be discarded.
No output rollback is promised for arbitrary caller streams.

FieldNames null selects all logical terminal fields; an empty list selects none.
Names are exact, ordinal fully qualified field names. Parent wildcards, aliases,
normalization, duplicate/unknown selections and guessing unnamed identities are
not supported. Canonical prefix trees retain logical field order. An absent form
exports an empty field document rather than creating a form.

`WrittenFieldNames` includes name-only leaves; `NameOnlyFieldNames` is its subset.
`OmittedFields` records Password, NoExport or NoValueFieldType, in that priority
order. `BytesWritten` counts actual output bytes. Results contain names/reasons,
not raw values, owner handles, private password data or source paths.

## Data and confidentiality

Export carries current effective values. Hidden, off-layer, read-only and
widgetless fields can still have exportable data. Passwords are always omitted,
including empty passwords; NoExport also omits the field. Pushbuttons and unsigned
signatures have no exchangeable value. No option bypasses those omissions.
Defaults, AP, fonts, widget metadata, export-option identifiers, original filenames,
Info/XMP, document IDs, certificates and historical revisions are not exchanged.

Text preserves admitted Unicode and hard separators. Checkbox/radio values use
native state names, including Off, rather than booleans or export labels. Combo
and list values use stored **display strings**. A list's exact current indices
must be recoverable uniquely from those strings; duplicate display ambiguity
refuses instead of losing identity. Inconsistent native V/AS also refuses.

Rich text carries its admitted inert body plus a plain value equal to the I43
text projection: text in document order, LF between paragraphs, no added trailing
LF. Mismatched fallback data refuses. DefaultStyle remains target-owned and is
not invented as an interchange extension. No XML is executed or resource fetched.

Missing value and empty string remain distinct. A name-only leaf does not carry a
clearing command by itself; replay to a populated form needs the explicit
import clearing policy. There is no invented XFDF null/index element.

## Formats, limits and samples

FDF uses a deterministic FDF-1.2 catalog/tree/trailer with generation-zero objects,
UTF-16BE hexadecimal text and escaped PDF state names. Choice leaves include the
ordered display-string Opt compatibility witness; these are not PDF export/display
pairs. Rich text declares the required version. No xref, streams, actions, file
links or metadata payloads are emitted by the canonical writer.

XFDF uses strict UTF-8 XML, the Adobe XFDF namespace, named hierarchy and escaped
values. CR is preserved through character references. XML-illegal scalar values
refuse instead of being replaced or removed. Rich body re-emission preserves XML
meaning rather than its lexical spelling. This selected grammar makes no complete
XFDF 3.0/ISO 19444 claim.

Positive recipes cover authored/native forms, absent forms, name-only versus empty
values, explicit/empty selections and rich text. Native export intentionally
excludes an ambiguous duplicate-display list. Narrow controls isolate that
ambiguity, inconsistent rich fallback, XML-illegal text and output limits, with
an existing destination prefix established before export. Reports are observations;
their presence does not prove round-trip, rollback or interoperability behavior.

Finite field/depth/value/text/node/object/token/work/storage/output/deadline
limits combine with the reader/builder's own remaining budgets. Cancellation and
underlying I/O failures propagate. No tests, builds, requests, output/render checks
or measurements have run for these deliveries.
