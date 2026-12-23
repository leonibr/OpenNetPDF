# Explicit offline OCSP evidence

`/security/signature-ocsp` is **implemented — verification deferred**.
The whole I61-03 implementation is integrated. No source/certificate/OCSP/CRL
generation, signing, Verify call, HTTP request, build or check ran during this work.

The actual API remains `PdfSignatureVerifier.Verify`/`VerifyAsync` with explicit
anchors/evaluation time and `Trust.Revocation.Evidence` containing opaque `Ocsp`
or `Crl` DER. New functioning options are `MaxOcspAge`, `MaxOcspBytes` and
`MaxOcspResponses`. No provider or nonce challenge is configured. Null Revocation
retains NotEvaluated; protocol success is not authentication or trusted time.

## Thirty-nine fixed journeys

- `issuer-name`, `issuer-key`, `certid-sha1`: exact Name/key/serial binding and both
  ResponderID forms. SHA-1 is used only for protocol identifiers in admitted cases.
- `signature-sha384`, `signature-sha512`: selected SHA2/RSA evidence signatures;
  ordinary sources use SHA-256. `unsupported-signature` deliberately supplies a
  real BCL SHA-1/RSA signature for the closed-profile finding, never an approved
  fallback algorithm.
- `revoked`, `unknown`, `future-revocation`, `no-next-update`, `stale`, `future`,
  `produced-future`, `produced-before-this`: distinct status/time facts; missing
  nextUpdate uses the explicit policy maximum age, not a fabricated native date.
- `wrong-name-hash`, `wrong-key-hash`, `wrong-serial`, `wrong-responder`, `tampered`:
  binding/signature inputs vary independently. `duplicate-matching` has two target
  responses; `two-responses` has one unrelated and one matching response.
- `duplicate-certs`, `ambiguous-responder`: identical embedded DER versus two
  separately issued certificates with the same responder key/Name. No first-cert
  preference is supplied by the sample.
- `unknown-critical`, `malformed-der`, `try-later`: complete untrusted-artifact and
  protocol-status processing, without turning findings into successful policy.
- `delegated-nocheck`, `delegated-crl`, `delegated-missing-crl`,
  `delegated-revoked`, `delegated-wrong-eku`, `delegated-wrong-usage`,
  `delegated-expired`, `delegated-wrong-issuer`: actual issuer/path/EKU/usage/time
  and responder revocation/exemption inputs. No recursive OCSP authorization.
- `conflicting-ocsp`, `mixed-crl-conflict`: distinct authenticated assertions,
  without newest-wins or evidence-order preference.
- `chain-complete`, `chain-missing`: both non-anchor targets in a three-certificate
  path, with the intermediate's own status evidence present or absent.
- `default-not-evaluated`: explicit path policy, null revocation policy.

All sources are original bounded request-time BCL RSA/AsnWriter teaching data.
The existing `SignatureIntegritySample.CreateSourceWithCertificate` produces the
signed PDF; no second PDF writer/parser or custom cryptographic primitive is
introduced. DER follows [RFC6960 section4.2.1](https://www.rfc-editor.org/rfc/rfc6960.html#section-4.2.1);
CRLs use [RFC5280 section5](https://www.rfc-editor.org/rfc/rfc5280.html#section-5).
CertID hashes actual issuer Name and public-key BITSTRING contents, and byKey is
the SHA-1 protocol key identifier. Keys are never exported/persisted; all crypto
handles close before verification receives the caller-owned PDF/public DER.

Each journey makes one unrequested baseline and two independent requested
observations, then retires caller arrays before returning the detached reports.
The default recipe retains null for all three. Actual reports expose artifact
Kind, ProducedAt, PolicyDerivedExpiry, responder authorization/revocation/evidence
indices, applicability, freshness and target findings. A responder-revoking CRL
may independently be a usable complete leaf CRL; inspect the OCSP artifact's
responder result rather than inferring the aggregate leaf status from a recipe.

## Bounds, transport and interpretation

Caller policy time is fixed `2026-01-01T00:00:00Z`; OCSP maximum age24h, CRL7days,
clock skew0. No PDF/CMS timestamp supplies policy time. NoRevocationReported is
only a supplied authenticated applicable assertion; it does not prove issuance,
signature existence at T or document acceptance. Integrity, coverage/later bytes,
explicit path, revocation, trusted time and permitted changes remain distinct.

Source/scratch caps64KiB; OCSP16KiB/CRL8KiB/aggregate evidence64KiB; artifacts8,
targets8, responses16, CRL entries16, extensions32 and public-key checks16. Existing
certificate/ASN.1/hash/path/work/storage caps are shared inside each operation,
not renewed per target or artifact. Verifier storage32MiB/work50million/depth32/
nodes32768; operation deadline30s, whole three-observation request180s. These are
cooperative limits, not measured timing/native-allocation claims.

Eighteen controls exercise OCSP bytes/responses; shared artifact/target/aggregate/
extension/public-key limits; certificate count/per-certificate/aggregate bytes;
ASN.1 depth/nodes; work/storage; invalid OCSP age/skew/limits; and original-token
cancellation. Setup precedes exact Verify/VerifyAsync PDF-080 limit catches or
agreed `options` argument/cancellation catches. Independent retry returns actual
findings; unrelated failures propagate. Malformed or unsupported artifacts remain
reported data, never broad swallowed exceptions.

Strict input/scratch transport reuses the existing internal inventory helpers,
read-only. Async source returns at most37bytes/read and rejects sync reads/disposal;
matching bounded private scratch rejects sync byte I/O/disposal and wipes on
retirement. Reports include actual closure/call facts, no raw DER. Shared Web
admission is immediate/noqueue with429/no-store/nosniff. No uploads, URLs, host
paths, network, machine trust/revocation cache, provider request or nonce binding
claim is added. Broader profiles, providers, timestamps, permitted changes and
archival evidence remain future work; external interoperability and release
evidence remain deferred.
