# Signature inventory and byte coverage

The shared sample route is `/security/signatures`. Status is **implemented —
verification deferred**. Core and shared Web integration are connected. This consumer
does not deliver CMS integrity, trusted identity, revocation, timestamps, permitted
changes or PAdES validation. No source generation, crypto, inspection, HTTP request,
build, render or automated verification ran during implementation.

The actual calls are `PdfSignatureInspector.Inspect` and `InspectAsync`, with
`PdfOpenOptions` and `PdfSignatureInspectionOptions`. Each report performs two
independent calls. Results expose immutable inventory, actual security facts,
revision/physical definition identities, raw range/exclusion facts, and a named
coverage/CMS-status projection. Sources and private snapshots close before these
detached observations are returned. No editable signed document is created and no
ordinary signed import/rewrite refusal is lifted.

## Journeys

There are 26 fixed allowlisted journeys:

- `unsigned`, `unsigned-null`: no stored signature value; empty zero-area widgets.
- `whole-current`, `direct-signature`, `empty-contents`, `unknown-subfilter`:
  complete physical source ranges excluding the authored direct Contents token;
  dictionary ownership/value shape differs. Even complete coverage is not CMS.
- `partial-prefix`, `extra-gap`, `overlap`, `out-of-file`, `odd-range`,
  `wrong-contents`: intentionally distinct supplied ranges. No range repair,
  sorting or guessed signature-value selection occurs in the sample.
- `previous-revision`, `removed-field`, `replaced-signature`,
  `stale-range-replacement`, `two-signatures`: actual incremental definitions/xrefs,
  including removed historical references and ranges pointing to an old value.
- `catalog-docmdp`, `catalog-usage-rights`: referenced catalog permission facts;
  transforms are inventoried without accepting their rights or modifications.
- `unreferenced`: an unreferenced signature-like object lies outside the explicit
  referenced-field/catalog-permissions scope; no forensic-absence claim.
- `trailing-whitespace`: three later whitespace bytes are not added to a prior
  supplied range. `seekable-snapshot`: the same simple source through a seekable
  original stream, still requiring one private snapshot per inspection.
- `encrypted-user`, `encrypted-owner`: unchanged original I55 R6 reader source,
  authenticated with the fixed teaching User/Owner. These have empty signature
  inventory and do **not** demonstrate encrypted signature Contents-role handling.
- `encrypted-signature-user`, `encrypted-signature-owner`: a legitimately authored
  incremental revision adds an unnamed signature field, AcroForm and updated
  Catalog to the unchanged original R6 prefix. The original writer supplies actual
  object numbers, previous xref, Catalog entries and ID. The append records its own
  offsets and range slots, retains Encrypt/Info/ID, and adds only names/numbers plus
  exempt direct hexadecimal signature Contents. No original byte is patched, no
  ordinary string needs a new encryption key, and no parser/scanner is introduced.
  User and Owner authentication consume the actual Contents security role; inert
  Contents still establishes no CMS integrity.

All original signature values contain the inert bytes `INVENTORY-ONLY` (or an
explicitly empty Contents), not CMS. The source writer records its own fixed-width
range offsets; it is neither a PDF parser nor a crypto backend. Recipe names are
construction facts, never assertions about observed inspector output. Inputs are
downloaded only as fixed teaching sources. Stored names/dates are untrusted claims.

Encrypted fixture credentials are public `sample-user` and `sample-owner`, never
read from a query, report, filename or host secret. The reused deterministic fixture
is unsuitable for real confidentiality and is not a production encrypted writer.
The two appended-signature journeys exercise encrypted signature-role inventory;
they do not establish interoperability or cryptographic validity. Construction and
inspection remain unexecuted during implementation, and empty-inventory recipes
alone must not be read as evidence of Contents-role handling.

## Ownership, bounds and controls

Private memory scratch factories implement matching sync/async leases. They grant
at most 64KiB, cannot discover host paths or spill to disk, and erase owned backing
arrays on disposal. Source streams borrow only the sample-owned fixture array;
the outer request clears that array after both operations. Async sources refuse
sync reads/disposal and return at most 37 bytes/read; async scratch refuses sync
byte I/O/disposal. Report facts distinguish library closure from final fallback
cleanup. The source download awaits its response write before wiping its buffer.
All handlers use the existing shared admission slot with immediate 429, no queue,
`no-store`, `nosniff` and request cancellation.

Each source/snapshot is capped at 64KiB. Inspector limits: 8 revisions, 64 signatures,
128 field nodes, 8 range pairs, Contents 256 bytes/value and 4096 bytes aggregate,
storage 16MiB, work 10 million. R6 journeys permit 200 million work per operation;
reader lifetime work is 500 million. Reader storage 16MiB, 128 objects and 2 pages
remain bounded. Operation deadline 30 seconds; whole report 90 seconds. These are
finite admissions, not measured performance or forced provider preemption.

Seventeen controls cover `MaxInputBytes`, `MaxScratchBytes`, `MaxRevisions`,
`MaxSignatures`, `MaxFieldNodes`, `MaxByteRangePairs`, `MaxContentsBytes`,
`MaxAggregateContentsBytes`, `MaxAccountedStorageBytes`, `MaxWorkPerOperation`,
original pre-cancellation, invalid limit, missing factory, async factory matching,
nonempty scratch and wrong/missing credentials. Only exact Inspect/InspectAsync
PDF-080 limit errors, agreed argument parameters, original-token cancellation or
exact PDF-050 password failures are caught. Unrelated failures propagate. The
sync-only-factory control succeeds when the selected request is synchronous.

CMS remains `NotEvaluated` for every row, including `WholeRevisionExceptContents`.
Trust, revocation, trusted time and permitted changes also remain `NotEvaluated`.
No network, certificate store, private key, signer provider or hidden crypto
verification is introduced. Independent source/range/security/interoperability
verification and I57 release evidence remain deferred.
