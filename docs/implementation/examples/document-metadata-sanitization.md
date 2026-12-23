# Sanitization policies: metadata, attachments, actions and scripts

`PdfLibrary.Sanitization` exposes bounded full-rewrite operations for the
initial supported, clear, unrestricted, unsigned live-`PdfDocument` profile, plus
stream-based overloads that perform sanitizer-mode admission before the rewrite.
Select `PdfSanitizationPolicy.DocumentMetadata` to remove the complete trailer
`Info` dictionary, catalog `Metadata` XMP stream, admitted leaf-page and
intermediate `/Pages` `/Metadata` XMP stream owners, and the admitted page-owned
Text, targetless Link, Square/Circle shape, Highlight/Underline/StrikeOut/Squiggly
markup, Stamp, Ink, Line, Polygon, PolyLine, and separate Widget annotation `/Metadata` XMP owners, including the source
indirect objects and aliases reachable from those owners. I65-29 and I65-30 admit indirect
page-tree streams declared
`/Type /Metadata /Subtype /XML`; it removes the page owner and retires the stream
without decoding or exposing XML bytes. Its shared two-page journey reopens both
outputs, reports one removed page metadata owner, and compares page count/order
and each MediaBox. I65-31 also removes one indirect typed XML stream from the
`/Metadata` entry of one page-owned Text annotation. It reports
`RemovedAnnotationXmpMetadataOwnerOccurrences` after the candidate retirement
audit; both outputs are reopened and compared for annotation count/type/rectangle/
contents and page count/order/MediaBoxes. XML bytes are not exposed and no PDF
download is offered. Each journey retires its selected stream identity.
I65-32 adds one targetless, page-owned Link with an indirect typed XML stream in
`/Metadata`. It removes only that owner under `DocumentMetadata` and increments
the same annotation metadata owner count only after candidate audit proves the
stream identity unreachable. Both outputs are reopened and compared for Link
count, targetless state, rectangle, contents, flags, print state, supported
appearance/style facts, and page count/order/MediaBoxes. A paired XMP-free source with the same Link/page facts supplies the no-policy
baseline; the XMP-bearing source is never passed to ordinary open. No empty-policy
sanitizer call is made. Neither XML nor PDF bytes are exposed, and no download is offered.
I65-33 adds the fixed two-page `shape-annotation-xmp-removal` journey with one
Square and one Circle annotation, each owning a distinct indirect typed XML stream.
It selects only `DocumentMetadata`; the final audit reports two removed annotation
metadata owners. Both outputs are reopened and compared for subtype, page slot,
rectangle, flags, supported shape facts, appearance presence and page geometry.
A paired XMP-free fixture with identical shape/page facts supplies the no-policy
baseline. The XMP-bearing source is never passed to ordinary open. The shape must
have no `/A`, `/AA`, `/StructParent`, `/Popup`, `/IRT`, `/RT`, `/FS` or other
unsupported owner, including null-valued or duplicate entries. XML/PDF bytes are not
exposed and no PDF download is offered.
I65-60 and I65-61 are separate `ActionsAndScripts` profiles: one sole page-owned
Square or Circle may have one non-null `/A`, which is removed opaquely while the
parsed shape/page facts are retained. Each journey reopens two sanitized outputs
and reports one removed action owner per run. These profiles do not combine shape
XMP removal or traverse/expose the action value. Circle annotations with extra
owners and other non-Link annotation primary actions remain unsupported. I65-62 separately admits one exact sole page-owned Text annotation with one opaque `/A`; it rejects extra keys by presence and compares reopened Text/page facts across two rewrites. A null `/AA` key remains refused. I65-63 separately admits one exact sole page-owned Highlight annotation with one quadrilateral and one opaque `/A`; it compares reopened markup/page facts across two rewrites, and a null `/AA` key still causes refusal. I65-64 extends that profile to one each of sole page-owned Underline, StrikeOut, and Squiggly annotations on separate pages, reports three removed action owners per rewrite, and compares each reopened markup/page fact. A null `/AA` key still refuses.
I65-34 adds a fixed four-page source with one page-owned Highlight, Underline,
StrikeOut, and Squiggly annotation per page. Each annotation is the only indirect
entry in its page `/Annots` array and owns its own distinct indirect typed XML stream.
The `text-markup-annotation-xmp-removal` journey selects only `DocumentMetadata`
and reports four removed annotation metadata owners after the candidate retirement
audit. Both outputs are reopened and compared for subtype, page slot, rectangle,
QuadPoints, supported contents/author/date/style/color/opacity and appearance facts,
and page order/geometry. A paired XMP-free source with matching facts supplies the
no-policy baseline; the XMP-bearing source is never passed to ordinary open. XML/PDF
bytes are not exposed and the journey offers no PDF download. Each admitted markup
annotation has no additional or unsupported owner; other annotation subtypes,
mixed annotation arrays and structure, popup/reply or attachment associations remain
outside this profile.
I65-35 adds two page-owned Stamp annotations with distinct `/Name` values and
distinct indirect typed XML streams. The `stamp-annotation-xmp-removal` journey
selects only `DocumentMetadata` and reports two removed annotation metadata owners
after audit. Both outputs are reopened and compared for page order/geometry, stamp
name, rectangle and supported Stamp facts. A paired XMP-free source with matching
Stamp/page facts supplies the no-policy baseline; the XMP-bearing source is never
passed to ordinary open. XML/PDF bytes are not exposed and no download is offered.
I65-36 adds one page-owned Ink annotation on each of two pages, with distinct
bounded stroke arrays and distinct indirect typed XML streams. The
`ink-annotation-xmp-removal` journey selects only `DocumentMetadata`; the candidate
audit reports two removed annotation metadata owners. Both outputs are reopened and
compared for page order/geometry, `InkList` stroke coordinates and supported Ink
facts. A paired XMP-free source with matching Ink/page facts supplies the no-policy
baseline; the XMP-bearing source is never passed to ordinary open. XML/PDF bytes are
not exposed and no download is offered.
I65-37 adds one page-owned Line annotation on each of two pages with bounded
endpoints and distinct indirect typed XML streams. The `line-annotation-xmp-removal`
journey selects only `DocumentMetadata`; after the candidate retirement audit it
reports two removed annotation metadata owners. Both outputs are reopened and
compared for page order/geometry, line endpoints and supported Line facts, including
endings and caption. A paired XMP-free source with matching Line/page facts supplies
the no-policy baseline; the XMP-bearing source is never passed to ordinary open.
XML/PDF bytes are not exposed, and no download is offered.
I65-38 adds one page-owned Polygon annotation per page with bounded ordered vertices
and distinct indirect typed XML streams. The `polygon-annotation-xmp-removal`
journey selects only `DocumentMetadata`; the candidate retirement audit reports two
removed annotation metadata owners. Both outputs are reopened and compared for page
order/geometry, Polygon vertices and supported contents/author/subject/dates/style/
color/opacity/interior-color, line-ending and border-effect facts. A paired XMP-free
source with matching Polygon/page facts supplies the no-policy baseline; the
XMP-bearing source is never passed to ordinary open. XML/PDF bytes and downloads
remain unavailable.
I65-39 adds one page-owned PolyLine annotation per page with bounded ordered
vertices, line endings and distinct indirect typed XML streams. The
`polyline-annotation-xmp-removal` journey selects only `DocumentMetadata`; the
candidate retirement audit reports two removed annotation metadata owners. Both
outputs are reopened and compared for page order/geometry, PolyLine vertices, line
endings and supported contents/author/subject/dates/style/color/opacity/interior-
color and border-effect facts. A paired XMP-free source with matching PolyLine/page
facts supplies the no-policy baseline; the XMP-bearing source is never passed to
ordinary open. XML/PDF bytes and downloads remain unavailable.
I65-40 adds the exact untagged separate Widget profile: one page, one root
terminal Text field, one Widget child in the field's only `/Kids` slot, and the same
Widget as the page's sole `/Annots` entry. Only the Widget has one indirect typed
XML metadata stream; the field has none. The
`widget-annotation-xmp-removal` journey selects only `DocumentMetadata`, runs two
sanitizations, and reopens both outputs. It compares page geometry, field count,
identity/value facts, Widget count, field/page association, rectangle, flags and
appearance bindings against each other and a paired XMP-free source. Reports omit
field values and XML/PDF bytes; no PDF download is available. The XMP-bearing input
is never passed to ordinary open. Actions, attachments, structure, popup/reply,
destination, measurement and external-data owners, additional fields/widgets or
annotations, tagged profiles, and metadata on the field, page, or other objects are
outside this exact profile and are refused.
I65-41 adds `checkbox-widget-annotation-xmp-removal` for one root terminal
checkbox field with one separate Widget child linked from the same page's sole
`/Annots` entry. The checkbox is untagged and non-radio/non-pushbutton, with
`/V /Off`, Widget `/AS /Off`, and exactly `/Off` and `/On` normal appearance
states that reference distinct valid streams. `/On` is the one bounded export
state. Field-level `/Opt` may be absent; if present, it is a one-entry array
containing the text string `On`. Only the Widget
owns one indirect typed XML metadata stream; the field has none. The journey
selects only `DocumentMetadata`, runs two sanitizations, and reopens both outputs.
It compares page geometry and checkbox field/value preservation, Widget/page
association, rectangle, flags, state, and both appearance bindings against the
paired XMP-free baseline. The reports expose no field value or XMP/PDF bytes, and
there is no PDF download. The XMP-bearing source is never passed to ordinary open.
Extra fields, widgets, annotations, unsupported owners, or metadata on the field,
page, or other objects remain outside this profile and are refused.
I65-42 adds `popup-annotation-xmp-removal` for an exact one-page, untagged
page-owned Text/Popup pair. The page's sole `/Annots` array contains the two
distinct indirect annotations; Text `/Popup` and Popup `/Parent` point to each
other, and both `/P` entries point to the page. Only Popup owns one distinct
indirect `/Type /Metadata /Subtype /XML` stream. The journey selects only
`DocumentMetadata`, runs two independent sanitizations, reopens both outputs, and
compares both annotations' page, rectangle, flags, and reciprocal association with
a paired XMP-free baseline. It omits contents and XML/PDF bytes and offers no PDF
download. The XMP-bearing input is never passed to ordinary open. Additional
annotations, unsupported or duplicate excluded keys, other metadata owners, and
malformed associations remain outside the exact admitted profile.
I65-43 adds `internal-destination-link-xmp-removal` for a two-page untagged
source whose first page has exactly one page-owned Link and whose second page has
no annotations. The Link's direct `/Dest` is exactly `[pageTwo /Fit]`, it has no
`/A`, and its sole `/Metadata` value is a distinct indirect typed XML stream.
The journey selects only `DocumentMetadata`, runs two sanitizations, reopens both
outputs, and compares page order/geometry plus Link page, rectangle, flags, and
destination against a paired XMP-free baseline. The XMP-bearing source is never
passed to ordinary open. Link contents and XML/PDF bytes are omitted, and no
PDF download is offered. Unsupported Link/page/catalog owners, including
`/AA`, `/AF`, `/FS`, `/StructParent`, `/Popup`, `/IRT`, `/RT`, `/Measure`,
`/ExData`, and additional metadata owners remain refused.
Other annotation/resource owners, direct or malformed values, non-stream
targets and other Type/Subtype profiles remain
unsupported. Ordinary metadata inspection APIs remain unchanged. The operation keeps
the caller's open source document and its input stream unchanged.
I65-44 adds `pushbutton-widget-annotation-xmp-removal` for one untagged root
terminal `/Btn` pushbutton field with `/Ff 65536`, one separate Widget in the
page's sole `/Annots` entry, and one normal Form appearance stream. The field has
no `/V`, `/DV`, or `/Opt`; only the Widget owns one distinct indirect typed XML
metadata stream. The sample selects only `DocumentMetadata`, runs two
sanitizations, and reopens both outputs to compare page geometry, pushbutton
field type/identity/flags, Widget/page association, rectangle, flags, and
appearance binding against a paired XMP-free source. The sample never passes the
XMP-bearing source through ordinary open, exposes no field value or XML/PDF
bytes, and offers no PDF download. The profile refuses other field/Widget/
annotation arrangements, unsupported owners, and metadata on other objects.

I65-46 adds `terminal-field-xmp-removal` for one untagged one-page root terminal
`/FT /Tx` field and its one separate page-owned Widget, in the exact I65-40
field/Widget profile. The field alone owns a distinct indirect typed XML
`/Metadata` stream; the Widget has no metadata owner. The sample selects only
`DocumentMetadata`, sanitizes the XMP-bearing source twice and a paired XMP-free
source once, then reopens all three sanitized outputs. It compares page geometry,
field identity/count/value preservation and Widget page association, rectangle,
flags, and appearance facts. The final audit reports one removed form-field XMP
owner for each XMP-bearing run and zero for the no-policy baseline. Field values
and XML/PDF bytes are not returned; the XMP-bearing input is never passed to
ordinary open, all transient output bytes are wiped, and no PDF download is
offered. Other field/Widget/page/catalog owners remain refused.

Select `PdfSanitizationPolicy.AttachmentsAndPortfolio` to remove the bounded
catalog EmbeddedFiles name-tree and portfolio/native owner graph, including
selected payload and source identities. It also removes catalog and leaf-page
`/AF` slots when each slot aliases an admitted EmbeddedFiles file specification.
Leaf-page FileAttachment annotations are removed when their indirect `/FS`
aliases an admitted file specification and every non-empty page annotation array
contains only such aliases. This policy preserves unselected Info and XMP in the
output. I65-26 admits one exact non-leaf `/Pages /AF` alias to the sole catalog
EmbeddedFiles entry and retires the Filespec/stream closure. It reports two
removed attachment-owner occurrences and zero action-owner occurrences; the
shared Web demo reopens both candidates and compares page count, page-index order,
and labels without exposing or downloading payload bytes. Additional or
unclassified page-tree `/AF` owners and other attachment closures remain refused.
I65-27 separately admits exactly two distinct Filespec references in the sole
non-leaf `/Pages /AF` array, matched one-to-one to two distinct entries in a flat
catalog EmbeddedFiles tree. Each supported Filespec/stream closure must satisfy
the I65-05 profile. It removes the four owner occurrences (two page-tree values
and two catalog entries) with their closures; the shared demo reopens both
candidates and compares page count, page-index order, and labels. Duplicate,
missing, extra, mismatched, or unsupported attachment owners remain refused.
I65-28 separately extends the I65-24 `DocumentMetadata`-only pass-through to
exactly two distinct FileAttachment annotations in one page's sole non-empty
`/Annots` array. Each `/FS` Filespec matches one distinct entry in a flat two-pair
catalog EmbeddedFiles tree, and each supported stream closure meets I65-05. The
Info dictionary is removed; only after the final candidate audit proves both
one-to-one mappings does the report show two retained annotation and two retained
entry occurrences. It uses no ordinary reader/annotation APIs and exposes no
payload/action bytes or PDF download. Other annotations, owners, duplicates,
cross-matched/extra/missing entries, `/AF`, actions, portfolios and unsupported
profiles remain refused.
Non-alias `/AF` or `/FS`, mixed annotation arrays, annotation `/AF`, other
FileAttachment forms, non-catalog attachment owners and unmodeled catalog roots
refuse before output with PDF-054. Use the stream-based overloads
with explicit `PdfOpenOptions` when ordinary source admission rejects the source;
they keep the sanitizer-mode document private to the operation. These are
deliberate input-profile limits; the policy does not claim to remove every
attachment association from every PDF.

Select `PdfSanitizationPolicy.ActionsAndScripts` to remove the catalog
`/OpenAction`, `/AA`, and `/Names /JavaScript` owners, plus `/AA` on intermediate
`/Pages` nodes, leaf pages, supported non-widget annotations and supported Widget
annotations, supported terminal and nonterminal AcroForm fields, and supported outline
items. The current slice accepts a bounded top-level
destination or action value, never executes it, and drops the JavaScript name tree
plus catalog, intermediate page-tree, leaf-page, and supported annotation `/AA` trigger dictionaries without resolving or
traversing their contents. Terminal field `/AA` values are inspected only as raw
owner slots, then omitted without resolving their trigger dictionaries. Nonterminal
field `/AA` is handled the same way for supported parent fields, preserving their
children and values. All removed owner types contribute to
`RemovedActionOwnerOccurrences`. This policy preserves unselected metadata,
attachments, and supported unrelated name trees. Outline `/SE` and non-Widget,
non-Link annotation `/A` remain unsupported and refuse before output except for
the exact I65-60 Square and I65-61 Circle profiles. I65-21
admits one merged Widget/field profile: a terminal `/FT /Tx` indirect dictionary with
`/Subtype /Widget`, no `/Kids`, referenced exactly once from AcroForm `/Fields`
and exactly once from its owning leaf page `/Annots`; its `/P` must identify that
page. The owner must be untagged, have no `/AA`, and satisfy the existing supported
field and Widget profile. The single `/A` entry is removed opaquely and counted
once despite the owner's two roles. The field identity and `/V`, Widget geometry,
appearance, flags, and page annotation position are preserved. Other merged
profiles, including a merged owner with `/AA`, fail closed. I65-20 removes a raw primary `/A` only from a supported
page-owned `/Link` annotation. The value is opaque: it is not resolved, classified,
traversed, decoded or executed. The Link annotation, page `/Annots` slot, page
association, rectangle, appearance, `/StructParent`, and associated OBJR/structure
elements remain unchanged. Each removed physical Link `/A` slot contributes one
to `RemovedActionOwnerOccurrences`, including two Link owners that share one action
object; this count does not claim the action bytes were erased if another reference
retains them. Reports contain no URI, action kind or payload. A Link with `/Dest`
alone is unchanged; a Link with both `/A` and `/Dest` refuses before output, as does
a non-Widget, non-Link annotation with primary `/A`. FileAttachment annotation
`/AA` is admitted either by I65-17 when both attachment and action policies retire
the already-admitted alias annotation and file, or by I65-22's exact action-only
profile that preserves the annotation and its audited attachment closure.
Outline-item `/AA` is inspected only
as a raw owner slot, then omitted. Raw non-null outline-item `/A` owners are also
removed without resolving or traversing their action values. The bookmark remains,
but its target becomes null when `/A` was its primary target; a direct `/Dest` is
preserved. A malformed outline item combining non-null `/A` and `/Dest` remains
rejected. Supported bookmark hierarchy and direct destinations are retained; sources whose navigation projection contains page
labels/ranges or page links refuse rather than dropping them. The policy does not claim that every
active-content vector is removed.

I65-23 preserves `/PageLabels` ranges admitted by the existing parser during an
`ActionsAndScripts` rewrite. Sanitization keeps each accepted range's start page,
style, prefix, and starting number on the same page because it does not reorder
pages. Malformed, unsupported, or unresolved labels continue to fail under the
existing parser and navigation contracts. The shared sample reads the source labels, reopens a fixed two-page output, and
compares the same lower-Roman and prefixed-decimal labels at the same page indices,
alongside removal of its catalog `/OpenAction`; it does not cover every valid
label tree or other navigation owners. Implemented — verification deferred.

Provide an empty writable destination and a matching host scratch factory. The
factory returns a bounded empty readable, writable, seekable lease. The output
is staged in scratch, the candidate's actual serializer inventory is audited,
and only then is the full rewrite copied to the destination. The destination
must not alias the source. A final destination I/O failure can leave an output
prefix after the audit; the caller owns that destination according to
`LeaveOpen`.

```csharp
var options = new PdfSanitizationOptions
{
    Policies = PdfSanitizationPolicy.DocumentMetadata,
    ScratchFactory = hostScratchFactory,
    LeaveOpen = true,
    Deadline = TimeSpan.FromSeconds(30),
    Limits = new PdfSanitizationLimits
    {
        MaxPages = 2_000,
        MaxObjects = 50_000,
        MaxReferences = 200_000,
        MaxDepth = 48,
        MaxMetadataBytes = 4 * 1024 * 1024,
        MaxDecodedBytes = 128 * 1024 * 1024,
        MaxRewrittenBytes = 128 * 1024 * 1024,
        MaxOutputBytes = 256 * 1024 * 1024,
        MaxScratchBytes = 256 * 1024 * 1024,
        MaxAccountedStorageBytes = 128 * 1024 * 1024,
        MaxWork = 100_000_000
    }
};

PdfSanitizationReport report = PdfSanitizer.Sanitize(
    sourceDocument, destination, options, cancellationToken);
```

For a source that ordinary `PdfDocument.Open` refuses because it contains an
otherwise removable FileAttachment annotation, use the bounded stream overload:

```csharp
var report = PdfSanitizer.Sanitize(
    sourceStream, destination, sourceOpenOptions, options, cancellationToken);
```

`sourceOpenOptions` supplies the reader limits and scratch factory. The sanitizer
opens the document privately in selected-owner admission mode, then reparses it
for the rewrite; the source remains under the caller's stream ownership settings.

For attachment removal alone, select
`PdfSanitizationPolicy.AttachmentsAndPortfolio`. To remove both supported
categories, set `Policies` to
`PdfSanitizationPolicy.DocumentMetadata | PdfSanitizationPolicy.AttachmentsAndPortfolio`.
The flags are explicit; unselected policies are not silently added. Attachment
processing is bounded by `MaxAttachments`, `MaxReferences`, `MaxDepth`, decoded,
rewritten, output, scratch, accounted-storage and work limits.

Use `SanitizeAsync` with `AsyncScratchFactory` for asynchronous source,
scratch, candidate, and destination operations. Limits and deadlines are finite;
choose them for the host's resource policy. The report is detached and includes
the selected policy, which roots were present and removed, the number of
retired source identities, attachment/portfolio owner counts, metadata bytes
accounted, staged output size, and whether cleanup failed. Attachment reports use
`RemovedAttachmentsAndPortfolio`, `RemovedAttachmentOwnerOccurrences`,
`RemovedPortfolioOwnerOccurrences`, and
`RemovedAttachmentSourceObjectIdentities`. The existing
`RemovedSourceObjectIdentities` remains metadata-only. `MetadataBytesAccounted`
includes Info text and validated encoded stream extents when `DocumentMetadata` is
selected; it is zero when that policy is unselected. Removing catalog XMP checks
its framing and encoded extent without reading its payload. Preserving XMP for an
attachments-only operation reads it through the bounded source decoder and is
limited by `MaxMetadataBytes` and `MaxDecodedBytes`. Opening the source document
also retains its existing validation behavior and may read or decode XMP before
sanitization begins. These counters do not prove the absence of arbitrary
sensitive data.

The `PdfDocument` overload does not catch an ordinary `PdfDocument.Open` refusal,
reopen or salvage the source. The stream-based overload takes explicit bounded
`PdfOpenOptions`, performs sanitizer-mode admission for selected owners, and keeps
the opened document private until disposal. Signed, encrypted, recovered, malformed,
or unsupported documents remain subject to the reader refusal boundaries. Only
trailer Info and
catalog XMP are covered by `DocumentMetadata`; the attachment policy is limited
to its admitted catalog EmbeddedFiles/name-tree, portfolio graph and aliasing
catalog/leaf-page `/AF` slots. Non-alias `/AF` or `/FS`, mixed annotation arrays,
page-tree or annotation `/AF`, other FileAttachment forms, unrelated page/resource metadata, actions, private
application data, hidden content, and external storage are not covered.
The original source, caller buffers, backups, prior outputs, and scratch media
outside the host lease are not erased. No global secret-absence or performance
claim is made.

I65-24 adds one narrow pass-through profile for stream-based
`DocumentMetadata`-only sanitization: a single I65-05-admitted page-owned
FileAttachment annotation and its exact one-entry EmbeddedFiles/Filespec/supported
embedded-stream closure. The annotation `/FS` and sole name-tree value must resolve
to the same Filespec, and `/EF /F` plus any `/EF /UF` alias must meet the admitted
closure checks. The profile refuses action-bearing FileAttachment keys, non-null
`/AF`, portfolio state, extra annotations or name-tree entries, and unsupported
or ambiguous closure. It removes selected Info/XMP metadata and preserves the
encoded embedded payload without decoding or exposing its bytes. After the final
candidate reference audit, the report exposes
`RetainedFileAttachmentAnnotationOccurrences` and
`RetainedEmbeddedFilesEntryOccurrences`; these counts do not assert secure erasure
or general PDF validity. Ordinary `PdfDocument.Open`, `GetAnnotations`, and import
behavior remain unchanged, so the stream-based sanitizer overload is required for
this source profile.

I65-45 extends that exact `DocumentMetadata`-only FileAttachment pass-through
profile to one annotation-owned XMP stream. The fixed one-page source has one
page-owned FileAttachment with one distinct indirect `/Type /Metadata
/Subtype /XML` stream and the same exact I65-24 single-entry
EmbeddedFiles/Filespec/embedded-stream closure. The sanitizer removes only the
annotation `/Metadata` owner and its XMP stream identity; it retains the
annotation and encoded attachment closure without decoding or exposing payload
bytes. The sample sanitizes the XMP-bearing source twice and a paired XMP-free
source once, compares only final-audit removed-owner and retained
annotation/EmbeddedFiles-entry counts, then wipes every transient output. It does
not use ordinary open or annotation APIs, return attachment/XML/PDF bytes, or
offer a PDF download. This observation does not establish general PDF validity,
secure erasure, or broader FileAttachment support. Other metadata owners,
actions, extra annotations/name-tree entries, and unsupported attachment
closures remain refused.

I65-22 adds a separate `ActionsAndScripts`-only path for the same exact
single-annotation, single-entry attachment closure when the FileAttachment carries
a raw `/AA`. It removes only that owner and preserves the annotation, `/FS`, sole
EmbeddedFiles name/value pair, Filespec and supported stream. After the final
candidate audit proves the retained closure, the report exposes one retained
FileAttachment annotation, one retained EmbeddedFiles entry, one removed action
owner and zero removed attachment owners. It does not expose action or embedded
payload bytes or provide a PDF download, and does not reopen the output through
ordinary `PdfDocument.Open` or `GetAnnotations`. Extra EmbeddedFiles entries and other unadmitted closures
remain bounded refusals. The existing I65-17 combined-policy journey remains
unchanged and removes the annotation and attachment together.

I65-67 removes one opaque Popup `/A` from an exact reciprocal page-owned Text/Popup pair under `ActionsAndScripts` alone. It preserves the annotations and relationship, refuses `/AA` and other additional keys, and reports one removed action owner after the final candidate audit. The sample compares two sanitized outputs with a paired action-free source; it never ordinary-opens the action-bearing input or exposes action/annotation contents or PDF bytes.

I65-66 extends that exact action-only pass-through to a FileAttachment annotation
with one opaque primary `/A` and no `/AA`. It preserves the sole annotation and
EmbeddedFiles/Filespec/stream closure, removes the action without resolving it, and
reports one retained annotation, one retained EmbeddedFiles entry, one removed
action owner, and zero removed attachment owners after final audit. Duplicate or
extra annotation keys, an `/AA` key (including null), and extra EmbeddedFiles
entries refuse. The sample omits action and payload bytes and does not reopen the
output through ordinary reader APIs or offer a PDF download.

I65-25 adds the exact I65-05 FileAttachment profile with a raw `/AA` under
`AttachmentsAndPortfolio` alone. The annotation and aliased attachment are
retired together; the trigger values are not resolved or traversed. The report
shows one removed attachment owner, zero selected action-owner removals, and the
removed attachment-source identity count. The journey does not expose action or
attachment bytes or use ordinary-reader reopening.

The shared Web sample at `/sanitization` provides 128 fixed journeys, including: metadata
present/absent, attachment-only, portfolio-only, catalog and leaf-page `/AF` aliases,
a FileAttachment annotation alias, a combined-policy FileAttachment `/AA` removal,
an I65-24 metadata-only FileAttachment pass-through, an I65-45 FileAttachment
annotation XMP removal with paired XMP-free audit baseline, I65-22 `/AA`, I65-66 FileAttachment `/A`, and I65-67 Popup `/A` action-only
FileAttachment pass-throughs, and an I65-25 attachments-only FileAttachment
`/AA` retirement, with the retained/removed counts audited
annotation/EmbeddedFiles-entry counts, catalog `/OpenAction` removal, catalog
`/Names /JavaScript` removal, catalog `/AA` removal, leaf-page, intermediate
`/Pages`, supported annotation, Widget, terminal and nonterminal field, and outline-item `/AA` removal, plus primary `/A` removal from supported separate Widgets and standalone terminal/nonterminal fields, one exact untagged merged terminal Text Widget/field owner,
and combined metadata/attachment selection, plus URI and GoTo Link primary-action
removal, two Links sharing one action, tagged Link OBJR preservation, and an
unchanged `/Dest`-only Link. Refusal controls cover the conflicting Link `/A`
and `/Dest` combination, a non-Link annotation `/A`, a merged `/A` plus `/AA` owner,
and an extra EmbeddedFiles entry in either the I65-22 or I65-66 action-only profile. It runs each operation
twice from the same fixed source bytes through the stream-based overloads, records
reopened metadata/attachment/portfolio inventories and retained-content observations,
except that the metadata-only, action-only and attachments-only FileAttachment
journeys report their audited owner counts without ordinary-reader reopening;
the I65-29 leaf-page and I65-30 intermediate `/Pages` XMP journeys report one
removed owner each after candidate retirement audit, reopen both outputs, and
compare page count/order/geometry
without exposing XML bytes or offering a PDF download;
the I65-31 Text annotation XMP journey reports one annotation metadata owner,
reopens both outputs and compares annotation count/type/rectangle/contents
plus page count/order/MediaBoxes; I65-32 does the same for one targetless Link,
including its supported Link facts and a paired XMP-free no-policy baseline with
matching Link/page facts. The XMP-bearing source is not passed to ordinary open.
I65-33 adds `shape-annotation-xmp-removal` for one page-owned Square and one
page-owned Circle with distinct typed XML streams. It reports two removed annotation
metadata owners after audit; both outputs are reopened and compared for subtype,
page slot, rectangle, flags, supported shape facts, appearance presence and page
geometry. A paired XMP-free fixture with matching shape/page facts supplies the no-policy
baseline; the XMP-bearing source is never passed to ordinary open. No XML/PDF bytes
or PDF download is offered. I65-34 adds four markup annotation subtypes across four
pages with a distinct typed XML stream per sole page annotation; the final audit
reports four removed owners and both outputs are reopened and compared for page
order/geometry, subtype, rectangle, QuadPoints and supported markup facts. A paired
XMP-free baseline has matching facts, and the XMP-bearing source is never passed to
ordinary open. XML/PDF bytes and downloads remain unavailable. I65-35 adds the
two-page Draft/Approved Stamp journey with a distinct typed XML stream per Stamp;
the audit reports two removed owners and both outputs are reopened and compared for
page order/geometry, stamp name, rectangle and supported Stamp facts. Its paired
XMP-free baseline has matching facts, and the XMP-bearing source is not opened by the
ordinary reader. XML/PDF bytes and downloads remain unavailable. I65-36 adds the
two-page Ink journey with bounded stroke arrays and a distinct typed XML stream per
Ink annotation; the audit reports two removed owners and both outputs are reopened
and compared for page order/geometry, stroke coordinates and supported facts. Its
paired XMP-free baseline has matching facts, and the XMP-bearing source is not opened
by the ordinary reader. XML/PDF bytes and downloads remain unavailable. I65-37 adds
the two-page Line journey with bounded endpoints and a distinct typed XML stream per
Line; its audit reports two removed owners and both outputs are reopened and compared
for page order/geometry, endpoints and supported Line facts. The paired XMP-free
baseline has matching facts, and the XMP-bearing source is never opened by the
ordinary reader. XML/PDF bytes and downloads remain unavailable.
the I65-28 two-FileAttachment metadata-only journey removes Info and reports two
retained annotation and EmbeddedFiles-entry occurrences only after candidate
audit, without payload exposure or PDF download;
the I65-26 single-alias and I65-27 two-alias page-tree `/AF` journeys reopen both
outputs and check page count, retained page indices, and labels, with PDF downloads
disabled; I65-27 reports four removed attachment-owner occurrences;
the terminal-field, nonterminal-field, and field primary-action journeys also report retained field counts and the child text value; the merged journey reports the reopened field name/value, Widget annotation index/page/rectangle and normal-appearance presence, plus one removed action-owner occurrence per run; the Widget primary-action journey reports field and Widget counts, and
the outline journey reports the retained bookmark count and title,
and includes attachment, metadata, output and work caps; missing-factory,
cancellation, unsupported non-alias `/AF` and FileAttachment annotation `/AA`, and
field `/A` controls. It accepts no uploads, host paths,
network requests, or user-supplied metadata. Checks are deferred.


I65-218 adds `terminal-field-and-widget-xmp-removal` for the exact one-page
root terminal `/FT /Tx` field and separate Widget profile used by I65-40/I65-46.
The field and Widget own distinct indirect typed XML `/Metadata` streams. The
sample sanitizes the paired source twice and an owner-free baseline once, reopens
all outputs, and compares page, field and Widget facts without exposing values.
Each rewrite reports one field and one annotation XMP owner after the candidate
audit; the baseline reports zero. The XMP-bearing source is not ordinarily
opened, transient outputs are wiped, and downloads are disabled.

I65-47 adds `nonterminal-field-xmp-removal` for one untagged one-page root
nonterminal `/FT /Tx` field with one terminal text child and one separate Widget
owned by that child. The root field alone owns one distinct indirect typed XML
`/Metadata` stream. The journey selects only `DocumentMetadata`, sanitizes the
XMP-bearing source twice and a paired XMP-free source once, then reopens all three
sanitized outputs. It compares page geometry, the root-to-child field hierarchy,
and the child's Widget/page association, rectangle, flags, and appearance facts.
The final candidate audit reports one removed form-field XMP owner for each
XMP-bearing run and zero for the baseline. Field values and XML/PDF bytes are not
returned; the XMP-bearing input is never passed to ordinary open, transient output
bytes are wiped, and no PDF download is offered. Other fields, Widgets, metadata
owners, and unsupported root/child/page/catalog keys remain outside this profile
and are refused.

I65-48 adds `multiwidget-terminal-field-xmp-removal` for one untagged root
terminal `/FT /Tx` field with exactly two distinct separate Widget children on one
page. The field alone owns one distinct indirect typed XML `/Metadata` stream; the
page `/Annots` array contains those same Widgets in matching order. The journey
selects only `DocumentMetadata`, sanitizes the XMP-bearing source twice and a
paired XMP-free source once, then reopens only the three sanitized outputs. It
compares page geometry, field identity and both Widget identities/order, page
association, rectangles, flags, and appearance bindings. The candidate audit
reports one removed form-field XMP owner for each XMP-bearing run and zero for the
baseline. Reports do not expose field values or XML/PDF bytes; transient outputs
are wiped, ordinary open never receives the XMP-bearing source, and no PDF
download is offered. Extra fields, Widgets, annotations, unsupported owner keys,
and metadata on other objects remain refused. Verification remains deferred.

I65-219 adds `multiwidget-terminal-field-and-first-widget-xmp-removal` for the
exact one-page two-Widget root terminal Text profile from I65-48. The field and
first Widget own distinct typed XML `/Metadata` streams; the second Widget remains
metadata-free. The sample performs two paired-owner sanitizations and one owner-free
baseline, reopens outputs, and compares field and ordered Widget/page facts without
returning field values. Each rewrite reports one form-field and one annotation XMP
owner only after candidate audit; the baseline reports zero. XML/PDF bytes and
downloads are withheld, the XMP-bearing source is never ordinarily opened, and
transient output bytes are wiped.

I65-220 adds `multiwidget-terminal-field-and-second-widget-xmp-removal` for
the exact one-page two-Widget root terminal Text profile from I65-48. The field
and second Widget own distinct typed XML `/Metadata` streams; the first Widget
remains metadata-free. The sample performs two paired-owner sanitizations and one
owner-free baseline, reopens outputs, and compares field and both ordered
Widget/page facts without returning field values. Each rewrite reports one
form-field and one annotation XMP owner only after candidate audit; the baseline
reports zero. XML/PDF bytes and downloads are withheld, the XMP-bearing source is
never ordinarily opened, and transient output bytes are wiped.

I65-221 adds `multiwidget-terminal-field-all-widget-xmp-removal` for the exact
one-page two-Widget root terminal Text profile from I65-48. The field and both
Widgets own distinct typed XML `/Metadata` streams. The sample performs two
three-owner sanitizations and one owner-free baseline, reopens outputs, and compares
field plus both ordered Widget/page facts without returning field values. Each
rewrite reports one form-field and two annotation XMP owners only after candidate
audit; the baseline reports zero. XML/PDF bytes and downloads are withheld, the
XMP-bearing source is never ordinarily opened, and transient output bytes are wiped.

I65-222 adds Widget-only XMP removal on the same exact two-Widget terminal Text
profile: the first Widget, second Widget, or both Widgets may own distinct typed
XML `/Metadata` streams while the field has no metadata owner. Each shared Web
journey runs two rewrites and one owner-free baseline, compares the field and both
ordered Widget/page facts without returning field values, and reports zero
form-field owners plus one or two annotation owners after candidate audit. The
XMP-bearing source is never ordinarily opened; XML/PDF bytes and downloads are
withheld and transient outputs are wiped.

I65-223 adds paired field/Widget XMP removal for the exact cross-page two-Widget
terminal Text profile. One selected Widget on either page may own a distinct
typed XML `/Metadata` stream alongside the field; the other Widget remains
metadata-free. Each route runs two rewrites and an owner-free baseline, compares
field and both Widget/page facts without returning field values, and reports one
field plus one annotation owner after candidate audit. Payload bytes and PDF
downloads are withheld, and transient outputs are wiped.

I65-224 adds `crosspage-multiwidget-field-all-widget-xmp-removal` for the same
two-page topology when the field and both ordered Widgets own distinct typed XML
`/Metadata` streams. The shared Web route sanitizes the source twice and an
owner-free baseline once, compares field and both Widget/page facts, and reports
one field plus two annotation owners after candidate audit. It withholds field
values and payload bytes, avoids ordinary opening of the XMP-bearing source,
wipes transient outputs, and disables PDF downloads.

I65-225 adds `crosspage-multiwidget-field-first-widget-only-xmp-removal`,
`crosspage-multiwidget-field-second-widget-only-xmp-removal`, and
`crosspage-multiwidget-field-both-widgets-only-xmp-removal` for the exact
cross-page two-Widget Text profile. The first Widget, second Widget, or both may
own distinct typed XML `/Metadata` streams while the field has none. Each journey runs two
rewrites and an owner-free baseline, compares field and both Widget/page facts
without returning field values, and reports zero form-field owners plus one or
two annotation owners after candidate audit. It withholds payloads, avoids
ordinary opening of the XMP-bearing source, wipes outputs, and disables PDF
downloads.

I65-226 adds `nonterminal-field-and-widget-xmp-removal` for the exact one-page
root nonterminal Text field, one terminal Text child and one separate page-owned
Widget. The field and Widget own distinct typed XML `/Metadata` streams; the
child has none. Two rewrites and an owner-free baseline reopen sanitized outputs
only, preserve the hierarchy and Widget/page facts, and report one form-field
plus one annotation owner per rewrite and zero for the baseline. Values and
payload bytes are withheld, outputs are wiped, and PDF downloads are disabled.

I65-227 adds `nonterminal-field-widget-only-xmp-removal` for the exact one-page root nonterminal Text field, one terminal Text child and one separate page-owned Widget. The field and child have no metadata; the Widget owns one distinct typed XML `/Metadata` stream. Two rewrites and an owner-free baseline reopen sanitized outputs only, preserve hierarchy and Widget/page facts, and report zero form-field owners plus one annotation owner per rewrite, and zero of both for the baseline. Values and payload bytes are withheld, outputs are wiped, and downloads are disabled.

I65-49 adds `crosspage-multiwidget-field-xmp-removal` for one untagged root
terminal `/FT /Tx` field with one separate Widget on each of two pages. The field
alone owns one distinct indirect typed XML `/Metadata` stream; each page's sole
`/Annots` entry points to its respective Widget, and the field `/Kids` order
matches page order. The journey selects only `DocumentMetadata`, sanitizes the
XMP-bearing source twice and a paired XMP-free source once, then reopens only the
three sanitized outputs. It compares field identity/type/value internally,
Widget identities/order/page associations and facts, plus page count/order and
MediaBoxes. The candidate audit reports one removed form-field XMP owner for
each XMP-bearing run and zero for the baseline. Reports omit field values and
XML/PDF bytes; transient buffers are wiped, ordinary open never receives the
XMP-bearing source, and no PDF download is offered. Verification remains deferred.

I65-50 adds `two-child-nonterminal-field-xmp-removal` for one untagged root
nonterminal `/FT /Tx` field with two terminal text children, each with one
separate Widget on the same page. The root field alone owns one distinct indirect
typed XML `/Metadata` stream. The journey selects only `DocumentMetadata`,
sanitizes the XMP-bearing source twice and a paired XMP-free source once, then
reopens only the three sanitized outputs. It compares the root/child hierarchy,
both child field facts and Widget identities/order, page associations, rectangles,
flags, appearance facts, and page geometry. The candidate audit reports one
removed form-field XMP owner for each XMP-bearing run and zero for the baseline.
Reports omit field names/values and XML/PDF bytes; transient outputs are wiped,
ordinary open never receives the XMP-bearing input, and PDF downloads are
disabled. Verification remains deferred.

I65-228 adds `two-child-nonterminal-field-and-first-widget-xmp-removal` for the exact one-page two-child nonterminal Text profile. The root field and first ordered Widget own distinct typed XML `/Metadata` streams; the second Widget remains metadata-free. I65-229 adds the alternative second-Widget owner position; the first Widget and both children remain metadata-free. I65-230 admits both Widget owners together with the root field owner, requiring all three typed XML streams to be distinct. I65-231 adds cross-page paired root-field/one-Widget XMP at either page position; the other Widget stays metadata-free. I65-232 admits both Widget owners together with the root field owner, requiring all three streams to be distinct. I65-233 admits Widget-only owners on the first Widget, second Widget, or both Widgets of the exact cross-page nonterminal hierarchy, with no field or child metadata. I65-234 admits the same owner positions for the exact one-page two-child nonterminal hierarchy. I65-235 and I65-236 remove one distinct child-field typed XML owner at either child position while the root, other child, and Widgets have no metadata. I65-237 adds `two-child-nonterminal-both-child-fields-xmp-removal`, removing distinct typed XML owners from both children while the root and Widgets remain metadata-free. Two rewrites and an owner-free baseline reopen sanitized outputs only, preserve hierarchy and child/Widget/page facts, and report one or two form-field owners and zero annotation owners per rewrite, and zero of each for the baseline. Values and payload bytes are withheld, outputs are wiped, ordinary open never receives the XMP-bearing input, and downloads are disabled.

I65-51 adds `crosspage-two-child-nonterminal-field-xmp-removal` for one
untagged root nonterminal `/FT /Tx` field with two terminal text children, each
with one separate Widget on a different page. The root field alone owns one
distinct indirect typed XML `/Metadata` stream. The journey selects only
`DocumentMetadata`, sanitizes the XMP-bearing source twice and a paired XMP-free
source once, then reopens only the three sanitized outputs. It compares the
root/child hierarchy, both child field facts and Widget/page associations,
plus page order and MediaBoxes. The candidate audit reports one removed
form-field XMP owner for each XMP-bearing run and zero for the baseline. Reports
omit field names/values and XML/PDF bytes; transient outputs are wiped, ordinary
open never receives the XMP-bearing input, and PDF downloads are disabled.
Verification remains deferred.

I65-55 adds `choice-combo-field-xmp-removal` for one exact root terminal `/FT /Ch`
Combo field with Combo-only `/Ff 131072`, two ordered choices, one selected value,
one separate Widget and one normal Form appearance. The field alone owns one
distinct typed XML `/Metadata` stream. The sample selects only `DocumentMetadata`,
sanitizes the fixed XMP-bearing source twice and a structurally paired XMP-free
baseline once, and reopens only those sanitized outputs. It compares field and
Widget identity, Combo flags, option count/order, expected selected-value equality,
appearance binding and page geometry without exposing choice strings. The final
candidate audit reports one removed field-XMP owner per XMP-bearing run and zero
for the baseline. XML/PDF bytes and PDF downloads are withheld; transient outputs
are wiped. Other field/widget/page/catalog metadata owners and choice profiles
outside this exact fixture remain unsupported. Verification is deferred.

I65-211 adds `choice-combo-field-and-widget-xmp-removal` for the same exact
non-editable Combo profile when both the field and its separate page-owned Widget
have distinct indirect typed XML `/Metadata` streams. Two XMP-bearing rewrites
remove and audit one form-field owner and one annotation owner each; the paired
source has neither owner and reports zero. Option order, selected-value behavior,
Widget appearance/geometry and page facts are compared without exposing choice
strings or XML/PDF bytes. Widget-only Combo metadata and list, multi-select, radio,
editable or extra-owner profiles remain unsupported. Verification is deferred.

I65-52 adds `checkbox-field-xmp-removal` for one untagged root terminal `/Btn`
checkbox field with one distinct separate Widget reference as its only `/Kids`
entry. The field alone owns one distinct indirect typed XML `/Metadata` stream;
the field `/V` and Widget `/AS` are `/Off`, and the Widget's normal appearance
dictionary binds `/Off` and `/Yes` to separate indirect Form streams. The
journey selects only `DocumentMetadata`, sanitizes the XMP-bearing source twice
and a structurally paired XMP-free source once, and reopens only those three
sanitized outputs. It compares field/Widget identity and type, state, both
appearance bindings, and the page count and MediaBox. The final candidate audit
reports one removed form-field XMP owner per XMP-bearing run and zero for the
baseline. Reports omit field values and XML/PDF bytes; transient outputs are
wiped, ordinary open never receives the XMP-bearing source, and PDF downloads
are refused. Verification remains deferred.

I65-53 adds `pushbutton-field-xmp-removal` for one untagged root terminal
pushbutton `/Btn` field with `/Ff 65536`, one separate Widget child and one
normal indirect Form appearance. The field alone owns one distinct indirect
typed XML `/Metadata` stream; `/V`, `/DV`, and Widget `/AS` are absent. The
journey selects only `DocumentMetadata`, sanitizes the XMP-bearing source twice
and a structurally paired XMP-free source once, and reopens only those sanitized
outputs. It compares pushbutton type/flag, absent value/state entries, normal
appearance binding and Widget/page facts. The final candidate audit reports
one removed form-field XMP owner per XMP-bearing run and zero for the baseline.
Reports omit field values and XML/PDF bytes; transient outputs are wiped,
ordinary open never receives the XMP-bearing source, and PDF downloads are
refused. Verification remains deferred.

I65-54 adds `unsigned-signature-field-xmp-removal` for one exact root unsigned
`/FT /Sig` field with one separate Widget, one normal appearance, and one typed
XMP `/Metadata` owner on the field. It selects only `DocumentMetadata`, runs two
sanitizations of the fixed XMP-bearing source and one of its structurally paired
XMP-free baseline, and reopens only those sanitized outputs. The report compares
field and Widget identity/type, unsigned state, flags, normal appearance binding,
rectangle, page association, and page geometry without exposing signature-related
values. The final audit reports one removed field-XMP owner per XMP-bearing run
and zero for the baseline. XML/PDF bytes and PDF downloads are withheld; transient
output bytes are wiped and the XMP-bearing input is never passed to ordinary open.
Verification remains deferred.

I65-56 adds `choice-list-field-xmp-removal` for one exact root terminal
`/FT /Ch` list field with `/Ff 0`, two ordered options, one selected value, one
separate Widget and one normal Form appearance. The field alone owns one typed
XML `/Metadata` owner. The sample selects only `DocumentMetadata`, sanitizes the
fixed XMP-bearing source twice and a structurally paired XMP-free baseline once,
and reopens only sanitized outputs. It compares field/Widget identity, list
flags, option count, selected-value equality, appearance binding and page
geometry without returning choice strings. The final audit reports one removed
field-XMP owner per XMP-bearing run and zero for the baseline. XML/PDF bytes and
downloads are withheld; transient outputs are wiped and verification remains
deferred.

### Terminal radio field XMP removal — verification deferred

I65-57 adds `radio-field-xmp-removal` for one exact root terminal Radio field with two ordered distinct Widget references, one selected radio state, separate normal appearance state maps, and one typed field `/Metadata` stream. The sample selects only `DocumentMetadata`, sanitizes the fixed XMP-bearing source twice and a structurally paired XMP-free baseline once, then reopens only those sanitized outputs. It compares field/Widget identities, radio flags, expected-selected-state match and state counts, appearance bindings, and page geometry without returning field values or state names. The final audit reports one removed field-XMP owner per XMP-bearing run and zero for the baseline. XML/PDF bytes and downloads are withheld; transient output bytes are wiped. Verification remains deferred.
### Multiselect List field XMP removal — verification deferred

I65-58 adds `multiselect-list-field-xmp-removal` for one untagged root terminal
`/FT /Ch` List field with MultiSelect-only `/Ff 2097152`, two ordered choices,
both values selected in option order with `/I [0 1]`, one separate Widget, and
one normal Form appearance. The field alone owns one typed XML `/Metadata`
stream. The sample selects only `DocumentMetadata`, sanitizes two fixed
XMP-bearing sources and one structurally paired XMP-free baseline, then reopens
only sanitized outputs. It compares field/Widget identity, flags, option and
selection counts, ordered match facts, appearance binding and page geometry
without returning option or value strings. The final audit reports one removed
field-XMP owner per XMP-bearing run and zero for the baseline. XML/PDF bytes and
downloads are withheld; transient outputs are wiped and verification remains
deferred.

### Form XObject XMP removal — verification deferred

I65-59 adds `form-xobject-xmp-removal` for one exact Form XObject reached from
the sole page's direct `/Resources /XObject /Fm` binding. The Form has a direct
empty `/Resources`, `/BBox [0 0 72 72]`, and one distinct indirect typed XML
`/Metadata` owner. The unfiltered Form body is exactly `0 0 72 72 re f`; the
sole unfiltered page stream is exactly `q 1 0 0 1 72 72 cm /Fm Do Q`. The
sample selects only `DocumentMetadata`, sanitizes the fixed XMP-bearing source
twice and its structurally paired XMP-free baseline once, and reopens only
sanitized outputs. It compares page count/order and MediaBox and reports the
candidate-audited removed Form-owner count. The public reader does not expose
Form XObject resource bindings, so no Form-stream or binding inspection is
claimed. Additional XObjects, indirect/shared resource dictionaries, other
metadata owners or unsupported Form keys are refused. XML/PDF bytes and
downloads are withheld; transient outputs are wiped. Verification remains
deferred.

### Image XObject XMP removal — verification deferred

I65-68 adds `image-xobject-xmp-removal` for one exact Image XObject reached from
the sole page's direct `/Resources /XObject /Im` binding. The admitted image is
1x1 DeviceGray with 8 bits per component, one unfiltered sample byte, and one
distinct indirect typed XML `/Metadata` stream. I65-120 adds
`image-rgb-xobject-xmp-removal` for the same exact binding with a 1x1 DeviceRGB
image and three unfiltered `0x7f` sample bytes; I65-121 adds
`image-cmyk-xobject-xmp-removal` with four such bytes in a 1x1 DeviceCMYK image.
All three profiles remove only the typed XML owner and preserve the sample and
page resource binding. Their sole
page stream is exactly
`q 1 0 0 1 72 72 cm /Im Do Q`. The shared sample selects only
`DocumentMetadata`, sanitizes the fixed XMP-bearing source twice and its paired
XMP-free baseline once, and reopens only sanitized outputs. It reports the
candidate-audited removed-owner count and compares page count/order and MediaBox.
The public reader exposes neither the resource binding nor image stream, so the
sample makes no such observation claim. Additional XObjects, indirect/shared
resource dictionaries, aliased metadata, other owners, filters, masks, and
unsupported dictionary keys are refused. XML/PDF bytes and downloads are
withheld; transient outputs are wiped. Verification remains deferred.

### ICC profile XMP removal — verification deferred

I65-69 adds `icc-profile-xmp-removal` for the exact one-page RGB ICCBased
profile reached through direct page `/Resources /ColorSpace /CS`. The profile has
`/N 3`, `/Filter /ASCIIHexDecode`, a bounded encoded ICC body, and one distinct
typed XML `/Metadata` stream. The page content is the fixed color-setting and
filled-rectangle program from the Architect contract. The shared sample selects
only `DocumentMetadata`, sanitizes the XMP-bearing source twice and a structurally
paired XMP-free baseline once, and reopens only sanitized outputs to compare page
count/order and MediaBox. The candidate audit reports one removed owner only after
proving the metadata stream unreachable and the ICC profile and page binding
retained. The public reader does not expose the resource binding or ICC payload;
the sample withholds ICC/XML/PDF bytes and disables downloads. Other profile,
resource, alias, metadata, and page-content shapes are refused. Verification is
deferred.

I65-111 adds a separate `icc-cmyk-profile-xmp-removal` journey for the fixed
four-component `sample-color/cmyk-lut16.icc` profile. It keeps the same one-page
and direct-resource constraints, requires `/N 4` plus the exact four-component
page program, and carries that component count into the final candidate audit.
The sample performs two XMP-bearing rewrites and one paired XMP-free baseline,
reopening sanitized outputs only. RGB remains available through the original
`icc-profile-xmp-removal` journey. Other CMYK profile/resource/content shapes
remain refused; verification is deferred.

I65-112 adds `icc-gray-profile-xmp-removal` for the fixed one-component
`sample-color/v4-gray.icc` profile. It requires `/N 1` and the exact one-value
page program, carries the component count into the candidate audit, and keeps
the existing RGB and CMYK journeys. The shared demo runs two XMP-bearing
rewrites and one paired XMP-free baseline, reopening sanitized outputs only and
withholding ICC/XML/PDF bytes. Other Gray ICC/resource/content shapes remain
refused; verification is deferred.

I65-113 adds `hidden-mode-three-page-text-removal` for one unfiltered whole
page-content stream containing a fixed text-show program with rendering mode
`3`. It requires the exact one-page geometry, direct Helvetica Type 1 font
binding, and no other content owners. The full rewrite replaces `/Contents`
with an empty array, and the candidate audit proves the source stream unreachable before reporting one
removed hidden-text content occurrence. The shared Web journey performs two
rewrites, reopens sanitized outputs only, and compares page facts with an
empty-content baseline. A visible-text control confirms other non-empty page
content is refused. Text/PDF bytes are withheld and downloads remain disabled;
verification is deferred.

I65-114 adds `hidden-mode-three-page-text-array-removal` for the same exact
stream when `/Contents` is a direct one-entry array. A paired array-form
empty-stream baseline reports zero removals; a two-entry array is refused.
The journey reopens sanitized outputs only, compares the fixed page facts and
withholds text/PDF bytes. Downloads remain disabled and verification deferred.

I65-115 admits a two-reference `/Contents` array when exactly one stream is the
fixed hidden program and the distinct companion stream is zero-byte; either
order is accepted. The full rewrite outputs an empty array and the final audit
proves the hidden stream unreachable. A non-empty companion is refused. The
shared journey reopens sanitized outputs only and compares them with a two-empty
stream baseline; text/PDF bytes remain withheld and verification is deferred.

I65-116 admits a page `/Contents` reference to a direct array object containing
the exact hidden stream, with the same optional zero-byte companion profile.
The candidate audit proves both the hidden stream and array-container identity
unreachable. The Web journey compares two sanitized outputs with an
indirect-array empty-stream baseline and withholds text/PDF bytes; verification
is deferred.

I65-117 adds `hidden-mode-three-page-text-indirect-array-empty-companion-removal`
to demonstrate the already-admitted two-entry indirect array with one distinct
zero-byte stream. The paired baseline uses two empty streams. This adds shared
sample coverage without widening the sanitizer contract; verification remains
deferred.

I65-118 admits the same exact hidden page-text program from one plain
`/FlateDecode` stream. The stream dictionary must contain exactly `/Length` and
`/Filter /FlateDecode`; decode parameters, filter chains and any other decoded
program are refused. Existing synchronous/asynchronous reader leases enforce
content, work and storage limits, and the final candidate audit proves the source
stream unreachable. The shared journey pairs two sanitizations with an empty
content baseline; a nonmatching Flate stream refusal control commits no output.
Decoded text and PDF bytes are withheld. Verification remains deferred.

I65-119 adds shared-Web coverage for that same Flate stream through one-entry and
two-entry direct `/Contents` arrays and indirect `/Contents` array objects. The
two-entry journeys place the distinct zero-byte companion before and after the
hidden stream. Each journey retains the empty-content baseline, reports only
candidate-audited removal facts, and withholds decoded text and PDF bytes.
Verification remains deferred.

### URI Link XMP removal — verification deferred

I65-70 adds `uri-link-xmp-removal` for an exact one-page sole page-owned Link
with a direct `/A << /S /URI /URI (https://example.invalid/retained) >>` and
one distinct typed XML `/Metadata` stream. Admission also requires the bounded
page-tree path, an empty direct page `/Resources`, an empty direct content
stream, and exact rectangle, flags and contents. The rewrite omits only
`/Metadata`; candidate audit proves its stream unreachable before reporting one
removed annotation metadata owner, with zero action owners removed. The shared
Web demo runs two XMP-bearing sanitizations and one paired XMP-free baseline,
reopens sanitized outputs only, and compares URI, Link facts and page geometry.
It never ordinarily opens the XMP-bearing source or exposes XML/PDF bytes, and
PDF downloads are disabled. Other Link metadata/action profiles are refused.
Verification remains deferred.
### Combined URI Link metadata and action removal — verification deferred

I65-71 composes `DocumentMetadata | ActionsAndScripts` for the exact I65-70
sole page-owned URI Link. The full rewrite removes only its typed XML
`/Metadata` and primary `/A`, leaving the Link present without a target. Two
XMP-bearing runs and one paired XMP-free baseline reopen sanitized outputs only
and compare targetless Link facts and page count/order/MediaBox. Final reports
show metadata-owner counts `1/1/0` and action-owner counts `1/1/1`; candidate
audit proves the metadata stream and action closure unreachable first. The
sanitizer does not execute the URI action. Other combined Link profiles are
refused; verification remains deferred.

### FreeText primary action removal — verification deferred

I65-91 adds `freetext-primary-action-removal` under
`PdfSanitizationPolicy.ActionsAndScripts` for one exact sole page-owned FreeText
annotation with a direct string `/Contents`, no appearance, fixed rectangle and
flags, and exactly one opaque `/A` owner beyond the known annotation fields. The
rewrite removes only `/A`; it does not resolve, decode, traverse or execute the
action, and it preserves the annotation text without returning it. Two runs
report candidate-audited action-owner counts. The journey does not reopen
outputs because the ordinary reader does not currently admit visible FreeText;
it makes no reopened annotation-fact claim. A null-valued extra `/AA` control
refuses before output commit. The sample blocks PDF downloads. Verification
remains deferred.

### Hidden annotation removal — verification deferred

I65-92 adds `hidden-text-no-view-annotation-removal` under `HiddenContent` for
the exact I65-72 sole Text profile with `/F 32` (`NoView`). Because NoView hides
the annotation from ordinary display, the explicit HiddenContent policy removes
it even though the Hidden bit is absent. Two rewrites reopen only the outputs
and report subtype, flags, page geometry, zero annotations and candidate-audited
removal counts; annotation text and PDF bytes remain withheld. The prior
nonhidden refusal control now uses `/F 4` (Print-only). Verification remains
deferred.

I65-93 adds `hidden-square-no-view-annotation-removal` for the exact I65-75
sole Square profile with `/F 32` (`NoView`). The sanitizer removes the complete
annotation under `HiddenContent` and leaves page content unchanged. Two rewrites
reopen only the outputs and report source flags, subtype, page geometry, zero
remaining annotations and final-audited removal counts; PDF bytes are withheld.
Verification remains deferred.

I65-94 extends the exact HiddenContent profiles to `/F 32` (`NoView`) for
Circle, Stamp, Line, Ink, Polygon, PolyLine, Highlight, Underline, StrikeOut,
Squiggly, Link, FreeText, Caret and Redact, and for Popup only as the hidden
member of a reciprocal Text/Popup pair. The full rewrite removes the annotation
and verifies its absence through the final candidate audit; the Popup case also
clears the retained Text's `/Popup` reference. Two runs reopen sanitized outputs
only and report subtype, source flags, fixed page facts and removal counts
without text, geometry payloads or PDF bytes. Verification remains deferred.

I65-95 admits defined `/F` combinations containing `NoView` across those exact
profiles, including `Print`, while still refusing unknown flag bits and
`ToggleNoView` combinations because visibility can be changed interactively.
Earlier Hidden-bit combinations keep their existing admission rules. The shared
Text journey demonstrates `/F 36` (`NoView | Print`), sanitizes twice, reopens
outputs only, reports safe flags and candidate-audited removal counts, and
blocks downloads. Since `Print` permits printed display, selecting
`HiddenContent` removes the annotation from both screen and print output.
Verification remains deferred.

I65-96 extends the existing exact sole-annotation profiles to direct `/OC`
references to the only OCG in a minimal optional-content graph, off in the
default View configuration. The shared Text journey demonstrates this rule.
Alternate configurations, usage applications, OCG usage metadata, and OCMD memberships
refuse. The sanitizer evaluates visibility under the active reader resource
budget, then removes the annotation permanently; the catalog's now-unused OCG
graph is preserved and no layer-metadata removal is claimed. Two rewrites reopen
only sanitized outputs, report fixed page facts and audited removal counts, and
withhold annotation text, group identifiers and PDF bytes. Optional-content
marked content and other annotation/XObject memberships remain unsupported.
Verification remains deferred.

I65-97 adds `redact-primary-action-removal` for one exact sole page-owned Redact
annotation with one opaque primary `/A`. The full rewrite removes that action
owner and preserves the annotation; it does not apply redaction or alter page
content. Two runs report the final candidate-audited action-owner count. The
action-bearing source and outputs are not opened through the ordinary reader;
annotation contents, QuadPoints, action payload, and PDF bytes are withheld. A
null-valued `/AA` extra-owner control refuses before output commit. Verification
is deferred.

I65-98 adds `hidden-text-optional-content-no-view-removal`, extending the exact
I65-96 Text profile to `/F 32` (`NoView`) with the only OCG off in the default
View configuration. It permanently removes the annotation, preserves the
now-unused OCG graph, sanitizes twice and reopens outputs only. The report hides
annotation text, group identifiers and PDF bytes; other OCG flag combinations
remain unsupported. Verification is deferred.

I65-99 adds `hidden-square-optional-content-no-view-removal`, extending the
exact I65-96 Square profile to `/F 32` (`NoView`) with its direct `/OC` group
off in the default View configuration. The sanitizer permanently removes the
Square, preserves the now-unused OCG graph, sanitizes twice and reopens outputs
only. The report withholds group identifiers and PDF bytes. Other subtype/OCG
combinations remain unsupported; verification is deferred.

I65-100 adds `hidden-circle-optional-content-no-view-removal`, extending the
exact I65-96 Circle profile to `/F 32` (`NoView`) with its direct `/OC` group
off in the default View configuration. The sanitizer permanently removes the
Circle, preserves the now-unused OCG graph, sanitizes twice and reopens outputs
only. The report withholds group identifiers and PDF bytes. Other subtype/OCG
combinations remain unsupported; verification is deferred.

I65-101 adds the same exact `/F 32` plus default-OFF OCG combination for Stamp,
Line, Ink, Polygon, PolyLine, Highlight, Underline, StrikeOut, Squiggly, Link,
FreeText, Caret, and Redact. Each profile retains its existing exact dictionary
and ownership constraints; the sanitizer removes the annotation and audits zero
remaining annotations. Thirteen shared Web journeys sanitize twice, reopen only
outputs, withhold payloads/group identifiers/PDF bytes, and block downloads.
I65-102 adds the exact reciprocal Text/Popup pair case; other OCG flag
combinations remain unsupported. Verification is deferred.

I65-102 adds `hidden-popup-optional-content-no-view-removal` for one exact
reciprocal Text/Popup pair with a retained Text at `/F 0` and a Popup at `/F 32`
whose direct `/OC` group is off in the default View configuration. The full
rewrite removes only the Popup and clears the Text's `/Popup` reference; the
candidate audit requires one remaining Text and no reachable Popup. Two runs
reopen sanitized outputs only, withhold annotation/group data and PDF bytes, and
block downloads. Visible Popup cases remain refused; verification is deferred.

I65-72 through I65-90 extend `PdfSanitizationPolicy.HiddenContent` for one exact
page-owned Text, FreeText, Caret, Redact, Square, Circle, Stamp, Line, Ink, Polygon, PolyLine, Highlight, Underline, StrikeOut, Squiggly, or internal-destination Link annotation whose defined flags contain Hidden, sole in its direct `/Annots` array, or one reciprocal Text/Popup pair whose Popup alone has Hidden, on a one-page
document with empty direct resources and a zero-byte direct content stream. The
full rewrite omits each Hidden annotation and its page slot. For the Popup pair,
it removes the Text parent's `/Popup` entry and the final save reachability audit
refuses if the Popup remains reachable. Candidate inventory requires no
annotations for sole-annotation profiles and one retained Text for the Popup
pair before the report returns
`RemovedHiddenAnnotationOwnerOccurrences`; the Text-specific
`RemovedHiddenTextAnnotationOwnerOccurrences` remains available for Text profiles.
The shared Web journeys each sanitize twice and reopen only sanitized outputs.
The Popup-pair journey removes only the hidden Popup, removes its `/Popup` link
from the retained Text, and reports one retained Text annotation; other journeys
compare page geometry and annotation counts. A null-valued extra annotation
owner and an annotation without the
Hidden flag are refused before output. The `/F 6` sample combines Hidden and
Print; FreeText, Caret and Redact require a direct string `/Contents` and have no
appearance. Redact also requires the fixed `/QuadPoints`; removing that
annotation does not apply redaction or alter page content.
Text, Square, Circle, Stamp, Line, and Ink admit defined flag
combinations containing Hidden, while Polygon, PolyLine, internal-destination Link, Popup, Highlight, Underline, StrikeOut, and Squiggly accept any defined flag combination containing Hidden; the Popup pair retains its unhidden Text member with flags zero; Link requires `/Dest [3 0 R /Fit]` to its own page. The
Square and Circle dictionaries have only `/Type`, `/Subtype`, `/P`, `/Rect`,
and `/F`; the Stamp dictionary also has `/Name /Draft`, the Line dictionary adds `/L [10 20 80 40]`, and the Ink dictionary adds one
`/InkList [[10 20 80 40]]` stroke; Polygon requires `/Vertices [10 20 80 20 40 40]`, PolyLine requires `/Vertices [10 20 80 40]`, and the markup profiles require `/QuadPoints [10 40 80 40 10 20 80 20]`. Polygon, PolyLine, internal-destination Link, Popup, Highlight, Underline, StrikeOut, and Squiggly accept any defined flag combination containing Hidden; the retained Text member of the Popup pair requires flags zero. Link requires `/Dest [3 0 R /Fit]` to its own page. Hidden text rendering, marked page-content layers, optional-content uses outside the I65-96 exact annotation profiles, clipping, off-page content, and other annotation types remain unsupported.
Verification remains deferred.
I65-103 adds `caret-primary-action-removal` under
`PdfSanitizationPolicy.ActionsAndScripts` for one exact sole page-owned Caret
annotation with direct string `/Contents`, no appearance, fixed rectangle and
flags, and one opaque `/A` owner. It removes only `/A` without resolving,
decoding, traversing or executing the action. Two runs report final-candidate
audited action-owner counts while withholding annotation text and action
contents. Outputs are not reopened because the ordinary reader does not
currently admit visible Caret annotations; no retained annotation facts are
claimed. A null-valued extra `/AA` control refuses before output commit.
Verification remains deferred.
I65-104 adds `freetext-annotation-xmp-removal` under
`PdfSanitizationPolicy.DocumentMetadata` for one exact sole page-owned FreeText
annotation. It requires a direct string `/Contents`, no appearance, fixed
`/Rect [10 20 80 40]`, `/F 4`, empty direct page resources, a direct zero-byte
page content stream, and exactly one indirect typed XML `/Metadata` owner beyond
the required annotation keys. Duplicate keys and extra owners are refused by key
presence. Two XMP-bearing rewrites report the final candidate-audited annotation
metadata-owner count and compare it with a paired XMP-free sanitizer pass. The
outputs are not reopened because the ordinary reader does not admit visible
FreeText annotations; annotation text, XML and PDF bytes are withheld. Verification
remains deferred.
I65-105 adds `caret-annotation-xmp-removal` under
`PdfSanitizationPolicy.DocumentMetadata` for one exact sole page-owned Caret
annotation. It requires direct string `/Contents`, no appearance, fixed
`/Rect [10 20 80 40]`, `/F 4`, empty direct page resources, a direct zero-byte
page content stream, and exactly one indirect typed XML `/Metadata` owner beyond
the required annotation keys. Duplicate keys and extra owners are refused by key
presence. Two XMP-bearing rewrites report the final candidate-audited annotation
metadata-owner count and compare it with a paired XMP-free sanitizer pass. The
outputs are not reopened because the ordinary reader does not admit visible
Caret annotations; annotation text, XML and PDF bytes are withheld. Verification
remains deferred.
I65-106 adds `redact-annotation-xmp-removal` under
`PdfSanitizationPolicy.DocumentMetadata` for one exact sole page-owned Redact
annotation. It requires direct string `/Contents`, fixed
`/Rect [10 20 80 40]`, `/F 4`, the fixed `/QuadPoints`, no appearance, empty
direct page resources, a direct zero-byte page content stream, and exactly one
indirect typed XML `/Metadata` owner beyond the required annotation keys.
Duplicate keys and extra owners are refused by key presence. Two XMP-bearing
rewrites report the final candidate-audited annotation metadata-owner count and
compare it with a paired XMP-free sanitizer pass. The outputs are not reopened;
annotation contents, quadrilaterals, XML and PDF bytes are withheld. Removing
metadata does not apply redaction or alter page content. Verification remains
deferred.

I65-107 also removes a leaf page `/PieceInfo` owner when its direct application
dictionary contains exactly one direct string `/LastModified` and one direct
string `/Private`, with no duplicate or additional keys. The shared Web sample
performs two full rewrites, reopens only the sanitized outputs, and reports the
removed owner count and page inventory. It withholds application strings and
PDF bytes; the extra-key refusal control commits no output. Other private-data
shapes remain unsupported. Verification is deferred.

I65-108 extends that profile to multiple distinct direct application entries,
each with direct string `/LastModified` and `/Private` values. I65-109 allows
`/Private` to contain nested direct arrays and dictionaries, names, numbers,
strings, booleans, and nulls. References at any depth and malformed values
refuse. Iterative traversal is bounded by reader work, storage, depth and
`MaxMetadataBytes` limits. The report counts the page owner once, not each
application entry, and exposes none of their values. Every application must retain exactly `/LastModified` and `/Private`. A non-adjacent repeated nested key has a refusal control that commits no output. The shared nested-value
journey reopens two sanitized outputs; an indirect-value control refuses before
commit. Verification remains deferred.

I65-122 adds `catalog-pieceinfo-private-data-removal` for one Catalog
`/PieceInfo` owner under `DocumentMetadata`. It uses the same direct application
dictionary, string `/LastModified`, nested direct `/Private` values, and bounded
work/storage/depth/metadata accounting as the leaf-page profile. The report has
a separate catalog-owner count, and the candidate audit rejects any surviving
`/PieceInfo`. Two sanitizations are paired with a `/PieceInfo`-free baseline;
the sample reopens sanitized outputs only and withholds private values and PDF
bytes. Verification remains deferred.


I65-123 adds `hidden-optional-content-page-text-removal` under `HiddenContent`. It removes one whole direct page-content stream only when the exact visible text program is enclosed in `/OC /OC0 BDC … EMC` and the sole OCG is off in the default View configuration. Admission requires the fixed one-page/font/resource profile and one stream; the stream is either unfiltered or has one `FlateDecode` filter with no parameters. The final candidate audit proves the source stream identity unreachable before the existing hidden-text-content count is reported. The unused OCG graph is preserved. The shared Web journey runs two rewrites and a paired empty-content baseline, reopens sanitized outputs only, reports page geometry and final-audited counts, and withholds text, group identifiers and PDF bytes. Other marked-content, optional-content XObject, shared-resource, multi-page and partial-stream profiles remain unsupported. Verification is deferred.


I65-124 admits the direct and indirect `/Contents` array forms of the exact I65-123 default-off optional-content text profile: a one-entry array or two references containing the matching text stream and one distinct zero-byte companion, in either order. The final candidate audit proves the content stream and, for an indirect array, its container unreachable before reporting. Six shared Web journeys pair two source rewrites with an empty-content baseline. A refusal control confirms that an extra non-empty companion is rejected before output. Verification remains deferred.


I65-125 admits one exact unfiltered rendering-mode-7 page-text stream under HiddenContent, only when no later page content can be affected by its clipping path. The shared Web journey compares two rewritten outputs to an empty-content baseline and withholds text and PDF bytes. Other clipping programs remain unsupported. Verification is deferred.


I65-126 extends the exact unfiltered rendering-mode-7 stream to one-entry and two-entry direct /Contents arrays and matching indirect-array objects. Two-entry arrays admit one distinct zero-byte companion in either order and refuse any additional non-empty stream. Six shared Web journeys pair two rewrites with empty-content baselines; a refusal control confirms the non-empty companion boundary. Verification remains deferred.


I65-127 extends the exact mode-7 profile to a single FlateDecode stream with no decode parameters or filter chain. The sanitizer compares the complete decoded program through its bounded sync/async stream leases and preserves the no-later-page-content condition. Seven shared Web journeys cover direct and array representations; the paired baselines contain no hidden content, and a refusal control uses different decoded bytes. Verification remains deferred.


I65-128 admits one exact unfiltered text stream positioned at [300 300] only for the one-page [0 0 200 100] MediaBox with the default CropBox. The whole visible-text program lies outside the page. One-entry and two-entry direct/indirect /Contents arrays are supported, with one distinct zero-byte companion in either order. A refusal control moves the text origin inside the page. Seven shared journeys pair two rewrites with empty-content baselines. Verification remains deferred.


I65-129 admits one exact unfiltered text stream whose text fill uses a referenced /ExtGState containing only /Type /ExtGState and /ca 0. The fixed one-page Helvetica profile has no later page content, so removal cannot affect later painting. The shared Web journey compares two rewrites with an empty-page baseline; the nonzero-alpha refusal control confirms the profile boundary. Other transparency and graphics-state combinations remain unsupported. Verification remains deferred.

I65-130 extends the exact zero-alpha page-text profile to stroked glyph outlines using text rendering mode 1 and /CA 0 in the referenced ExtGState. It requires the same one-page Helvetica profile, one Contents stream and no later page content. The shared Web journey compares two rewrites with an empty-page baseline; a /CA 0.5 control refuses. Other stroking-alpha and transparency combinations remain unsupported. Verification remains deferred.

I65-131 extends the zero-alpha page-text profile to exact rendering-mode-2 fill-and-stroke text. Both /ca and /CA must be zero in the referenced ExtGState, whose only keys are /Type, /ca and /CA. Two refusal controls independently make either channel nonzero. The shared Web journey compares two rewrites with an empty-page baseline. Arrays, filtered content and later page content remain unsupported. Verification remains deferred.


I65-132 admits exact unfiltered text-clipping modes 4, 5 and 6 only when their required alpha channels are zero: `/ca 0` for mode 4, `/CA 0` for mode 5, and both for mode 6. The fixed `q … Q` program contains the clipping effect and requires no later page content. Three shared-Web journeys compare two rewrites with an empty-page baseline; four controls refuse nonzero required alpha. I65-132 uses one direct stream; I65-133 adds the stated array forms. 

I65-133 adds direct and indirect one-entry /Contents arrays to the exact zero-alpha text profiles for rendering modes 0, 1, 2, 4, 5, and 6. Each shared-Web journey performs two sanitizations and compares reopened output facts with an empty-page baseline. The final candidate audit must prove the text stream and any indirect array container unreachable. A visible second stream remains unsupported; I65-134 adds one distinct zero-byte companion in either order. Verification is deferred.

I65-134 extends each exact zero-alpha text profile to two-entry direct and indirect `/Contents` arrays with one distinct zero-byte companion in either order. Four shared-Web journeys per rendering mode compare two rewrites with an empty-page baseline. The candidate audit must retire both streams and any indirect array object; visible companions and additional entries still refuse. Verification remains deferred.


I65-135 admits each exact zero-alpha text program in one direct `/Contents` stream compressed with exactly one `/FlateDecode` filter, no decode parameters and no chain. Sync and async matching use existing bounded content leases and resource budgets, and compare the complete decoded bytes. One journey per rendering mode compares two rewrites with an empty-page baseline; a refusal control uses different decoded bytes. Verification is deferred.


I65-136 extends the exact FlateDecode zero-alpha profiles to one-entry direct and indirect `/Contents` arrays for modes 0, 1, 2, 4, 5, and 6. Twelve shared-Web journeys compare two rewrites with an empty-page baseline and rely on the final candidate audit for both stream and indirect-array retirement. I65-137 adds a zero-byte companion to two-entry filtered arrays; visible companions and extra entries remain unsupported. Verification is deferred.


I65-137 extends the FlateDecode zero-alpha profiles to a two-entry direct or indirect `/Contents` array containing the hidden stream and one distinct zero-byte companion in either order. Four shared-Web journeys per rendering mode cover both array forms and orders with two rewrites and an empty-page baseline. Visible companions and additional entries remain unsupported; the final candidate audit retires both streams and any indirect array object. Verification is deferred.


I65-138 adds a refusal control for an extra /SMask /None entry on the zero-alpha ExtGState profile; no output is committed.

I65-139 admits an explicit /BM /Normal entry with the exact zero-alpha channels for rendering modes 0, 1, 2, 4, 5, and 6. I65-263 also admits a bounded /BM array of distinct recognized names on the exact mode-0 profile; its shared-Web journey compares two rewrites with an empty-page baseline. Unknown names, duplicate names, non-name entries, and empty or overlong arrays remain unsupported. Verification remains deferred. Each direct-stream journey compares two rewrites with an empty-page baseline. A /BM /Multiply refusal control confirms that non-Normal blending remains outside the profile. Other graphics-state entries remain unsupported. Verification is deferred.

I65-148 extends the exact default-off optional-content Form profile to allow /Resources to be absent or an empty direct dictionary. Non-empty and indirect Form resource dictionaries remain unsupported. The shared-Web success journey compares two rewrites with an empty-page baseline; a non-empty-resource control refuses before output commit. The existing Form, page, OCG, ownership, budget and candidate-audit requirements remain unchanged. Verification is deferred.


I65-149 extends the exact default-off optional-content Form profile to allow an absent /Matrix or the direct identity array [1 0 0 1 0 0]. Non-identity, malformed and indirect matrices remain unsupported. The shared-Web success journey compares two rewrites with an empty-page baseline; a non-identity control refuses before output commit. The existing Form, page, OCG, resources, content-array, ownership, budget and candidate-audit requirements remain unchanged. Verification is deferred.


I65-150 extends the exact default-off optional-content Form profile to allow absent /FormType or direct integer value 1. Non-standard, malformed and indirect values remain unsupported. The shared-Web success journey compares two rewrites with an empty-page baseline; a /FormType 2 control refuses before output commit. The existing Form, matrix, resources, page, OCG, content-array, ownership, budget and candidate-audit requirements remain unchanged. Verification is deferred.


I65-151 extends identity Form Matrix admission to decimal PDF number spellings when all six parsed values exactly equal [1 0 0 1 0 0]. No rounding or epsilon tolerance is applied. A decimal-identity shared-Web journey compares two rewrites with an empty-page baseline; the existing non-identity control remains the refusal case. Verification is deferred.


I65-152 extends the fixed Form BBox to integer or decimal PDF number spellings only when all four parsed values exactly equal [0 0 10 10]. No rounding or epsilon tolerance is applied. The shared-Web decimal-bounds journey compares two rewrites with an empty-page baseline; changed bounds refuse before output commit. Verification is deferred.


I65-153 admits an optional direct PDF-name /Name entry on the exact hidden Form. Its value is withheld from sample output and the Form is retired through the candidate audit. Non-name and indirect values remain unsupported; the refusal journey confirms no output commit. Verification is deferred.


I65-154 extends only the exact one-OCG hidden Form profile to accept a default View configuration whose sole key is /BaseState /OFF. The existing explicit /BaseState /ON /OFF [OCG] representation remains supported. The sample compares two rewrites with an empty-page baseline, while the existing default-on refusal remains. Other hidden-content profiles are unchanged. I65-168 adds the four corresponding default-hidden View configurations to the exact Image XObject profile. I65-169 admits indirect one-item `/OFF` arrays in the omitted-`/BaseState` and explicit-empty-`/ON` forms for both hidden XObject types; multi-entry arrays remain refused. Verification is deferred.


I65-155 extends the Form-only /BaseState /OFF configuration to allow optional direct empty /ON [] and /OFF [] arrays. Non-empty, indirect and malformed arrays remain unsupported. The shared-Web journey compares two rewrites with an empty-page baseline; the existing default-on refusal remains. Verification is deferred.


I65-156 extends only the hidden Form profile to allow a default View dictionary containing the sole OCG in direct /OFF with /BaseState omitted. The PDF default is ON. Existing explicit BaseState and all-off forms remain; other HiddenContent profiles are unchanged. The shared journey compares two rewrites with an empty-page baseline. Verification is deferred.


I65-157 extends the explicit default-ON Form configuration to allow one direct empty /ON [] array while the sole group remains in /OFF. The shared journey compares two rewrites with an empty-page baseline; the existing visible/default-on refusal remains. Other configuration entries and other HiddenContent profiles remain unchanged. Verification is deferred.


I65-158 allows the exact hidden Form to reference an empty non-stream /Resources dictionary; non-empty and malformed targets remain refused. I65-159 admits one exact single-group /AnyOn OCMD as Form /OC, and I65-160 admits /P omitted with /VE as a direct reference to that sole OCG; the bounded default-View evaluator must prove the actual membership invisible. Other expressions and policies remain refused.


I65-161 admits one exact 1-by-1, 8-bit DeviceGray Image XObject invoked by `q /Im Do Q` and directly assigned to the sole default-off View OCG. Sanitization replaces page content with an empty array, removes the XObject binding, and the final candidate audit proves both source identities unreachable. The report counts this image removal separately from Form XObjects. The shared Web journey performs two rewrites and compares reopened page facts with an empty-page baseline; a default-on control refuses before commit. Other image page/content profiles and optional-content XObjects remain unsupported. Verification is deferred.


I65-162 broadens the I65-161 Image XObject profile across image dimensions, color spaces and filters while preserving the exact page invocation, sole resource owner and direct default-off OCG requirement. The sanitizer does not decode the image payload. A filtered 2-by-2 DeviceRGB Web journey compares two rewrites with an empty-page baseline; the separate image-removal count and unreachable-identity audit remain required. Verification is deferred.

I65-163 also admits an Image `/OC` reference to one exact three-entry OCMD with `/OCGs [sole-OCG]` and either `/P /AnyOn` or `/VE` directly referencing that OCG. The bounded default-View evaluator must prove the actual membership invisible. The shared Web sample demonstrates both forms and refuses `/P /AnyOff` and nested `/VE [/Not OCG]` without output commit. Other policies, expressions, additional groups, dictionary entries, or visible memberships remain unsupported. Verification is deferred.

I65-164 also admits the exact two-entry Image OCMD containing only `/Type /OCMD` and `/OCGs [sole OCG]`; omitted `/P` uses the standard default `/AnyOn`. The actual membership still must evaluate invisible under the bounded default-View evaluator. The Web journey compares two rewrites with an empty-page baseline, and an extra-entry control refuses without output commit. I65-165 extends the same two-entry, implicit-`/AnyOn` profile to hidden Form XObjects. Forms and Images use the bounded default-View evaluator, while extra OCMD entries remain refused. I65-166 also admits the singleton `/OCGs` as a direct OCG reference on both XObject types; I65-167 admits an indirect reference to an exact one-item array on both. I65-168 admits the four exact default-hidden View configurations on Images that are already supported for Forms. I65-169 admits indirect one-item `/OFF` arrays in two default-ON forms for both XObject types; multi-entry arrays remain unsupported. Multi-group memberships remain unsupported. Verification is deferred.

I65-212 adds `choice-list-field-and-widget-xmp-removal` for one exact root
terminal `/FT /Ch` List field with `/Ff 0`, two ordered options, one selected
value, one separate Widget, and a normal Form appearance. Distinct typed XML
`/Metadata` streams on the field and Widget are removed and audited unreachable.
Two XMP-bearing rewrites report one form-field and one annotation owner each; the
paired source contains neither owner and reports zero. List, Widget and page facts
are preserved without exposing choice strings or XML/PDF bytes. Widget-only List,
multi-select, radio, editable Combo and extra-owner profiles remain unsupported.
Verification is deferred.

I65-213 adds `multiselect-list-field-and-widget-xmp-removal` for one exact root
terminal `/FT /Ch` MultiSelect List field with `/Ff 2097152`, two ordered options,
both options selected in the matching order and indices `[0 1]`, one separate Widget,
and one normal Form appearance. Distinct field and Widget typed XML `/Metadata`
streams are removed and audited unreachable. Two XMP-bearing rewrites report one
form-field and one annotation owner each; the paired source has neither owner and
reports zero. Selected strings remain private; option/value/index order, Widget
appearance/geometry and page facts are preserved. Widget-only and other choice-field
profiles remain unsupported. Verification is deferred.

I65-214 adds `radio-field-and-widget-xmp-removal` for one exact root Radio field
with two ordered Widgets, selected `/ChoiceA`, and distinct state appearance maps.
The field and only its first Widget own distinct typed XML `/Metadata` streams; the
second Widget has no metadata. Two rewrites report one form-field and one annotation
owner each, while the paired baseline has neither and reports zero. Radio value/state,
Widget order, state maps, appearance bindings and page facts are preserved without
exposing values or state names. Widget-only and second-Widget metadata remain
unsupported. Verification is deferred.

I65-215 adds `checkbox-field-and-widget-xmp-removal` for one exact root Checkbox
field and its single Widget, removing both distinct typed XML owners while preserving
value-safe field, Widget, appearance and page facts. Two rewrites are compared with a
baseline that has neither owner. Verification is deferred.

I65-216 adds `pushbutton-field-and-widget-xmp-removal` for one exact root terminal
Pushbutton field and its single page-owned Widget. Distinct field and Widget typed XML
owners are removed together; two rewrites are compared with a baseline containing
neither owner. Value-safe Pushbutton, Widget, appearance and page facts are preserved.
Verification is deferred.

I65-217 adds `checkbox-field-and-widget-checked-xmp-removal` as a distinct checked
profile beside I65-215: the field value and Widget state are `/Yes`, and the exact
normal appearance map still contains `/Off` and `/Yes`. Both distinct typed XML owners
are removed, with two rewrites compared to an owner-free baseline. Checked state,
appearance bindings and page facts are preserved. Verification is deferred.

I65-238 adds `crosspage-two-child-nonterminal-first-child-field-xmp-removal`
for the exact two-page nonterminal Text hierarchy. Only the first terminal child
field owns a distinct typed XML `/Metadata` stream; the root, second child, and
both Widgets are metadata-free. Two rewrites and an owner-free baseline preserve
the hierarchy, child values, Widget/page associations, geometry, page order, and
MediaBoxes. The final audit reports one form-field and zero annotation owners.
Names, values, and payload bytes remain withheld, transient outputs are wiped,
ordinary open never receives the XMP-bearing input, and downloads are disabled.
The cross-page second-child and multi-child-owner combinations remain unsupported.

I65-240 adds `crosspage-two-child-nonterminal-both-child-fields-xmp-removal`
for two distinct typed XML `/Metadata` owners, one on each ordered terminal child
in that same exact cross-page hierarchy. The root and Widgets remain
metadata-free. Two rewrites and an owner-free baseline preserve both child values
and Widget/page facts; the final audit reports two form-field and zero annotation
owners. Names, values, and payload bytes are withheld, outputs are wiped, and
downloads are disabled. Verification remains deferred.

I65-239 adds `crosspage-two-child-nonterminal-second-child-field-xmp-removal`
for the same exact two-page profile, with one distinct typed XML `/Metadata`
owner on only the second terminal child. Root, first child, and both Widgets
remain metadata-free. Two rewrites and an owner-free baseline preserve the same
hierarchy, child values, Widget/page associations, geometry, page order, and
MediaBoxes; the final audit reports one form-field and zero annotation owners.
The report withholds names, values, and payload bytes, wipes transient outputs,
and disables downloads. Multiple child-field owners remain unsupported.

I65-241 adds `crosspage-two-child-nonterminal-first-child-field-and-widget-xmp-removal`:
the first terminal child and its page-owned Widget hold distinct typed XML
`/Metadata` owners, while the root, second child, and second Widget remain
metadata-free. Two rewrites and an owner-free baseline preserve hierarchy,
values, Widget/page associations, geometry, page order, and MediaBoxes. The final
audit reports one form-field and one annotation owner; names, values, and bytes
are withheld, transient outputs are wiped, and PDF downloads are disabled.

I65-242 adds `crosspage-two-child-nonterminal-second-child-field-and-widget-xmp-removal`:
the second terminal child and its page-owned Widget hold distinct typed XML
`/Metadata` owners, while the root, first child, and first Widget remain
metadata-free. Two rewrites and an owner-free baseline preserve hierarchy,
values, Widget/page associations, geometry, page order, and MediaBoxes. The final
audit reports one form-field and one annotation owner; payloads are withheld,
outputs are wiped, and PDF downloads are disabled.

I65-244 adds `crosspage-two-child-nonterminal-second-child-field-and-first-widget-xmp-removal`:
the second terminal child and first-page Widget hold distinct typed XML
`/Metadata` owners, while the root, first child, and second-page Widget remain
metadata-free. Two rewrites and an owner-free baseline preserve hierarchy,
values, Widget/page associations, geometry, page order, and MediaBoxes. The final
audit reports one form-field and one annotation owner; payloads are withheld,
outputs are wiped, and PDF downloads are disabled.

I65-243 adds `crosspage-two-child-nonterminal-first-child-field-and-second-widget-xmp-removal`:
the first terminal child and the second-page Widget hold distinct typed XML
`/Metadata` owners, while the root, second child, and first-page Widget remain
metadata-free. Two rewrites and an owner-free baseline preserve hierarchy,
values, Widget/page associations, geometry, page order, and MediaBoxes. The final
audit reports one form-field and one annotation owner; payloads are withheld,
outputs are wiped, and PDF downloads are disabled.

I65-245 adds `crosspage-two-child-nonterminal-first-child-field-and-both-widgets-xmp-removal`: the first terminal child and both page-owned Widgets hold distinct typed XML `/Metadata` owners; the root and second child remain metadata-free. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The final audit reports one form-field and two annotation owners; payloads are withheld, outputs are wiped and PDF downloads are disabled.
I65-246 adds `crosspage-two-child-nonterminal-second-child-field-and-both-widgets-xmp-removal`: the second terminal child and both page-owned Widgets hold distinct typed XML `/Metadata` owners; the root and first child remain metadata-free. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The final audit reports one form-field and two annotation owners; payloads are withheld, outputs are wiped and PDF downloads are disabled.
I65-247 adds `crosspage-two-child-nonterminal-both-child-fields-and-first-widget-xmp-removal`: both terminal child fields and the first-page Widget hold distinct typed XML `/Metadata` owners; the root and second Widget remain metadata-free. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The final audit reports two form-field and one annotation owners; payloads are withheld, outputs are wiped and PDF downloads are disabled.
I65-248 adds `crosspage-two-child-nonterminal-both-child-fields-and-second-widget-xmp-removal`: both terminal child fields and the second-page Widget hold distinct typed XML `/Metadata` owners; the root and first Widget remain metadata-free. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The final audit reports two form-field and one annotation owners; payloads are withheld, outputs are wiped and PDF downloads are disabled.

I65-249 adds `crosspage-two-child-nonterminal-both-child-fields-and-both-widgets-xmp-removal`: both terminal children and both page-owned Widgets have distinct typed XML `/Metadata` owners; the root remains metadata-free. Two rewrites and an owner-free baseline preserve the field hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field and two annotation owners and proves all four streams unreachable. Payloads and PDF bytes are withheld, outputs are wiped, and downloads are disabled. Verification remains deferred.

I65-250 adds `crosspage-two-child-nonterminal-root-and-first-child-field-xmp-removal`: the root and first terminal child own distinct typed XML `/Metadata` streams; the second child and both Widgets have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and zero annotation owners and proves both streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-251 adds `crosspage-two-child-nonterminal-root-and-second-child-field-xmp-removal`: the root and second terminal child own distinct typed XML `/Metadata` streams; the first child and both Widgets have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and zero annotation owners and proves both streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-252 adds `crosspage-two-child-nonterminal-root-and-both-child-fields-xmp-removal`: the root and both terminal children own distinct typed XML `/Metadata` streams, while both Widgets have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports three field owners and zero annotation owners and proves all three streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-253 adds `crosspage-two-child-nonterminal-root-first-child-first-widget-xmp-removal`: the root, first terminal child and first Widget own distinct typed XML `/Metadata` streams; the second child and second Widget have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and one annotation owner and proves all three streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-254 adds `crosspage-two-child-nonterminal-root-first-child-second-widget-xmp-removal`: the root, first terminal child and second Widget own distinct typed XML `/Metadata` streams; the second child and first Widget have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and one annotation owner and proves all three streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-255 adds `crosspage-two-child-nonterminal-root-first-child-both-widgets-xmp-removal`: the root, first terminal child and both Widgets own distinct typed XML `/Metadata` streams; the second child has no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and two annotation owners and proves all four streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-256 adds `crosspage-two-child-nonterminal-root-second-child-first-widget-xmp-removal`: the root, second terminal child and first Widget own distinct typed XML `/Metadata` streams; the first child and second Widget have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and one annotation owner and proves all three streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-257 adds `crosspage-two-child-nonterminal-root-second-child-second-widget-xmp-removal`: the root, second terminal child and second Widget own distinct typed XML `/Metadata` streams; the first child and first Widget have no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and one annotation owner and proves all three streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.
I65-258 adds crosspage-two-child-nonterminal-root-second-child-both-widgets-xmp-removal: the root, second terminal child and both Widgets own distinct typed XML /Metadata streams; the first child has no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports two field owners and two annotation owners and proves all four streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.
I65-259 adds `crosspage-two-child-nonterminal-root-both-child-fields-first-widget-xmp-removal`: the root, both terminal child fields and first Widget own distinct typed XML `/Metadata` streams; the second Widget has no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports three field owners and one annotation owner and proves all four streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.
I65-260 adds `crosspage-two-child-nonterminal-root-both-child-fields-second-widget-xmp-removal`: the root, both terminal child fields and second Widget own distinct typed XML `/Metadata` streams; the first Widget has no metadata owner. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports three field owners and one annotation owner and proves all four streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.
I65-261 adds `crosspage-two-child-nonterminal-root-both-child-fields-both-widgets-xmp-removal`: the root, both terminal child fields and both Widgets own distinct typed XML `/Metadata` streams. Two rewrites and an owner-free baseline preserve hierarchy, values, Widget/page associations, geometry, page order and MediaBoxes. The candidate audit reports three field owners and two annotation owners and proves all five streams unreachable. Values and payloads are withheld, outputs are wiped, downloads are disabled, and verification remains deferred.

I65-264 admits one exact one-pixel DeviceRGB Image XObject with a distinct unfiltered one-pixel DeviceGray /SMask containing the zero sample. It removes the exact page invocation and candidate-audits the content, image, and mask identities unreachable. The shared Web journey performs two rewrites plus an empty-page baseline and compares only fixed page facts; image samples and PDF bytes remain withheld. A nonzero mask sample refuses before output commit. I65-265 also admits the exact direct 8-bit `/Decode [1 0]` form with an `FF` sample, which maps to zero opacity; the paired `00` sample remains unsupported. I65-266 admits matching multi-pixel image/mask dimensions within existing image limits and scans every raw mask sample under the work and decoded-byte budgets; default decoding requires all `00`, while exact `/Decode [1 0]` requires all `FF`. I65-267 supports direct 8-bit DeviceGray, DeviceRGB and DeviceCMYK primary images, deriving raw sample lengths from their component count and retaining the same transparent-mask forms and resource limits. I65-268 supports 1-, 2-, 4-, 8-, and 16-bit unfiltered DeviceGray soft masks with row-aligned sample packing; it ignores unused trailing bits, requires all zero samples for default Decode or all one samples for the exact inverted Decode, and applies the same image, decoded-byte and work limits. I65-269 also supports 1-, 2-, 4-, and 16-bit primary DeviceGray/RGB/CMYK samples with byte-aligned rows and exact computed lengths, combining primary and mask bytes under the encoded-byte limit without inspecting primary values. Other soft-mask image shapes remain unsupported. Verification is deferred.

I65-270 admits an exact unfiltered DeviceGray soft mask with direct /Decode [0 0] at any standard 1-, 2-, 4-, 8-, or 16-bit depth. The shared sample demonstrates 8- and 16-bit masks. Every sample maps to zero opacity, so the implementation does not read or copy primary or mask samples, while retaining matching dimensions, exact row lengths and combined encoded-byte bounds. Default Decode and exact [1 0] forms continue scanning sample values. Other Decode arrays remain unsupported; verification is deferred. I65-271 admits integer and real-number tokens whose parsed values are exactly zero, including `[0.0 0]` and `[0.0 0.0]`; it preserves the exact integer `[1 0]` scan and refuses nonzero real mappings such as `[0 0.0001]`. Shared Web journeys use nonzero mask bytes, withhold sample/PDF bytes, and keep downloads disabled. Verification remains deferred. I65-272 admits one FlateDecode DeviceGray soft-mask filter without decode parameters or chains. It validates exact row-aligned decoded length with bounded streaming, enforces the image decoded-byte limit and checks default/inverted samples in place; exact-zero Decode consumes the complete decoded stream without inspecting values. The primary image encoded bytes plus compressed-mask bytes remain under the encoded-byte limit, and downloads are disabled.\n
I65-273 admits one direct FlateDecode primary-image stream with no decode parameters or chains. It bounds computed decoded sample bytes and combined actual primary/mask encoded bytes but leaves the primary payload unread because accepted masks prove zero opacity. The Web journeys cover primary-only and combined primary/mask compression. I65-274 also accepts a direct one-entry DecodeParms dictionary with integer Predictor 1, while the Predictor 2 control remains refused. I65-275 removes exact full-range color-key images without reading primary samples. I65-276 additionally scans unfiltered 1/2/4/8/16-bit DeviceGray/RGB/CMYK raw samples in place for direct valid partial ranges and removes the image only when every component sample falls inside its interval. I65-277 streams that same comparison for one direct FlateDecode filter with absent parameters or exact Predictor 1, requires the exact decoded length and EOF, and avoids payload materialization. Row padding is ignored; sample work and decoded bytes are bounded. I65-278 adds one ASCIIHexDecode primary-image profile for matched partial color-key ranges, with exact decoded length and terminator validation under the same streaming budgets; a DecodeParms form refuses. I65-279 adds the same matched-range profile for one ASCII85Decode filter with exact end-marker validation and no DecodeParms. I65-280 adds one RunLengthDecode primary-image filter, requires exact decoded length and its end marker, and refuses DecodeParms. I65-281 adds one LZWDecode filter with omitted DecodeParms and standard default EarlyChange, requiring exact decoded length and LZW end-of-data. I65-282 also admits the exact one-entry `/DecodeParms << /EarlyChange 0 >>` form; I65-283 admits `/EarlyChange 1` explicitly. I65-284 adds shared-Web 4×2 DeviceGray and DeviceCMYK journeys for unfiltered matched partial color-key ranges, alongside DeviceRGB. I65-285 admits one direct `/Filter [/ASCIIHexDecode]` array for a matched partial color-key image, retaining streaming sample checks, exact decoded length, terminator and EOF validation under existing limits; multi-filter arrays remain unsupported. I65-286 adds the equivalent one-entry arrays for FlateDecode, ASCII85Decode, RunLengthDecode and LZWDecode with DecodeParms absent; streaming length and end checks remain bounded, while parameterized filter arrays remain unsupported; full-range color-key filter arrays use the existing no-sample-read behavior. I65-287 retains singleton DecodeParms arrays paired with singleton Filter arrays as a bounded compatibility spelling for Flate Predictor 1 and LZW EarlyChange 0/1; mismatched lengths and unsupported values refuse. I65-288 accepts the canonical direct DecodeParms dictionary paired with those singleton Filter arrays and the same exact parameters, with three partial-range journeys and Predictor 2/EarlyChange 2 refusal controls. I65-289 also accepts only the exact direct `/DecodeParms << /Predictor 1 >>` dictionary on a direct-name FlateDecode DeviceGray soft mask. I65-290 additionally admits direct singleton `/Filter [/FlateDecode]` only when DecodeParms is absent; sync and async paths preserve row-aligned exact-length streaming, end checks, in-place sample validation, limits and candidate audit without materializing decoded samples. A valid two-Flate chain and parameterized filter arrays refuse. I65-291 also admits the singleton array with the exact direct one-key integer Predictor 1 dictionary, while Predictor 2 remains refused. I65-292 admits direct ASCIIHexDecode DeviceGray soft masks with DecodeParms absent, validating exact decoded length, terminator and EOF under existing limits while constant-zero Decode avoids sample inspection. Parameterized masks, arrays, chains and other filters remain refused. I65-293 admits the matching direct ASCII85Decode profile with DecodeParms absent, requiring exact decoded length, `~>` termination and EOF under the same limits; constant-zero Decode validates the encoded stream without inspecting sample values. Parameterized masks, arrays, chains and other filters remain refused. I65-294 adds direct RunLengthDecode with DecodeParms absent, validating exact row-aligned output, the EOD marker and source EOF under existing bounds; constant-zero Decode validates without inspecting values. Parameterized masks, arrays, chains and other filters remain refused. I65-295 adds direct LZWDecode with DecodeParms absent and default EarlyChange 1, validating exact row-aligned output, LZW EOD and source EOF; explicit EarlyChange, arrays, chains and other filters remain refused. I65-296 admits one-entry Filter arrays for ASCIIHexDecode, ASCII85Decode, RunLengthDecode and LZWDecode with DecodeParms absent; exact decoded lengths, end markers and EOF remain required, and multi-item arrays refuse. I65-297 additionally admits the exact direct EarlyChange 0 or 1 dictionary for direct-name and singleton-array LZW masks; I65-298 admits the same values in a one-slot DecodeParms array across both LZW Filter spellings. I65-299 admits exact one-slot Predictor 1 DecodeParms arrays for direct-name and singleton-array Flate soft masks, refusing multi-slot arrays and all other shapes. Four journeys cover both Filter spellings with ordinary zero samples and constant-zero Decode. I65-300 accepts direct Matte arrays with one finite [0,1] value per DeviceGray, RGB, or CMYK parent component, with matching dimensions; Gray, RGB and CMYK positives and a component-count mismatch refusal are shown. Other filtered partial ranges remain unsupported, and the visible partial-range control commits no output. Verification remains deferred.


### I65-301: zero-alpha vector path removal

The bounded HiddenContent profile admits one direct unfiltered page-content stream containing only one closed q … Q scope and exactly one fill (ca 0), stroke (CA 0), or combined fill/stroke path (both zero) program. The one-page fixed MediaBox, direct ExtGState resource binding, and direct ExtGState dictionary must match the Architect contract exactly. Nonzero relevant alpha, additional page-content owners, filters, clipping, optional content, soft masks, blend modes, overprint, or other graphics-state entries refuse. The rewrite removes the full content stream and ExtGState resource binding; the separate RemovedHiddenPageVectorContentOccurrences count is one only after the final candidate audit proves both source objects unreachable and confirms the rewritten page has no content. Hidden-text counts remain unchanged. Three shared Web journeys cover the paint modes, with controls for nonzero relevant alpha and a visible companion content stream. The sample exposes only page facts and counts, withholds content bytes and geometry, and disables downloads. PDF-054 remains active. Verification is deferred.


### I65-303: fixed off-page vector removal

The HiddenContent profile admits one direct, unfiltered content stream containing exactly q 300 300 20 20 re f Q on a page with explicit MediaBox [0 0 200 100], default CropBox, one exact root Pages node, and a direct empty Resources dictionary. The rectangle lies wholly outside the page. The rewrite removes the full stream; RemovedOffPageVectorContentOccurrences is one only after candidate auditing proves the source stream unreachable and the rewritten page has no content or resources. A rectangle moved inside the page and an additional visible content stream are refused. The shared journey performs two rewrites and an empty-page baseline, exposing only page facts and the audited count while withholding source geometry/bytes and disabling PDF downloads. Off-page text and zero-alpha vector counts are unchanged. Other path geometry remains unsupported. Verification is deferred.


### I65-304: off-page vector Contents arrays

The fixed I65-303 profile also accepts a direct one-reference array, direct two-reference arrays in either order, and indirect two-reference arrays in either order. The optional companion must be a distinct direct zero-byte stream with only /Length 0; repeated targets, extra entries and non-empty companions are refused. The rewrite removes the target, companion and indirect array wrapper. Candidate auditing proves all those identities unreachable and the output page has no content or resources before the existing one-program count is reported. Five Web journeys cover the array shapes with two independent rewrites and an empty-page baseline; controls refuse a non-empty companion and a repeated target. Source bytes and geometry remain withheld; downloads are disabled. Other I65-303 conditions and unsupported forms remain unchanged. Verification is deferred.


### I65-305: translated off-page vector path

The fixed I65-303/304 profile also admits exactly q 1 0 0 1 300 300 cm 0 0 20 20 re f Q. Its identity linear transform and fixed translation paint the same [300 300 320 320] rectangle as the original program. Existing direct/indirect Contents arrays and the optional zero-byte companion remain supported and audited. A translation placing the rectangle inside the page and a non-identity linear transform are refused. The shared Web journey performs two rewrites and an empty-page baseline, exposing only page facts and the audited one-program count; source geometry and bytes are withheld and downloads disabled. Verification is deferred.


### I65-306: fixed off-page polygon

The fixed I65-303–305 profile also admits exactly q 300 300 m 320 300 l 320 320 l 300 320 l h f Q, a closed four-vertex polygon bounded by [300 300 320 320]. The existing direct/indirect Contents arrays, optional zero-byte companion, final audit and separate one-program count are unchanged. An inside-page polygon and a nonmatching crossing-hull curve are refused. The Web journey performs two rewrites and an empty-page baseline, reports only page facts and the audited count, withholds path data and disables downloads. Verification is deferred.


### I65-307: fixed off-page cubic paths

The fixed I65-303–306 profile also admits exactly three closed cubic programs, using c,  or y, whose path points and full Bézier control hull are outside the page. Existing Contents arrays, optional zero-byte companions, final audit and one-program report count are unchanged. The shared Web journeys each perform two rewrites and an empty-page baseline; an exact in-page curve and a crossing-hull curve are refused. Path data remains withheld and downloads are disabled. Verification is deferred.

### I65-308: Base 14 hidden-text fonts

The fixed invisible mode-3, mode-7, default-off optional-content and exact zero-alpha page-text profiles accept a direct non-stream Type 1 font dictionary containing only `/Type /Font`, `/Subtype /Type1`, and one of the 14 standard BaseFont names. No custom encoding, metrics, descriptor or embedded font program is admitted. Visible off-page text remains Helvetica-only because its bounds depend on font metrics. The exact sanitizer profile is recognized before generic font import; admitted removed text skips font import and writes empty page resources and contents. Candidate auditing proves the font, target stream and optional companions/indirect Contents container unreachable. The shared Web demo has one mode-3 journey per Base 14 name, each with two rewrites and an empty-page baseline, plus non-Base14 and non-Helvetica-visible-text refusal controls. Reports expose only the audited removal count and value-safe page facts. No text/PDF bytes or downloads are provided. Verification is deferred.

### I65-309: Identity-H Type0 hidden-text fonts

For the same exact recognized invisible page-text profiles, sanitization accepts one minimal Type0 font using `/Encoding /Identity-H`, one indirect CIDFontType0 or CIDFontType2 descendant, and direct `/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >>`. It admits no extra entries, descriptors, programs, ToUnicode data, widths, additional descendants, or non-Identity-H encodings. The Type0 font and descendant identities join the final candidate audit with the content closure; rewritten page resources and contents must be empty. The shared Web journeys `hidden-type0-cidfonttype0-removal` and `hidden-type0-cidfonttype2-removal` each run two rewrites and an empty-page baseline. Identity-V, extra descendant entries, and visible off-page Type0 text refuse before commit. General Type0 rendering and font fallback remain unsupported. Verification is deferred.

### I65-360: one-level Choice hierarchy in mixed-form sanitization

The mixed unwidgeted Text/Choice/Checkbox profile admits one exact Choice parent
with `/FT /Ch`, a direct string `/T`, and exactly one `/Kids` reference. Its
reciprocal terminal child has a direct string `/T`, inherits `/FT`, and must meet
the existing exact Choice profile. The hierarchy remains one Choice root for
report counting. Parent, child, flat sibling fields, and associated rich-value
streams share the existing bounded candidate audit before counts are exposed.
The shared Web positive compares two rewrites with an empty-page baseline;
wrong-parent, Kids-cardinality, extra-parent-key, shared-identity, and malformed
terminal-value controls refuse. Values, options and object identities remain
private. Verification is deferred.
### I65-361: alternate names on a mixed-form Choice hierarchy

The exact I65-360 two-node unwidgeted Choice hierarchy now permits optional direct-string `/TU` and `/TM` independently on the parent and terminal child. It does not inherit these keys; the same key may occur on both nodes. Indirect and non-string values refuse before snapshot extraction, and all four values remain private. The hierarchy stays one Choice root and the existing global candidate audit gates all per-type counts. Two Web positives demonstrate parent `/TU` with child `/TM` and the reverse, each with two rewrites and an empty-page baseline; four invalid-value controls cover both keys on both nodes. Verification remains deferred.
### I65-362: inherited defaults on a Choice hierarchy

The exact mixed-form two-node Choice hierarchy permits optional direct-string parent /DV, /DA and /DS independently only when its terminal child is single-select (/Ff absent or integer zero). The child retains its existing support, while parent values on other terminal profiles and all other parent keys remain unsupported. Validate and charge raw parent string bytes before snapshot extraction; never decode, copy or expose them. Two shared Web positives cover all three parent strings and a parent subset alongside child defaults, with six invalid-parent-value refusal controls. The existing audit gates the one Choice-root count. Verification remains deferred.
### I65-363: current value ownership in a Choice hierarchy

The exact single-select Choice hierarchy now permits exactly one direct-string /V owner: either the parent or terminal child. Parent /V bytes are charged to the existing text budget before snapshot extraction. The terminal retains the existing Choice validator, including /Opt validation; neither the two-root count nor other Choice behavior changes. Both-owner, neither-owner, indirect-parent and non-string-parent inputs refuse before output. Two shared Web positives cover each ownership placement with two rewrites and an empty-page baseline. Values and identities remain private; verification is deferred.

### I65-364: rich value on a Choice hierarchy parent

The same exact single-select Choice hierarchy permits `/RV` on exactly one node. The parent accepts a direct PDF string or an opaque stream with a validated in-file extent, direct or indirect `/Length`, supported filter metadata and no external `/F`; child direct-string and stream forms remain unchanged. Stream bytes are budgeted but never decoded, copied or exposed. Parent and child simultaneous owners refuse. The parent stream identity is associated with its field and joins the global candidate audit before the existing one-root count. Web positives cover direct parent `/RV` and a parent stream, each with two rewrites and an empty-page baseline; dual-owner, malformed, field-alias and over-budget controls refuse. Verification is deferred.


### I65-365: multi-level Choice hierarchy

The exact mixed-form single-select Choice profile admits a linear path of three or more distinct unwidgeted field nodes. Existing form field, depth, work, storage and text limits bound traversal; no ticket-specific chain-depth cap is added. /FT /Ch occurs at the root, every node has a direct /T, and each nonterminal has exactly one reciprocal child link. One direct-string /V and at most one direct-string or bounded opaque /RV may be owned anywhere on the path. The terminal continues through the existing Choice validator, including its option budget. The shared candidate audit retires all nodes and associated streams before reporting one Choice root. The Web sample demonstrates three- and four-node chains with different value-owner positions and refuses broken reciprocity, branching, duplicate owners, shared identities/cycles and over-depth chains. Values, names, option text and identities remain private. Verification is deferred.

### I65-366: branching Choice hierarchy

One mixed-form single-select Choice parent may have two or more distinct direct terminal Choice children. The parent has no `/V`; each terminal child retains its own direct `/V` and exact Choice options. Existing field, depth, work, storage and text limits bound the child collection without a fixed count cap. `/RV` may occur once per root-to-child path; a parent owner is shared across paths and excludes child owners. The global identity audit retires the parent, children and associated streams before the unchanged one-root report count. Two- and three-child Web positives compare two rewrites to an empty-page baseline. Seven refusal controls cover a wrong parent, duplicate child reference, nested child, non-Choice child, parent current value, shared stream identity and an over-budget child collection. Values, options, streams and identities remain private. Verification is deferred.

### I65-367: bounded Checkbox hierarchies

The mixed unwidgeted form profile accepts a linear Checkbox field path with two or more nodes. Only the root has /FT /Btn; each node has a direct /T and reciprocal parent/child links, with exactly one child on nonterminals. The terminal retains direct /V /Off or /Yes and may have direct /DV /Off or /Yes. Direct /TU and /TM strings are independently optional on every node. Existing field, depth, work, storage and text limits bound the traversal; no ticket-specific depth cap is added. Three- and four-node Web journeys compare two rewrites with empty-page baselines. Broken links, branching, unsupported state/default names, shared identities and over-depth paths refuse before output. The global candidate audit covers all path nodes before one Checkbox root is counted. Names and values remain private; verification is deferred.

### I65-368: widgeted Checkbox field

The exact HiddenContent profile removes one terminal /FT /Btn field with direct /T and /V /Off or /Yes, absent or integer-zero /Ff, optional direct-name /DV /Off or /Yes, and optional direct-string /TU and /TM. Its only /Kids entry is one Widget annotation with reciprocal /Parent, exact page /P, full-page /Rect, and /F 2 or 32. The page annotation list contains only this Widget, and Catalog, AcroForm, page tree, resources and content must match the fixed profile. The positive journey compares two rewrites with an empty-page baseline. Wrong Widget parent, invalid state, unsupported flags, extra page annotation, /AP and a field/Widget identity alias refuse. Both source identities pass the candidate audit before one Checkbox-root count; private names and values are never exposed. Verification is deferred.

### I65-369: multiple widgeted Checkbox roots

HiddenContent admits two or more independent terminal Checkbox roots using the exact I65-368 field and Widget shapes. `/Fields` contains distinct field references, and the page `/Annots` contains exactly one distinct Widget per root; reciprocal links form a one-to-one mapping even when annotation order differs. Direct `/T` byte values must be unique. The global candidate audit retires every field and Widget identity before reporting the number of removed Checkbox roots. The shared Web positive compares two rewrites with an equivalent empty-page baseline. Six refusal controls cover duplicate names, shared/orphan Widget ownership, broken reciprocity, extra annotation, invalid state/flags, and appearance/action owners. Names, values and identities stay private. Text, Choice, nested fields, radio buttons and pushbuttons keep their established support boundaries. Verification is deferred.

### I65-370: multiple widgeted Text roots

HiddenContent admits two or more independent terminal Text roots using the exact I65-311 field and Widget shapes. `/Fields` and page `/Annots` contain the complete one-to-one mapping; every root has unique direct `/T` bytes and a direct-string `/V`. The global candidate audit retires all field and Widget identities before reporting the Text-root count. The shared Web positive compares two rewrites with an equivalent empty-page baseline. Six refusal controls cover duplicate root/name, shared/orphan Widget ownership, broken reciprocity, extra annotation, invalid value/flags, and appearance/action owners. Names, values and identities remain private. Visible fields, hierarchies, Choice/Checkbox, radio buttons and pushbuttons retain their I65-311 boundaries; I65-393 later admits bounded terminal Widget sets on approved widgeted Text profiles. Verification is deferred.

### I65-371: multiple widgeted Choice roots

The exact I65-312 HiddenContent profile admits multiple independent terminal
`/FT /Ch` roots, each with a direct `/T`, direct-string `/V`, absent or direct
integer-zero `/Ff`, and one reciprocal page Widget. Raw field-name bytes must
be unique, and `/Fields` and `/Annots` must map one-to-one to the roots and
Widgets. One candidate audit retires all field and Widget identities before
`RemovedHiddenChoiceFieldOccurrences` reports the root count. Choice options,
defaults, indices, arrays, hierarchies, visible fields, appearances, actions
and other owners remain unsupported. The shared Web sample compares two
rewrites with an empty-page baseline and includes six refusal controls. Names,
values, identities and PDF bytes remain private; verification is deferred.

I65-372 permits absent or non-empty direct `/Opt` arrays on the exact single- and multiple-root widgeted single-select Choice profiles. Entries are direct strings or exact two-direct-string export/display pairs and consume existing option-count, text-byte, work and storage budgets before extraction. The shared positive contains two roots and four options, compares two rewrites with an empty-page baseline, and exposes only root/option counts, empty inventories and fixed geometry. Empty, indirect, nested, malformed-pair, wrong-value-type and over-budget options refuse. Defaults, indices, MultiSelect, Combo, hierarchies, visible fields and other owners remain unsupported. Labels and values remain private; verification is deferred.

I65-373 admits a widget-bearing variant of the exact MultiSelect Choice profile to the one-root and multi-root paths. Each field requires direct `/Ff 2097152`, direct `/T`, non-empty string-array `/V`, required direct `/Opt` with string or exact two-string-pair entries, and direct integer-array `/I` matching `/V` with strictly increasing unique in-range indices. Optional direct `/DV` is a non-empty string array whose length is independent of `/V` and `/I`. Existing option, array, field, byte, work and aggregate-storage budgets apply before element traversal and snapshot extraction. The shared Web positive removes two roots with at least two indices each and compares two rewrites to an empty-page baseline; only option/removal counts, inventories and geometry are exposed. Mismatched lengths, duplicate, descending or out-of-range indices, non-MultiSelect flags and malformed defaults refuse. Labels, values, indices and names remain private; verification is deferred.

I65-374 admits exact widgeted editable Combo (`/Ff 393216`) and non-editable Combo (`/Ff 131072`) roots through the existing single- and multi-root Choice paths. Both require direct `/T` and `/V`, non-empty direct `/Opt` strings or exact two-string pairs, optional direct-string `/DV`, and optional in-range direct-integer `/TI`. Only non-editable Combo admits optional scalar direct-integer `/I`. Existing field, option, text-byte, work and aggregate-storage budgets apply before option traversal or snapshot extraction; Widget/page ownership and the joint field/Widget audit remain exact. A shared Web positive combines both modes with two rewrites and an empty-page baseline; six controls refuse unsupported flags, missing options, malformed values/defaults, invalid indices and appearance/action owners. Names, values, defaults and option strings remain private; no-options widgeted Combo, MultiSelect, list-box, visible fields and other owners remain unsupported. Verification is deferred.

I65-375 admits one bounded widgeted Text hierarchy: a root `/FT /Tx` field
with one child terminal, a direct PDF-string terminal `/V`, and one terminal
Widget whose reciprocal parent and page annotation ownership are exact. The
root, terminal and Widget identities are candidate-audited together before the
existing one-root removal count. The fixed one-page profile retains empty
resources, absent page content, and existing reference/field/work/storage
limits. The shared Web positive compares two rewrites with an equivalent
empty-page baseline; six refusals cover parent/Kids topology, extra children,
extra annotations, invalid value/flags and Widget appearance/action owners.
Only safe counts, empty inventories and fixed geometry are exposed. Longer or
branching hierarchies, multiple Widgets, visible fields and other owners remain
unsupported. Verification is deferred.

I65-376 extends the widgeted Text profile to exactly three linear field nodes:
the root supplies direct `/FT /Tx`, the intermediate and terminal contain
reciprocal direct `/Parent` links, and only the terminal carries a direct
PDF-string `/V` and the sole reciprocal page Widget. All three field identities
and the Widget identity are candidate-audited before reporting one removed
root. The sample compares two rewrites with an empty-page baseline; six controls
refuse a four-node chain, branching, broken reciprocity, competing value owners,
extra Widget/annotation, and unsupported keys/flags. I65-375's two-node shape
remains supported. Arbitrary-depth or branching chains, multiple roots, visible
fields and other owners remain outside scope. Only safe counts, empty
inventories and fixed geometry are exposed; verification is deferred.

I65-377 adds one exact two-field widgeted Checkbox hierarchy. The root owns
`/FT /Btn` and direct `/T` but no value; its only child is the terminal field,
which has reciprocal `/Parent`, direct `/T`, `/V /Off` or `/Yes`, optional
`/DV` with the same direct Name values, optional direct-string `/TU` and `/TM`,
and one reciprocal page Widget. The root, terminal and Widget identities are
audited together before one Checkbox removal is reported. The shared Web sample
compares two rewrites with an empty-page baseline; six controls cover broken
reciprocity, malformed Kids, branching/extra fields, extra annotations,
invalid state/default and Widget owners. Longer or branching chains, multiple
roots, visible fields and other owners remain outside scope; values and names
stay private and verification is deferred.

I65-378 supports multiple widgeted Checkbox roots composed only from the exact flat field and one-level hierarchy profiles. Its shared Web positive mixes both and deliberately reorders page annotations; one global audit covers all field and Widget identities before reporting roots. Deeper hierarchies, other field types, and additional owners remain unsupported.
I65-379 composes multiple widgeted Text roots from the exact flat, two-node, and three-node profiles. Its shared Web positive mixes all three and reorders page annotations; one global candidate audit covers every field node and Widget before reporting three removed roots. Six controls refuse duplicate names, broken reciprocity, misplaced/duplicate values, unsupported depth/branching, shared Widgets, and extra annotations/invalid flags. Other depths, branching and unlisted owners remain unsupported; terminal Widget counts are bounded only by MaxFormWidgets under I65-393. Names and values stay private.

I65-380 admits one or more hidden widgeted editable Combo roots with exact `/Ff 393216`, direct `/V`, optional direct-string `/DV` and an absent `/Opt` key. The shared Web sample demonstrates a standalone root and composition beside an option-bearing Combo, each with two rewrites and an empty-page baseline. Explicit empty `/Opt`, wrong flags, `/TI`, `/I`, indirect `/DV` and Widget appearance owners refuse before output. Names, values and defaults remain private; verification is deferred.

I65-381 extends only the exact two-field widgeted Text hierarchy: the terminal may carry an optional direct-string `/DV`, and the root remains default-free. The shared Web journey compares two rewrites with an empty-page baseline. Root defaults, indirect/non-string terminal defaults and other owners refuse before output. Values and identities remain private; verification is deferred.

I65-382 extends only the exact three-field widgeted Text profile with optional direct-string `/DV` on the terminal. Root and intermediate defaults, indirect or non-string terminal defaults, other hierarchy depths and unsupported owners remain refused. The joint field/Widget audit gates the unchanged one-root count; values remain private and verification is deferred.

I65-383 permits optional direct-string `/DV` only on the exact flat widgeted Text field. The default can differ from `/V`; indirect or non-string defaults and other field shapes or owners refuse. The field/Widget audit gates the count, values stay private, and verification is deferred.

I65-384 composes that behavior across the exact I65-379 mixed flat, two-node and three-node widgeted Text roots. Defaults may appear only on each flat root or hierarchy terminal, are independent direct strings, and are budgeted before snapshot extraction. The positive uses reordered annotations, two rewrites and an empty-page baseline; nonterminal, indirect, non-string and over-budget defaults refuse. One joint field/Widget audit gates all root counts; contents remain private and verification is deferred.

I65-385 permits optional direct-string `/TU` and `/TM` independently on any field node in the exact flat, two-node, three-node and multiple-root widgeted Text profiles. Their bytes are charged before snapshot extraction. The mixed positive places them across root, intermediate and terminal nodes; indirect and non-string controls refuse before output. Names, values and identities remain private under the existing joint audit; verification is deferred.

I65-386 also permits optional direct-string `/DA` and `/DS` and direct integer `/Q` in `[0, 2]` independently on any field node in those exact widgeted Text profiles. Raw types and range are checked and string bytes charged before snapshots. Appearance operators, fonts, styles and alignment are not interpreted or exposed. The mixed positive distributes formatting metadata across flat, two-node and three-node roots; indirect/non-string formatting values and invalid `/Q` refuse. The joint field/Widget audit remains the count gate; verification is deferred.
I65-387 permits one optional direct-string `/RV` on any node of each exact widgeted Text root path, including flat roots and hierarchy intermediates. Rich markup is neither parsed nor exposed, and bytes are charged before snapshot extraction. A second owner on the same path, indirect/non-string values and streams refuse; the existing joint field/Widget audit gates counts. Verification is deferred.

I65-388 also permits one indirect in-file stream `/RV` per exact widgeted Text root path. Bounded extent and filter metadata are checked without decoding; external-file streams, aliases, malformed extents and over-budget streams refuse. The stream identity remains paired with its field through snapshots and joins the field/Widget retirement audit before counts are reported. Rich content stays private, and verification is deferred.

I65-389 permits optional direct integer `/Ff` from 0 through 4294967295 independently on each node in the approved widgeted Text profiles. The bitset remains opaque and private; negative, over-range, indirect and non-integer values refuse before snapshots. The joint field/Widget audit still gates removal counts, and verification is deferred.


I65-390 allows optional direct integer /MaxLen only on a terminal field node in the approved widgeted Text profiles, from 1 through Int32.MaxValue. It is erased with its field, never exposed or cross-validated, and unsupported values/placement refuse before output. Verification is deferred.


I65-391 admits exactly two distinct Widget annotations on the terminal of the existing two-field widgeted Text profile. Each identity must appear exactly once in both /Kids and page /Annots, and both must retire with the field before its root count is reported. Reordered /Annots is supported; duplicate, missing and repeated entries refuse. Values and metadata remain private; verification is deferred.
I65-392 composes terminal Widgets across the approved flat, two-field, three-field and multiple-root widgeted Text profiles. I65-393 permits any positive count on a terminal, bounded only by the existing `MaxFormWidgets` resource limit; Widgets may belong to different pages. Each Widget must occur exactly once in terminal `/Kids` and its owning page `/Annots`, with matching `/Parent` and `/P`; order is independent. The shared mixed positive places three Widgets on one terminal across two pages alongside single-Widget roots, compares two rewrites with an equivalent two-page empty baseline, and refuses duplicate references, missing/repeated annotation ownership and configured-budget exhaustion. A global audit retires every field, Widget and associated rich-value stream identity before per-root counts. Output exposes safe counts and geometry only; verification is deferred.
I65-394 supports non-branching widgeted Text chains at any depth within configured `MaxFormDepth` and existing field, work and storage limits. Multiple roots may mix depths; earlier per-node and terminal-value constraints remain. Widgets belong only to terminals and may have any positive count within `MaxFormWidgets`. The shared positive combines a flat root with a four-field chain and three terminal Widgets across two pages, runs two rewrites and compares against a same-shape empty baseline. Branching, nonterminal Widgets and a lowered depth budget refuse. Names and values are private; the joint field/Widget/stream audit gates counts and verification is deferred.

I65-395 extends widgeted Text sanitization to rooted branching trees within existing depth, field, Widget, work and storage limits. Internal fields own field children only; every terminal leaf requires an effective direct-string `/V` and one or more exact Widgets. I65-396 permits direct-string `/V` and `/DV` at any node, resolves each value from the nearest ancestor on the terminal path, and requires an effective `/V`; `/DV` remains optional. The shared Web positive combines a flat root with a four-field, two-leaf tree whose terminals each own two Widgets across two pages, compares two rewrites with a matching empty baseline, and refuses shared/cyclic identities, missing effective values, indirect/non-string values and mixed field/Widget owners. Raw value bytes count against existing limits before snapshots. The global field/Widget/stream audit gates one removal count per root; values and metadata remain private. Verification is deferred.

I65-397 extends the Attachments policy to one exact field-level associated file on an approved widgeted Text tree. A terminal field may own a direct one-entry `/AF` array whose FileSpec identity aliases the sole catalog `/EmbeddedFiles` entry. Sanitization removes the field `/AF` key and catalog closure while preserving the field and Widgets. A retained-object audit proves field and Widget identities survive; a separate retirement audit covers the FileSpec, name-tree and stream closure. A FileSpec `/AFRelationship` is discarded with that closure without interpretation; a field-level `/AFRelationship` is refused. The shared Web positive compares two rewrites with an empty-page baseline, and controls refuse absent policy, a non-alias FileSpec, extra array entries, duplicate catalog ownership and a field-level relationship. Names, values and payload bytes remain private. Verification is deferred.

I65-398 extends that profile to one field-level `/AF` owner on any nonterminal Text node, including the root, in an approved widgeted Text tree. The owner must be a direct one-entry array aliasing the sole catalog `/EmbeddedFiles` FileSpec. The shared Web sample demonstrates root-owned and nested nonterminal-owned associations, each with two rewrites and an equivalent empty-page baseline, and refuses multiple field owners. The complete field tree and all Widgets remain under a retained-identity audit while the separate FileSpec/name-tree/stream closure is retired. Field-level `/AFRelationship` remains unsupported; a FileSpec relationship is discarded without interpretation. Names, values and payload bytes remain private. Verification is deferred.

I65-399 extends the same single-owner profile to a direct `/AF` array containing two or more distinct indirect FileSpec references, up to `MaxAttachments`. Every reference must map one-to-one to a catalog `/EmbeddedFiles` entry. Sanitization removes the `/AF` array and each complete FileSpec/name-tree/embedded-stream closure, while separate candidate audits prove the full Text field tree and Widgets remain. The shared Web positive demonstrates two distinct FileSpecs, two rewrites and an equivalent empty-page baseline; duplicate array identities, an unmatched FileSpec, an extra catalog entry and configured count exhaustion refuse. Field-level `/AFRelationship` remains unsupported, FileSpec relationship values remain uninterpreted, and attachment names, field values and payload bytes stay private. Verification is deferred.

I65-400 also admits one exact root terminal Checkbox field with a separate Widget under the Attachments policy. The field has direct `/T` and `/V /Off` or `/Yes`, absent or direct-zero `/Ff`, no `/DV`, and a bounded `/AF` array covered by the existing catalog alias contract. Its Widget is owned exactly once by field `/Kids` and page `/Annots`, with reciprocal `/Parent` and `/P`, fixed `[0 0 200 100]` page geometry, empty resources, one zero-byte contents stream, `/Rect [20 20 50 50]`, `/F 4`, matching `/AS`, and exactly distinct bounded `/Off` and `/Yes` normal Form appearances. The field and Widget remain after two rewrites while the full attachment closure is retired; the shared sample also compares an empty-page baseline. Mismatched state, field-level `/AFRelationship`, and an extra owner refuse. Field names, values, payload bytes, PDF bytes and output sizes stay private. Verification is deferred.

I65-401 composes the Attachments profile with the exact two-field widgeted Checkbox hierarchy. The root has direct `/FT /Btn`, `/T`, one terminal child and no `/V`; the terminal has reciprocal `/Parent`, direct `/T`, direct `/V /Off` or `/Yes`, optional `/DV /Off` or `/Yes`, and the sole Widget. Optional `/TU` and `/TM` are direct strings on either field. Exactly one root or terminal may own `/AF`; matched bounded FileSpec aliases and their complete name-tree/stream closures are retired while both field identities and the Widget are audited as retained. Root-owner Off and terminal-owner Yes positives each run two rewrites against an empty-page baseline. Duplicate owners, unsupported keys, broken links, invalid state/default, field `/AFRelationship`, extra Widget/annotation, unmatched alias and shared closure refuse. Field names, values, attachment names, payload bytes and PDFs stay private. Verification is deferred.

I65-402 composes one flat widgeted Checkbox root and one exact two-field widgeted Checkbox hierarchy. Each root owns one bounded `/AF` array; all FileSpecs are distinct globally and map one-to-one to catalog entries within `MaxAttachments`. The flat `/V /Off` and hierarchy terminal `/V /Yes` match their separate Widget appearances. The global retained identity set covers all three fields and both Widgets, separately from retirement of every associated closure identity. The fixed single-page geometry and resource limits apply in sync and async paths. Names, states and payloads remain private; verification is deferred.

I65-403 composes one flat widgeted Checkbox root and two exact two-field widgeted Checkbox hierarchies under Attachments. The flat field is Off; the hierarchy terminals are Off and Yes. Each root has one direct /AF owner and one Widget at its fixed profile rectangle: [20 20 50 50], [80 20 110 50], and [140 20 170 50]. Three globally distinct FileSpecs map one-to-one to the EmbeddedFiles catalog. The global audit retains all five field and three Widget identities separately from retired attachment closures; two rewrites are compared with an empty-page baseline, and only safe counts, geometry and state booleans are reported. Eight controls cover root shape/count, duplicate names, reciprocity, state/appearance, owner cardinality, relationship placement, shared closure, and unmatched plus extra catalog closure. Names, values, payloads and PDFs remain private; verification is deferred.


I65-404 admits one widgeted Checkbox root with exactly two terminal children. The terminals have direct `/V /Off` and `/V /Yes`, separate Widgets at `[20 20 50 50]` and `[100 20 130 50]`, and reciprocal `/Parent` links. Exactly one root or terminal may own a direct `/AF` array of distinct FileSpecs bounded by `MaxAttachments`; every FileSpec must have one exact EmbeddedFiles alias. The candidate audit keeps the three field and two Widget identities separately from retired attachment closure identities. The shared Web positive uses root ownership, two rewrites and an empty-page baseline; its eight refusal controls cover tree shape/count, owner cardinality, duplicate names, reciprocal links, state/appearance, field-level `/AFRelationship`, shared/unmatched attachments and extra annotations. Reports withhold names, values, attachment names, payloads and PDF bytes; verification is deferred.

I65-405 extends the exact branching widgeted Checkbox profile so two or all three field nodes may each own a direct /AF array. All FileSpecs are distinct across arrays, bounded together by MaxAttachments, and mapped one-to-one to EmbeddedFiles entries. The all-three-owner positive compares two rewrites with an empty-page baseline. Separate candidate audits retain all three fields and both Widgets, verify every owner remains without /AF or /AFRelationship, and retire every attachment closure. Eight controls cover owner count, shared references, catalog alias closure, duplicate ownership, relationship placement, broken links, invalid states and extra annotations. Names, values, attachment names, payloads and PDFs remain private; verification is deferred.


### I65-406: widgeted Choice associated-file retirement

The Attachments policy admits one exact widgeted single-select /Ch root with two distinct direct-string /Opt entries and direct /V equal to one entry. It has one reciprocal Widget, fixed page and Widget geometry, and one bounded normal appearance stream with /Subtype /Form. Its one field /AF array contains distinct in-file FileSpecs whose EmbeddedFiles aliases are one-to-one and within MaxAttachments. The field and Widget are audited as retained; FileSpec/name-tree/embedded-stream identities are audited separately as retired. The positive keeps options, selected value, Widget geometry and appearance and compares two rewrites with an empty-page baseline. Eight controls refuse invalid or duplicate options, mismatched values, conflicting ownership, field /AFRelationship, broken Widget reciprocity, malformed appearance, an appearance/attachment stream alias, and unmatched extra closure/catalog/annotation entries. Reports contain only safe booleans and counts. Values, options, names, attachment payloads and PDF bytes remain private. Verification is deferred.

I65-407 admits exactly two independent widgeted single-select Choice roots under the Attachments policy. Each root has a direct unique field name, two distinct direct-string `/Opt` entries, one matching direct-string `/V`, and one reciprocal Widget with fixed geometry and a distinct bounded `/Subtype /Form` normal appearance. Each root owns one direct `/AF` alias to a distinct FileSpec; catalog aliases are one-to-one and each complete FileSpec/name-tree/stream closure is retired. Candidate auditing proves both fields, both Widgets and both appearance streams remain while every attachment closure identity is removed before the existing count is reported. The Web journey compares two rewrites with an empty-page baseline and has eight refusal controls for duplicate names/options, mismatched values, shared FileSpec ownership, broken Widget reciprocity, malformed appearance, appearance/payload identity aliasing, and shared or unmatched closure. Choice values, options, names, attachment names/payloads and PDF bytes remain private; verification is deferred.

I65-408 admits exactly one non-editable widgeted dropdown Combo Choice root under the Attachments policy. Require direct `/FT /Ch`, `/T`, integer `/Ff 131072`, a direct selected `/V` matching exactly one of two distinct direct-string `/Opt` entries, no `/DV`, `/I`, `/TI`, children or extra field keys, and one `/AF` FileSpec. One reciprocal Widget must have exact page ownership, `/F 4`, the fixed rectangle and one bounded `/Subtype /Form` normal-appearance stream; the one-page geometry, empty resources, zero-byte content and exact annotation/form/catalog shape are fixed. The FileSpec must map one-to-one to the sole catalog EmbeddedFiles alias and its complete closure is retired. Candidate audits retain the field, Widget and Form appearance separately from every retired attachment identity; identity aliasing is refused before output. The shared Web sample has one positive journey, two rewrites, an empty-page baseline and eight refusal controls for wrong flags, malformed/duplicate options, mismatched value, Widget ownership, appearance faults/aliasing, shared or unmatched closure and extra catalog/annotation entries. Values, options, names, payload bytes and PDFs remain private; verification is deferred.

I65-409 adds `/sanitization` journey `widgeted-editable-combo-choice-associated-file-removal` with eight refusal controls for one exact editable Combo Choice field under Attachments. It requires `/Ff 393216`, two distinct direct options, and a direct free-form `/V` different from both options; the reciprocal Widget, fixed geometry, bounded Form appearance, one-to-one catalog alias, and full attachment-closure audit follow the established widgeted Choice profile. Two rewrites are compared with an empty-page baseline. Controls cover wrong flags, missing/indirect/over-budget values, invalid or duplicate options, broken Widget ownership, and appearance/closure/catalog/annotation faults. Reports expose safe preservation and removal facts only; field values, option text, names, payloads and PDF bytes remain private. Downloads remain disabled; verification is deferred.
I65-410 adds `/sanitization` journey `mixed-widgeted-choice-associated-files-removal` with eight refusal controls. The exact ordered roots are a single-select list Choice, a non-editable dropdown Combo, and an editable Combo; each has two distinct options, with the first two values matching one option and the editable value distinct from both. Each root retains one reciprocal Widget, its fixed rectangle and distinct bounded Form appearance while its one-to-one associated-file closure is retired. The three field, Widget and appearance identities are audited separately from all attachment closures. Two rewrites are compared with an empty-page baseline. Controls refuse wrong mode/order, duplicate names, value mismatch, broken Widget ownership, appearance/payload aliasing, shared or mismatched closure, and extra annotation/catalog owners. Reports expose only safe modes, fixed geometry, counts and preservation facts; values, options, names, payloads and PDF bytes remain private. Downloads remain disabled; verification is deferred.