# Explicit offline CRL evidence

`/security/signature-revocation` is **implemented — verification deferred**.
The complete I61-02 path is integrated. No certificate/CRL/PDF generation,
cryptography, Verify call, request, build or automated check ran during this work.

The actual API is `PdfSignatureVerifier.Verify`/`VerifyAsync`, with explicit
`TrustAnchors`, `EvaluationTime` and nullable `Trust.Revocation`. Evidence is opaque
`PdfSignatureRevocationEvidence(Crl, DER)`, never a caller-supplied trusted status.
The default null policy still reports NotEvaluated. This page selects CRLs only;
[offline OCSP](signature-ocsp.md) has separate consumers in the same package.
No network/provider option is activated by either offline profile.

## Fixed teaching inputs

Twenty-eight allowlisted journeys:

- `complete-empty`, `complete-unrelated`: complete CRLs with no entries or two
  nonmatching serials. These are not assertions of document acceptance.
- `leaf-revoked`, `certificate-hold`, `future-revocation`, `stale`, `future`,
  `missing`: distinct signed assertions, freshness and absence.
- `wrong-issuer`, `wrong-aki`, `issuer-no-crlsign`, `tampered-signature`: issuer
  Name, AKI, key-usage and signature binding; no name-display guessing.
- `delta`, `indirect`, `scoped`, `remove-from-crl`, `unknown-critical`: retained
  unsupported CRL profiles. `duplicate-serial` and `malformed-der` exercise actual
  untrusted artifact findings rather than successful validation or a thrown-test
  substitute.
- `duplicate-artifacts`, `conflicting-evidence`, `stale-revoked-conflict`:
  byte-identical evidence and distinct assertions, without newest-wins inference.
- `missing-next-update`, `missing-crl-number`: selected complete-profile facts
  are absent; no default completeness is invented.
- `chain-complete`, `chain-missing-intermediate-crl`, `intermediate-revoked`:
  signer/intermediate/root paths require CRLs for both non-anchor targets.
- `default-not-evaluated`: explicit path policy with null Revocation.

Each request uses original BCL RSA-2048 teaching keys, leaf and explicit CA
certificates. The existing `CreateSourceWithCertificate` producer creates the
native signed PDF; there is no second PDF serializer. Original DER CRLs use BCL
`AsnWriter` and RSA/SHA-256 signatures, following
[RFC5280 section5](https://www.rfc-editor.org/rfc/rfc5280.html#section-5).
CA SKI bytes become keyIdentifier-only AKI; actual encoded issuer Names are reused.
No private key is exported/persisted. Keys/certificate handles dispose before
verification. These self-authored inputs are not external interoperability proof.

Each report includes one independent no-revocation-policy observation and two
requested observations. The default recipe keeps all three unrequested. Actual
per-target/artifact reports preserve authentication, applicability, assertion,
freshness, policy expiry, revocation time and typed reasons. Reports remain usable
after source/scratch closure and caller DER retirement. Recipe names describe
construction, not substituted expected outcomes.

## Interpretation and limits

Evaluation time is caller-supplied `2026-01-01T00:00:00Z`; maximum age seven days,
clock skew zero. A supplied CMS/PDF time never supplies this policy time.
NoRevocationReported means only authenticated applicable evidence at that time.
Every selected non-anchor certificate uses its actual next issuer; anchors are
excluded. Missing, stale, future, unsupported or unauthenticated evidence cannot
establish nonrevocation. Integrity, path trust, coverage/later bytes, revocation,
trusted time and permitted modifications remain independent. TrustedTime and
PermittedChanges remain NotEvaluated.

Finite sample caps: source/scratch 64KiB; eight artifacts/eight targets;
8192 bytes per CRL/32768 aggregate evidence; 16 entries; 32 extensions; eight
revocation public-key checks. Reader and verifier storage are each 32MiB with
50 million work and 30-second deadlines. Existing CMS/certificate/ASN.1 limits
also apply (depth32, nodes32768). The whole request has 180 seconds. Operation
counters are shared inside each Verify call, not renewed per artifact/target.
The three demo calls are separate public operations, not one combined guard.

Sixteen controls cover seven new caps, existing ASN.1 depth/nodes, work/storage,
invalid age/skew/limits, missing policy time and original-token cancellation.
Setup precedes catches. Only exact Verify/VerifyAsync PDF-080 limits, agreed
`options` argument failures or original cancellation are caught; unrelated
failures propagate. Each control follows with an independent actual retry.

Inputs borrow fixed caller-owned arrays. Strict async sources return at most
37 bytes/read and reject sync reads/disposal. Matching private scratch grants are
bounded memory only, with actual async I/O/disposal and wiping on retirement.
Caller buffers retire after all observations; no report returns DER. Shared
admission is immediate/no queue (429 when occupied), with no-store/nosniff headers.
No URLs/uploads, host paths, certificate stores, platform revocation caches,
AIA/CRLDP chasing, provider callbacks or hidden I/O are used.

The selected profile is complete direct-issuer v2 CRLs with exact issuer/AKI-SKI,
cRLSign, number and nextUpdate requirements. OCSP, provider transport, broader
algorithms/naming, delta/indirect/scoped CRLs, timestamps, modification acceptance
and archival evidence remain future work. Independent validation, resource
measurements and release evidence remain deferred.
