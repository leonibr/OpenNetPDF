# Encrypted PDF reading

I55-01, I55-02 and I55-03 are **implemented — verification deferred**. The shared `/security/read`
page has fifty-two journeys and fourteen controls; none has run. These consume actual
Open/GetSecurityInfo/metadata/rendering APIs, not authentication-only substitutes.
This delivers the selected R6 reader, without verified correctness or release readiness.

Fixed original native inputs contain encrypted Info and content strings/streams,
R6 AESV3 default filters and the selected PDF1.7 ADBE extension-level8 declaration.
Private sample authoring uses BCL AES/SHA primitives and deterministic teaching
keys/salts/IVs; it is unsuitable for real data and is not a library writer API.
All crypto and source generation remain unexecuted. A source download is the
encrypted teaching PDF; no clear PDF download or password query/input is supplied.

Journeys cover user/owner roles, absent versus explicit empty user credentials,
soft-hyphen mapping, UTF8 truncation inside a scalar, and source-close ownership.
The normal fixed credentials are `sample-user` and `sample-owner`; the Unicode
input I/soft-hyphen/X prepares IX. The truncation input is126 A characters plus é,
whose128 encoded bytes are truncated to127 without repairing the final scalar.

The actual selected preparation contract pins Unicode3.2 SASLprep/NFKC, RFC3454
tables and stable composition blocking clarified by Unicode PR29. It does not use
host-current Normalize, casefolding, or later character/decomposition tables.
Independent preparation vectors and crypto interoperability remain deferred.

Reports expose safe authentication/profile/permission facts, title presence and
source/async ownership observations, excluding credentials, keys and decrypted
metadata values. Open acquires metadata; rendering consumes the decrypted native
path stream. The reader closes before owned rows are copied. Pixels or successful
decryption do not authenticate integrity or replace signature verification.

One operation runs at a time without queuing. Fixed limits cover password length,
encryption dictionaries/filters, KDF rounds, decrypted operation/lifetime bytes,
source/pixels, work, storage and deadlines. Decrypted-byte accounting includes
attempted protocol outputs (wrapped keys and permissions) and padded payload
extents; it is not just successful returned plaintext length. Failed decryption
attempts do not refund those cumulative charges. The async source rejects synchronous
reads/disposal; source construction is CPU work on both paths. Controls narrowly
observe wrong/missing credentials, malformed permissions/padding, round quota and
pre-cancellation after fixture acquisition; unrelated errors propagate.

Object-stream user/owner sources hold Page and Info dictionaries in one encrypted
object stream. Their clear xref stream includes actual type2 member records; Info
strings are already plaintext after the containing stream decrypts, without a
second AES pass. The font-image source encrypts the original licensed bundled
ABeeZee program,2x2 RGB image and content stream, then requests native glyph/image
rendering. Source metrics are explicit PDF inputs, not font-oracle measurements.
All these fixed byte constructors remain unexecuted. Limits cover up to128KiB
source,64KiB font program and finite decrypted-operation/lifetime byte allowances.

Core now admits the exact PDF1.7 ADBE ExtensionLevel8 standard-handler V5/R6,
AESV3/StdCF256-bit profile. Ordinary encrypted strings/streams, object-stream
members and all delivered reader consumers share a persistent guarded context.
The complete primary security clauses and published errata informed the bounded
bootstrap, credential protocol and activation; no algorithm or interoperability
check has run. General PDF2 admission is not enabled by this algorithm support.

Supply `PdfOpenOptions.Password` as nullable `ReadOnlyMemory<char>` before
Open/OpenAsync. Null attempts only the prescribed empty user password; a present
empty memory is an explicit credential. Explicit credentials try owner then user.
The library snapshots/prepares characters before source ownership and await,
retains no caller credential memory and exposes no key. After opening,
`GetSecurityInfo`/`GetSecurityInfoAsync` returns detached role/profile/filter and
declared/effective cooperative permission facts. Successful owner authentication
grants the owner permission view, never an unimplemented encrypted-edit API.

Encrypt may be a direct trailer dictionary or ordinary indirect dictionary.
Closed clear filter metadata can resolve bounded ordinary references; credential
byte strings remain direct. Two new fixed journeys expose direct Encrypt and
indirect filter metadata. Raw CF count and aggregate descriptor bytes/depth/cycles
are bounded before traversal/allocation. Revision comparison normalizes actual
historical descriptor views, so filter-only changes cannot evade context checks.
Encrypted Catalog cannot be compressed. A reserved Identity CF entry cannot
override its predefined meaning. I55-01 selects encrypted metadata and StdCF
defaults; I55-02 also admits the actual mixed policies below. CF Length32 means bytes;
optional V5 dictionary Length256 means bits. Unknown variants fail explicitly.

The actual reader decrypts strings after PDF string decoding and streams before
ordinary filters, leaving clear trailer/xref/bootstrap values and already-decoded
object-stream members outside a second AES pass. Context/key/plaintext ownership,
bounded cryptographic calls and matching source cleanup precede publication.
Unkeyed envelope inspection explicitly refuses encrypted content; use explicit
credential-aware inspection or the live opened document's APIs. AES-CBC confidentiality is not content authentication;
permission flags remain cooperative reader policy rather than cryptographic DRM.

I55-04A/B/C deliver authorized independently owned imports, retained payload-export
guards, category-safe edits and explicit eligible ordinary clear rewrite as
described below. Legacy crypto/provider selection and general PDF2 remain separate.
[I56-01/02 encrypted writing](security-writing.md) adds selected ordinary R6/AESV3 output.
Restricted clear output is refused; permission-preserving
restricted serialization is delivered through I56-02 with retained permission checks. Verification,
performance and release/security evidence are deferred and still required.


I55-02 connects actual named AESV3 filters and predefined Identity; missing StrF/
StmF select Identity. Explicit first-stage Crypt selects its real Name (Identity
when absent) and suppresses implicit default decryption before ordinary decoders.
Codec headers are aligned separately without rewriting source metadata. Metadata
clear/encrypted selection follows the actual Metadata stream role and authenticated
EncryptMetadata value. Embedded files use EFF through their real Filespec EF
binding even when stream Type is absent. EFOpen facts remain visible; filters
selected by StrF/StmF behave as DocOpen. All selected encrypted files authenticate
eagerly at Open, including EFF-only cases; no later prompt or lazy key cache exists.

Fourteen additional journeys exercise those routes, a mixed content array and a
same-context incremental Info section. Actual XMP and attachment APIs run before
rendering; a fixed8KiB destination receives attachment bytes, while reports disclose
only lengths/counts. The keyed-inspection journey invokes version, Info and
stream-feature inspectors sequentially with independent source ownership before
live Open. Sample inputs clear owned buffers on disposal. These are authored
consumers, not executed evidence or an encrypted editing/output API.

Before each retained-key reuse, the reader binds the actual canonical selected
security descriptor, not just its object number. A bounded private BCL SHA-256
binding detects descriptor changes and preserves SecurityContextRevisionChange;
normalization agrees with historical/default/Identity semantics. This is runtime
product context integrity, not a workflow manifest or document signature. It does
not authenticate body contents or prevent every caller-source mutation. Independent
filter order/default/equivalence, metadata/EFF/EFOpen, inspector lifetime, mutable
source/context, byte-role, quota/cancellation/cleanup and interoperability checks
remain deferred, along with all crypto vectors and CPU/peak-memory measurements.


I55-03 adds actual historical R5 read only with `AllowRevision5=true` and the exact
PDF1.7 ADBE ExtensionLevel3 envelope. Default disabled remains Revision5Disabled;
no automatic downgrade occurs. Security snapshots report actual Revision5,
Standard-AESV3-R5 and HasHistoricalProfileWarning. This is compatibility for an
obsolete profile, never a recommended writer or modern-strength claim.

R5 uses the same pinned password preparation but its own single SHA-256
password/salt (and whole48-byte U for owner) protocol. It never runs R6's repeated
AES/hash rounds. Shared wrapped-key/Perms/data decryption and secret ownership
remain actual; the context binding includes revision so an existing key cannot
silently switch algorithms. Legal selected R5 filters are Identity and
StdCF/AESV3/DocOpen. Metadata, first-stage Crypt and actual EF/EFF roles share the
delivered consumer routes; other names/events remain explicit R5 profile holds.

Twenty-six added R5 journeys reuse twelve base and thirteen legal mixed cases,
plus a one-hash-round-ceiling positive consumer. They cover owner/user, absent/
explicit-empty, Unicode/truncation, source closure, object-stream/font/image data,
direct/indirect descriptors, metadata/EFF, incremental history and keyed inspectors.
Eight added controls expose default-disabled/wrong/missing/Perms/padding/cancel
and named-filter/EFOpen refusals. R6's iteration-round failure remains separate.
Source writers directly emit R5/EL3, with no ciphertext rewriting or R6 relabeling.
All private fixture crypto and all52 journeys/14 controls remain unexecuted;
independent R5 vectors/interoperability/roles/filter admission/ownership/limits/
cleanup/performance verification is deferred too.

I55-04A adds **18 import journeys and 10 import controls** to the same
`/security/read` page; these totals are separate from the unchanged52 reader
journeys/14 reader controls. Use `?handler=ImportReport&recipe=user-pages` or
`?handler=ImportControl&control=no-extract-pages`; both accept
`asynchronous=false` for the synchronous consumer. The existing shared admission
gate permits one operation at a time, returns429 for overlap and keeps no-store
and nosniff responses. No arbitrary upload, password query or new app is added.

Use the existing actual imports, then inspect retained authorization after the
source closes:

```csharp
using var builder = PdfDocumentBuilder.Create(buildLimits);
PdfSecurityInfo sourceSecurity;
await using (var source = await PdfDocument.OpenAsync(input, openOptions, token))
{
    sourceSecurity = await source.GetSecurityInfoAsync(token);
    await builder.ImportPagesAsync(source, [0], importLimits, token);
}
PdfBuilderAuthorizationInfo retained = builder.GetAuthorizationInfo(token);
PdfPageContentSnapshot content = builder.GetPageContent(0, token);
```

`buildLimits`, `openOptions` and `importLimits` are caller-chosen finite options;
the sample supplies the bounded presets below. `sourceSecurity` preserves the
actual source authentication/raw declaration; `retained` contains aggregate
declared/effective intersections, encrypted/User/Owner origin flags and clear-output
eligibility. It contains no keys, credentials, source readers or parser aliases.
Eligibility requires explicit per-call clear-save consent below. Existing `ImportPagesWithNavigation`
and `ImportAttachments` have their actual matching async variants; explicitly
select attachment keys and provide `PdfAttachmentImportOptions.NamePrefix`.

The fixed journeys cover User pages; Owner pages with restrictive declarations;
actual object-stream and import-ready TrueType/image sources; navigation with a
named destination, encrypted outline title and internal link; explicit Crypt AES,
Crypt Identity, Identity streams and content arrays; AES/Identity attachments;
attachment extraction despite source assembly denial; both User/Owner import
orders; declared annotation/filling restrictions, effective no-fill/no-annotate;
and opt-in historical R5 pages. The import-only font source adds an original
one-glyph ToUnicode CMap before encryption; it does not modify licensed ABeeZee
font bytes or change the original reader journey. Reports publish counts and safe
security facts, never source text or attachment contents.

Permission-varied inputs use the original deterministic writer with a private
optional permission word, default-4. It writes that actual signed word little-endian
into the clear Perms block **before encryption**, and writes the same decimal `/P`.
There is no search/replace of ciphertext or mismatch between reported rights and
encrypted permission facts. Fixed examples use-20 (no Extract),-1036 (no
Assemble/Modify),-12 (no Modify),-36 (no Annotate),-260 (declared FillForms false)
and-292 (both declared FillForms/Annotate false). The reader normalizes effective
filling from annotation permission: -260 still permits it; -292 does not. These
facts differ from edit authorization: -292 still grants Modify, which authorizes
filling. Edit controls therefore use-44 (no Annotate/Modify) and-300 (no
FillForms/Annotate/Modify), written through the same coherent source writer.

Page/navigation imports enforce source Extract plus Assemble-or-Modify; an
authorization-bearing destination also requires Assembly. Attachment imports
require source Extract and destination Modify. The new source-close journeys
actually call builder `GetPageContent`, navigation/annotation/form/OC/structure/
portfolio/attachment snapshots and bounded `CopyAttachmentTo`/Async after input
disposal. The last writes to an owned8KiB destination and zeroes it after use.
Async inputs reject synchronous reads/disposal and async destinations reject
synchronous writes/flush. Owned encrypted input arrays are zeroed on disposal.

The builder retains a conservative permission intersection for its lifetime.
Owner expands only its own authenticated source; importing Owner content later
cannot raise an earlier User restriction. Removal or resource retirement does not
reset it. The separate04B journeys below actually remove the final imported page
while preserving an authored page. Failed imports publish no source
authorization. The ten controls exercise exact denied page/navigation extraction
and assembly, denied attachment extraction, a retained destination lacking Modify,
pre-cancelled import, a metadata edit denial and precise User-save/Owner-save policy refusals. Source creation
and successful actual Open happen outside the narrow expected-operation catch.
Reports include before/after authorization and actual bytes written for the save
refusals, without treating an unexpected failure as a successful demonstration.

The stable `pending-edit` import-control alias now expects actual
`PermissionDenied/PDF-050`, operation `SetDocumentInfo`, permission `Modify` for
User-12. It no longer accepts an unsupported-edit guard. The existing
`pending-save` alias now expects `PermissionDenied/PDF-050`, permission
`UnrestrictedClearOutput`, for restricted User-12. `pending-owner-save` expects
`UnsupportedFeature/PDF-050`, reason `CleartextOutputConsentRequired`, because
Owner input is eligible but that call omits consent. The old route names preserve
the18/10 import totals; no unclassified save hold remains. Ordinary clear rewrite
requires per-save explicit consent and all eight effective permissions; restricted
clear output still refuses with consent. I56-02 provides selected restricted-origin encrypted output that carries forward
retained permissions without a known-Owner bypass. No private PDF metadata policy channel or
`IgnorePermissions` switch is used, and arbitrary externally reconstructed
plaintext cannot be tracked or cryptographically restricted by the library.

Import presets cap input128KiB, pages per source1, builder pages4, selected import
pages2, closure256 objects, copied bytes256KiB, direct/reference depth32 and
source/build storage64MiB each (existing aggregate import ceiling128MiB still
applies). Source encryption dictionaries4KiB/four filters, hash rounds288,
decrypted-operation1MiB/lifetime4MiB, content streams128KiB/lifetime4MiB and
source operators4096 are finite. The original font is limited64KiB; images use
dimension64/pixels4096. Attachments use encoded/decoded8KiB per entry, aggregate
32KiB/four entries. Source/builder deadlines30s and the shared teaching request
deadline120s remain cooperative. Existing Core aggregate work/decoded/storage
limits still apply. Copied plaintext cleanup retains a separately funded byte
floor until actual retirement or builder disposal; it cannot borrow a disposed
reader's key/window. Staged live-resource retirement preserves shared live aliases,
then clears independently owned dead buffers and refunds their funded storage.
No measured storage reduction or secure-erasure guarantee is claimed.

All18/10 additions are **implemented — verification deferred**. No source factory,
crypto, import, export, HTTP/browser, build, tests or performance checks ran.
Independent permission/role/category, source-close, stream-codec/Length, mixed
origin, limits, async I/O, failure/cleanup and eventual safe retirement checks
remain required. Nothing here establishes release or full security completion.

I55-04B adds **12 edit journeys and 10 edit controls**, separate from the unchanged
52/14 reader and18/10 import totals. Use
`EditReport&recipe=assembly-remove-import`
or `EditControl&control=no-fill`;
both accept `asynchronous=false` for matching synchronous source/import I/O. Edits
are synchronous builder operations after awaited imports and source closure.
They use the same admission gate, owned inputs, finite options and request deadline.
No new app, arbitrary input, password field or clear PDF output is introduced.

Actual journeys cover add/rotate/crop/remove-last-imported-page assembly, annotation,
checkbox fill, unrestricted User and Owner general paint, a page handle captured
before import, a transparency recorder captured before import, and both mixed
User/Owner orders. Checkbox definitions and old handles are authored before
restrictive imports. Owner input expands only its own effective rights. Removing
the last imported page stages live-root retirement before graph publication, but
its encrypted-origin and permission intersection remain sticky in
`GetAuthorizationInfo`. Survivor aliases are retained until their last live owner
retires; payload retirement does not refund authorization.

Assembly requires Assemble or Modify; annotations require Annotate or Modify;
filling requires effective FillForms or Modify; general painting, resource/form
definitions and metadata require Modify. Combined operations require all actual
categories. The ten exact `PermissionDenied/PDF-050` controls cover metadata,
old page/recorder commands, annotation, filling, attachment-origin assembly,
mixed-source general editing, annotation-bearing page removal, widget-bearing
page removal and flattening. Their operation and permission diagnostics must match;
authentication/setup failures outside the narrow catch propagate. Source -1036
attachment import remains allowed through Extract before its retained assembly
denial. User -44 denies annotation/removal despite granted assembly; User -300
denies filling despite annotation normalization and the Modify alternative.

Edit reports obtain actual content/annotation inventories by probing all four
possible page indexes under the sample's `MaxPages=4`, with only exact
`ArgumentOutOfRangeException(pageIndex)` meaning an absent page. They report the
observed page count and form/authorization snapshots before and after the actual
operation. Rotation/crop fields are explicitly requested inputs plus an
operation-return result: the public builder API provides no geometry getter, and
these edit routes do not serialize/reopen to infer geometry. Denial reports publish actual
before/after observations without asserting that unrun atomicity checks passed.

All12/10 edit additions are **implemented — verification deferred**. No source
factory, cryptography, import/edit/export, build, test, render, browser or HTTP
execution ran. Category/combined-plan atomicity, sticky rights after removal,
alias-safe byte retirement/refunds, old-handle rechecks, async ownership and limits
still require verification. Explicit eligible clear serialization is delivered below; restricted output
is delivered through I56-02, without a private policy metadata channel.

I55-04C adds **16 clear-rewrite journeys and 19 controls** at the same page, separate
from unchanged reader52/14, import18/10 and edit12/10 totals. Use
`ClearReport&recipe=owner-declared-restricted`
or `ClearControl&control=print-only`,
with `asynchronous=false` for synchronous source/save/reopen I/O. These actions
produce actual ordinary PDFs inside bounded owned buffers and return safe reports;
they do not publish plaintext PDF payloads. **Unencrypted copy — password protection
removed.** All source generation, cryptography, serialization, reopening and
verification remain unexecuted.

Select clear output on each individual Save/Async call:

```csharp
var options = new PdfSaveOptions
{
    CleartextOutput = PdfCleartextOutputPolicy.AllowUnrestrictedEncryptedOrigin,
    MaxOutputBytes = 262_144, LeaveOpen = true,
    Deadline = TimeSpan.FromSeconds(30)
};
PdfSaveReport report = await builder.SaveAsync(destination, options, token);
PdfCleartextSaveInfo? security = report.Security;
// Actual library saves always populate Security. Caller-created legacy reports may omit it.
```

`RefuseEncryptedOrigin` is the default. Every actual ordinary Save/Async branch
checks retained authorization inside its guard before serializer preparation,
destination property callbacks or writes. All eight effective flags must be true:
Print, Modify, Extract, Annotate, FillForms, ExtractForAccessibility, Assemble and
HighQualityPrint. This is a separate output preflight; saving a previously allowed
assembly/fill is not reclassified as General. Restricted input fails
`PermissionDenied/PDF-050`, permission `UnrestrictedClearOutput`, even with consent.
An eligible encrypted origin without per-call consent fails
`UnsupportedFeature/PDF-050`, reason `CleartextOutputConsentRequired`. Consent is
never stored on the builder. An unknown policy enum value is an argument error
before destination ownership. Existing authored/unencrypted behavior is unchanged.

Actual saves return detached get-only `PdfCleartextSaveInfo` through the
nonpositional `PdfSaveReport.Security` property. It reports
`OutputIsEncrypted=false`, `HadEncryptedOrigin`,
`CleartextOutputExplicitlyAllowed`, `DeclaredPermissions` and `EffectivePermissions`.
Those permissions describe retained input authorization, not enforcement by clear
output. Existing three-positional report construction/deconstruction is preserved;
caller-created reports have null Security because no actual save facts exist.
`Optimization` remains independently available. Reports contain no source readers,
credentials, keys or document payloads. A failed save returns no success report.

The sixteen actual journeys cover all-rights User; restrictive-declaration Owner;
object streams; the licensed font/image and original ToUnicode source; navigation;
explicit Crypt AES/Identity; Identity streams; content arrays; AES/Identity EFF
attachments; opt-in historical R5; an authored blank page after removing the last
imported page; Owner checkbox filling, annotation and assembly edits. Attachment
journeys author one blank page before importing their selected attachment closure.
Source readers close before any save. Each journey saves the same builder to two
independent destinations with fresh explicit options, opens the first result
without a password, reports actual security/page/navigation/attachment facts,
imports all selected clear pages with navigation and selected attachments, closes
that clear reader and saves the new builder with another explicit option.

The reopened file truthfully reports `IsEncrypted=false` and `Authentication=None`;
it cannot authenticate the former password/role or an inherited private policy.
Consequently its new builder has no encrypted-origin history and does not require
consent under the ordinary unencrypted contract, though the sample explicitly
selects it again. This is permitted because every prior effective restriction
was absent. Declared restrictive Owner flags remain visible in original reports.
Imported supported closures use the existing serializer; unsupported source
profiles still refuse rather than being silently dropped. An ordinary selected
model rewrite is not an archival clone, signature preservation, secure erasure,
content authentication or a DRM guarantee.

The nineteen controls cover default User/Owner consent, a default call after an
earlier explicit save, restricted User, both mixed User/Owner orders, isolated
print/accessibility/high-quality-print restrictions and restricted origin after
removing the final imported page. Fixed coherent source words-8,-516,-2052 deny
Print, ExtractForAccessibility and HighQualityPrint respectively;-12 denies Modify.
Every restricted control still supplies explicit consent. Other controls exercise
a one-byte output ceiling, pre-cancellation, cancellation after a32-byte accepted
prefix, exact destination failure after a32-byte prefix, LeaveOpen=true denial,
denial plus disposal failure, successful save plus disposal failure, primary write
failure plus disposal failure, and invalid enum value. Acquisition/authentication,
imports, edits and the earlier explicit save precede the narrow expected catch.
Unexpected operation/code/permission/reason/token/failure-instance combinations
propagate rather than becoming successful-looking controls.

Permission/consent denials write nothing; `LeaveOpen=false` still closes an owned
destination, while the explicit LeaveOpen control observes it open before sample
cleanup. Invalid policy fails before ownership and likewise remains open then.
Source/builder ownership and aggregate facts remain observable after refusal.
Ordinary I/O, output-cap or cancellation failures can leave a prefix; the report
observes actual byte counts without claiming rollback. Existing successful-save
destination-cleanup failure returns `CleanupFailed=true`; with a primary failure,
the same exception is preserved with bounded `PdfLibrary.CleanupFailed` facts.
These observations are consumer code, not executed atomicity/security evidence.

Each destination is a fixed256KiB buffer, async-only in async routes and bounded
even if a writer ignores its option. Clear-save buffers plus exact owned copies
are bounded by four256KiB allocations at peak for these sequential three-save
journeys. Arrays are wiped on release; the first saved byte array is owned by its
clear reader until that reader closes and is then wiped. No plaintext output is
cached or downloaded. Clear reopen limits input256KiB/pages4/objects512; reimport
limits four selected pages/512 closure objects/copied256KiB/depth32. Existing
source/build64MiB budgets, work ceilings and30s operation deadlines apply within
the shared120s request deadline. The same no-queue gate returns429 on overlap,
uses no-store/nosniff and awaits real async input/output/disposal. All16/19 additions
are **implemented — verification deferred**. Source/crypto/save/open/import,
cleanup, output-prefix, permission, async, quota, HTTP/browser, build/test and
performance verification remain deferred. Restricted encrypted output is integrated through I56-02;
encrypted revision append, legacy crypto and broader recovery/profile work retain
their existing explicit holds.
