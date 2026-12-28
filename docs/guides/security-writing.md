# Modern encrypted writing

I56-01/02 are **implemented — verification deferred**. The shared `/security/write` consumer
has 15 existing journeys and 20 additional I56-02 journeys (35 total), with29
controls. Restricted/mixed-origin output and its consumers are integrated. No source construction, crypto, save, reopen, request, build,
render or automated check has run. These consumers are not interoperability,
cryptographic correctness, acceptance or release evidence.

The settled API extends the existing ordinary rewrite:

```csharp
var report = await builder.SaveAsync(destination, new PdfSaveOptions
{
    LeaveOpen = true,
    Encryption = new PdfEncryptionOptions
    {
        UserPassword = callerOwnedUserMemory,
        // Omit OwnerPassword to generate an unreturned private credential.
        Limits = new PdfEncryptionLimits()
    }
}, token);
```

The only selected writer profile is Standard AESV3/R6, AES-256 CBC, ordinary
PDF1.7 rewrite with the required Adobe extension. It protects ordinary strings,
streams, metadata and embedded files. There is no metadata-clear/Identity switch,
attachment-only mode, raw-key API, legacy writing or incremental encrypted save.
Encryption=null retains the existing clear-save contract. Encryption and explicit
clear-output consent cannot be requested together. No failure retries as clear PDF.

Every actual successful save must expose exactly one truthful security report:
clear output uses Security, encrypted output uses EncryptedSecurity; derived
OutputIsEncrypted distinguishes these from legacy caller-created reports with no
security facts. Ordinary encryption counts/permissions and Optimization physical
stream census are detached observations, not authorization or proof of correctness.

## Fixed teaching journeys

The page documents fixed public teaching credentials, never accepts them in query
parameters, and omits them from reports/log messages/filenames. Ordinary output
User is `teaching-user`. Explicit Owner cases use `teaching-owner`. Mapped input
uses I, U+00AD, X and reopens as IX. Truncation uses 126 capital A characters then
é and `-first`, reopening with the same prefix and `-second`; both use the shared
pinned Unicode3.2 preparation and first127 UTF8 bytes without scalar repair.
These values are unsuitable for protecting real secrets.

Absent Owner selects production CSPRNG generation; no generated Owner is returned
or recoverable from the example. Only an actually supplied distinct Owner is used
for Owner reopens. Empty User requires an explicit opt-in and means **no password
confidentiality**, even though the output contains AES ciphertext. Caller-owned
credential arrays are wiped by the consumer after their final use; library-owned
snapshots/providers follow the separate production lifetime contract. This is not
a process, memory-paging, backup or secure-erasure guarantee.

Each journey performs two independent real Save/SaveAsync operations with fresh
production descriptors. The builder closes before both outputs are actually
reopened as User, and as Owner only where a known Owner exists. The first/second
download links each invoke a fresh pair; there is no ciphertext cache or equality
test, and a later download does not identify an earlier report's exact bytes.

- `blank-generated-owner` exercises the blank document's actual general encrypted
  output path.
- `authored-families` directly authors used font/content/CMap and image data,
  tiling/transparency group, field values/defaults/DA and AP, note/popup and link,
  navigation strings, OC, structure text/IDs, Info/XMP, a used ICC color space and
  output-intent declaration. Registering unused handles is not producer coverage.
- `attachments-portfolio` directly uses nonempty and empty member payloads,
  attachment metadata/checksums and typed portfolio text/number values.
- `imported-typed-families` transfers whole selected source pages with real native
  font/image/mask/pattern/group/AP/form/link/OC families, closing each source before
  encrypted saves. `imported-portfolio` transfers actual members and their collection.
- `imported-attributes` preserves A/C/R/ClassMap and exact IDs from the existing
  all-values source. Public structure definitions currently have no attribute
  setters: this is imported attribute coverage, not fabricated authored attributes.
- `known-owner`, `restricted-new-user`, `empty-user`, `mapped-user` and
  `truncated-user` expose actual role/preparation/output-permission facts.
- `optimized-dedup` uses two actively drawn equal PNG registrations.
  `optimized-combined` also transfers the existing unused-resource source and
  composes delivered deduplication/remove-unused passes. Baseline/final encoded
  stream facts must be physical encrypted extents, applying IV/padding per stream,
  not once to a summed plaintext total. No size or performance improvement is promised.
- `owner-origin-declarations` imports a restrictive-declaration source authenticated
  as Owner; new default declarations remain those retained facts.
  `user-origin-unrestricted` imports an unrestricted-effective User source.
  These inputs reuse the existing deterministic reader teaching constructor only;
  it is never the writer backend, RNG or KDF implementation.

Reopen inventories use actual public security, Info/XMP, navigation, optional
content, form, annotation/AP, asset, attachment, portfolio and structure APIs.
Actual attachment payloads also copy through the reader into bounded private
destinations, with only copied-byte counts retained and all payload bytes wiped.
Reports return counts/presence and typed family facts, not decrypted names/text,
keys, salts, password hashes or credentials. They are observations without
assertions or an independent cryptographic oracle. Some reused source helpers
perform their existing bounded save/reopen construction; that is not output verification.

## Controls and ownership

Nine argument controls isolate missing User, refused empty/mapped-empty User,
empty Owner, equal raw/prepared/truncated credentials, prohibited input and
conflicting clear-output policy. They catch only ArgumentException(options).
Nine encryption-limit controls isolate MaxPasswordCodeUnits,
MaxPasswordHashRounds, MaxEncryptedValues, MaxEncryptedStringBytes,
MaxEncryptedStreamBytes, MaxEncryptedBytes, MaxRandomBytes,
MaxEncryptionAccountedStorageBytes and MaxEncryptionWork. The whole-file output
cap is separate. PDF080 catches require the exact actual Save/SaveAsync operation
and limit. There is an original-token pre-cancel control.

Missing/wrong-password controls first produce a valid production encrypted save
outside their narrow Open/OpenAsync PasswordRequired/InvalidPassword PDF050 catch.
The old restricted-origin hold control is replaced by `restricted-widen`, which
requests all rights against a User source denying Modify. It expects actual
PermissionDenied/PDF050, PreservedEncryptedOutput. `restricted-normalized-widen`
requests Annotate with declared Fill false against a source denying both; the
effective request cannot bypass retained filling through normalization. A supplied
known Owner on restricted input still expects PermissionDenied/PDF050, PreservedEncryptedOutput and
RestrictedOriginOwnerCredentialUnavailable. Those source imports happen before
the save catch; unrelated acquisition failures propagate. Permissions are cooperative
policy, not cryptographic DRM or protection against software ignoring `/P`.

## Restricted and mixed-origin encrypted saves

The20 added journeys are `restricted-user-default`, `restricted-assembly`,
`restricted-annotation`, `restricted-fill`, `restricted-replace`,
`restricted-last-import`, `restricted-mixed-user-owner`,
`restricted-mixed-owner-user`, `restricted-subset`, `restricted-normalized-fill`,
`restricted-normalized-assembly`, `restricted-all-families`, and
`permissions-print|modify|extract|annotate|fill|accessibility|assemble|quality`.
All omit a caller-known Owner and reopen with the new fixed teaching User.
Generated Owner material remains inaccessible and never enters a report or link.

Restricted User sources initially clear Modify while retaining extraction and
category permissions. Assembly adds/rotates/crops an owned page; Annotation adds a
real square; Fill updates an owned checkbox and its actual AP; Replace uses the
actual returned annotation slot and replaces its note/popup. Last-import removes
the sole imported page while retaining the original authored page. Every mutation
occurs after source closure. Before/after facts expose actual retained authorization,
field counts and annotation slot/appearance facts, not claimed equivalence.

Both mixed import orders combine restricted User and restrictive-declaration Owner
origins. Aggregate declarations and effective rights remain distinct; Owner on one
source cannot elevate another source's User access. Default output declarations
are aggregate D, not a fresh unrestricted default. The subset journey expressly
reduces Print and HighQualityPrint without requesting forbidden Modify. The two
normalization journeys retain declared Fill=false with Annotate=true, or declared
Assemble=false with Modify=true, observing actual effective OR semantics. The eight
individual permission journeys use an unrestricted-effective imported source and
explicitly clear each declaration in turn; Print=false also makes HighQualityPrint
ineffective. They do not falsely claim declared Fill/Assemble false necessarily
means the corresponding effective right is false.

Restricted-all-families authors the existing active font/image/content, form/AP,
annotation/popup/navigation, OC/structure, metadata, ICC/output-intent and actual
attachment/portfolio consumers before merging the restricted source. It then saves
twice and performs actual typed inventories as new User where Extract permits.
No operation is retroactively authorized by selecting encryption.

Every new output reopens as the new User and attempts real page import into a
separate builder. The reader closes before the report exposes that builder's
actual retained authorization. Extract-disabled output observes exact ImportPages
denial, and mixed defaults with neither Assemble nor Modify observe that category's
exact denial; no forbidden extraction or copy is silently performed. Otherwise all
selected pages are actually imported. Existing category-denial controls remain on
the shared encrypted-reading page. No extra clear save or output-permission bypass
is used for these observations. All35 journeys keep the same two encrypted output
downloads, finite transport, source lifetime and async ownership rules.

Four real caller-I/O controls observe destination failure with LeaveOpen true/false,
successful-output cleanup reporting, and preservation of a primary write exception
when cleanup also fails. Their finite sentinels belong to the consumer's destination,
not a fabricated crypto/provider failure. A fixed caller byte42 prefix makes
unchanged/partial output observable. Authentication controls reopen exact complete
encrypted bytes without such a prefix. No partial file or plaintext is downloaded.

The shared admission slot rejects overlap with HTTP429 and no queue. Responses
are no-store/nosniff, filenames are fixed, and body writes are awaited. Seekable
owned input views read at most37 bytes and reject synchronous read/disposal in async
mode; no disk scratch or host fetch is needed. Destinations are fixed-capacity,
nonseekable, reject synchronous async-path writes/disposal, and remain owned until
the awaited response ends. All output buffers clear in finally after their last use.
Argument errors precede destination ownership; owned denial follows LeaveOpen;
later I/O/cancellation failures can leave a prefix and produce no successful report.

Source/output ceilings are4MiB each, at most12 pages/16384 objects, 256MiB accounted
builder/reader storage, 500 million work per operation, four billion lifetime work
and90-second operation deadlines. A full journey has a ten-minute token deadline;
controls have five minutes. Encryption additionally caps password code units4096,
rounds288, values100000, each string1MiB, each stream4MiB, total ciphertext16MiB,
randomness1MiB, owned crypto storage16MiB and encryption work200 million. All actual
parent/model/import/optimization limits still bind. These are allowances, not
measurements or OS-provider hard-interruption guarantees.

R5/RC4/AESV2/public-key output, alternate/Identity filters, metadata-clear/EFF-only,
encrypted incremental/object/xref streams, general PDF2, signatures and recovery
holds remain separate. Rewrite does not preserve signatures, erase historical
copies, claim PDF/A or authenticate content integrity. Independent vectors,
interoperability, typed-boundary coverage, freshness/permission/cleanup, memory
and performance verification remain deferred.
