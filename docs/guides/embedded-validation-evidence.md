# Embedded validation evidence

`/security/validation-evidence` is **implemented — verification deferred**. No source/certificate/evidence generation, crypto,
Verify/HTTP call, build or check ran during implementation.

The actual opt-in is `PdfSignatureVerificationOptions.EmbeddedEvidence`, with
IncludeHistoricalStores, UseCertificatesAsIntermediates, UseForRevocation and
positive `PdfEmbeddedValidationEvidenceLimits`. Null performs no new evidence
acquisition. This sample returns the real detached EmbeddedEvidence report and
I58/I61 signature/path/revocation findings; no expected status is substituted.

## Twenty-eight original sources

- `global-crl`, `global-ocsp`, `both-global`: corresponding DSS arrays, with
  independently authenticated explicit-policy consumers.
- `vri-padded`, `vri-trimmed`, `vri-lowercase`, `vri-unknown`, `vri-foreign`,
  `vri-wrong-kind`: complete padded Contents identifier and deliberate binding,
  spelling/membership/kind variants. A global independently eligible artifact may
  still contribute even when its VRI association is unusable.
- `shared-refs`: repeated physical references and two VRI names (one selected,
  one unrelated), preserving occurrences rather than pretending every key binds.
- `chain-intermediate`: intermediate certificate plus issuer CRLs for both
  non-anchor targets. `embedded-root-no-trust` passes Trust=null: stored roots
  do not opt into path acceptance or replace an explicit caller anchor.
- `historical-removed`, `historical-replaced`: real later Catalog/DSS/stream
  definitions and linked xrefs. `defined-before-reference` creates streams one
  update before placing them in DSS; physical definition and first membership
  are separate. No earlier membership/time is inferred from object offsets.
  With history omitted, FirstReferencedRevision may be null for older definitions;
  EarliestSelectedReferenceRevision remains the observed selected-view fact.
- `ambiguous-definitions`: a distinct later Sig definition repeats the complete
  old Contents and ranges. It is intentionally not a new valid signature; actual
  historical binding/coverage findings remain visible.
- `malformed-der`, `flate-evidence`, `unsupported-filter`, `external-locator`,
  `arrays-wrong-shape`: bounded DER/transport/shape variants. No locator is fetched.
  Acquisition reports UnsupportedFilter, ExternalDataUnsupported and
  InvalidArrayShape for those exact variants; malformed PDF grammar/references,
  I/O, cancellation, quotas, security and cleanup failures still propagate.
- `ts-presence`: an inert empty ASN.1 sequence in an indirect TS stream, not a
  functioning timestamp or authenticated existence proof. TU is an untrusted claim.
- `missing-extension`, `other-extension`: selected profile declaration variants;
  no general PDF2 admission or parser bypass is enabled by the sample.
- `current-only`, `certificates-disabled`, `revocation-disabled`, `default-null`:
  functioning view/material option switches. Current-only uses a removed latest
  DSS; default-null retains explicit inventory-only comparison but leaves the two
  selected calls unrequested.

The existing original CMS producer supplies owned immutable construction facts:
Root/Info/signature IDs, next object, xref, Catalog entries and exact Contents
extent/value. Optional callbacks preserve all older fixture defaults. The existing
OCSP teaching factory reuses matching request-owned issuer/certificate/evidence
authoring. Keys/certificates dispose before Verify receives the finished source.
Only a bounded original incremental suffix is added: fixed typed object/stream
identities, explicit lengths, linked xrefs and updated Catalog; no parsing/scanning,
byte replacement or guessed original IDs. This is not a production append backend.

VRI lookup uses BCL SHA-1 over the full decoded Contents including8192 reserved
bytes and zero padding, never delimiters/ASCII hex or trimmed CMS. This is a
protocol identifier, not integrity crypto or a workflow manifest. The normal
later Catalog declares ESIC BaseVersion1.7 ExtensionLevel1 for the selected DSS
profile, following [ETSI EN319142-1 V1.2.1 clause5.6](https://www.etsi.org/deliver/etsi_en/319100_319199/31914201/01.02.01_60/en_31914201v010201p.pdf).

## Policy, chronology and ownership

Four independent Verify/VerifyAsync calls compare no opt-in, explicit inventory
with Trust=null, and two selected calls. Explicit trust always supplies the caller
anchor and fixed policy time2026-01-01T00:00:00Z. Embedded certificates are only
untrusted intermediates; CRL/OCSP bytes enter existing authentication/freshness/
conflict policy only when requested. Evidence storage, association, authentication,
path trust, byte coverage and accepted modifications remain separate. Later DSS
membership and TU/TS do not establish historical availability, a trusted time or
PAdES level. Timestamp/output/renewal and PAdES profiles remain later I62 work.

Reports remain detached after input/scratch closure and caller PDF/anchor/padded
Contents/evidence retirement. No raw DER/private keys/provider/parser/source
handles escape. Shared strict transport is reused read-only: async reads at most
37bytes/call, rejects sync reads/disposal and uses matching private bounded memory
scratch with real async I/O/disposal and wiping. Four calls are distinct public
operations; budgets are shared internally, not renewed per artifact/store.

Sample caps: source/scratch64KiB, stores8/VRI8/artifacts16, cert/CRL/TS8KiB each,
OCSP16KiB, decoded aggregate64KiB, references128, depth16, VRI identifier work64KiB.
Existing reader/verifier limits remain32MiB storage,50million work,30s per operation;
the whole request has180s. Sixteen controls isolate all eleven MaxEmbedded limits,
work/storage, invalid options, missing explicit time and original cancellation.
Setup precedes exact Verify/VerifyAsync PDF-080/`options`/original-token catches
and an independent retry. Fatal source/I/O/cancel/limits cannot become successful
complete evidence. Cooperative timing is not measured/preemptive performance.

The shared gate returns429 immediately/noqueue, with no-store/nosniff. No uploads,
URLs/network, host paths, machine trust/revocation stores or caller query keys are
used. Existing ordinary signed Open/import/rewrite refusals remain unchanged.
Self-authored teaching evidence does not establish interoperability; independent
security/resource/chronology validation and release evidence remain deferred.
