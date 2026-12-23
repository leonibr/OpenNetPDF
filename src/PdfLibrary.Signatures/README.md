# PDF signature integrity

I62-02 adds opt-in DocumentTimestamps: original guarded ByteRanges hash once for
TSTInfo imprint comparison, existing I60 token integrity, explicit TSA purpose and
caller/claimed-time path/status policy, and actual covered-view membership/physical
extent evidence seals. Default null stays unchanged; bounded existence requires
explicit accepted policy/time/accuracy/path/status. No original request freshness,
creation, PAdES or modification acceptance is implied. Unproven compressed objects
cannot establish seals. [29 journeys/13 controls](../../docs/implementation/examples/document-timestamps.md)
are integrated — verification deferred; no token/crypto/Verify/check execution.

I62-01 adds opt-in EmbeddedEvidence with historical DSS/VRI acquisition, physical
definitions/first selected membership, full padded-Contents protocol identifiers
and actual explicit I61 certificate/revocation consumption in the same guarded
operation. Default null decodes no DSS. Embedded certificates are untrusted
intermediates; current-only inspection cannot infer earliest-ever membership.
Timestamp authentication, PAdES and trusted existence remain unevaluated.
[28 journeys/16 controls](../../docs/implementation/examples/embedded-validation-evidence.md)
are integrated — verification deferred; no source/crypto/Verify/check execution.

I60-02 adds explicit Timestamp signing providers and opt-in TimestampVerification:
actual RFC3161 nonce/imprint/policy binding, TSA certificate ESS/EKU/token integrity,
unsigned embedding and repeated final-candidate consumption use shared budgets.
Timestamp defaults remain null; trusted time and TSA path stay NotEvaluated.
[10 journeys/25 controls](../../docs/implementation/examples/signature-timestamps.md)
use ephemeral teaching identities. Implemented — verification deferred; no token/
provider/crypto/Sign/Verify/check execution. Multiple/nested tokens, unsupported
algorithms/critical extensions and broader archival/PAdES profiles are not admitted.

I60-01 adds explicit PreserveApprovalSignatures while RequireNone remains default.
Every required prior retains supported integrity, own-revision coverage and exact
uninterrupted field/signature binding before provider invocation and in the final
candidate. Detached prior/prefix facts are not permitted-change acceptance. See
[8 journeys/16 controls](../../docs/implementation/examples/multiple-signatures.md).
I61-03 adds explicit offline BasicOCSP with exact CertID/responder binding,
issuer/delegated authorization, selected issuer path checks at both policy instants,
responder nocheck or issuer CRL and shared CRL/OCSP target/conflict findings. See
[39 journeys/18 controls](../../docs/implementation/examples/signature-ocsp.md).
Both are implemented — verification deferred; no source/cert/crypto/Sign/Verify/
provider/check execution. I61-04 explicit host providers are implemented — verification deferred: matching sync/async callbacks, bounded response copying and actual nonce-bound OCSP requests share the policy budget. See [16 journeys/17 controls](../../docs/implementation/examples/signature-revocation-provider.md). No URL dispatch or retry to override signed status; callback failures propagate. Document archival timestamps and trusted-time acceptance remain separate.

I59-01 adds `PdfSignatureSigner.Sign/SignAsync` for a first approval in an existing
unsigned field of clear PDF1.7, selected SHA-256/RSA2048–4096/exponent65537. Provider
keys stay with the host. Typed append and producer-recorded ranges/hex reservation
preserve the original prefix; provider-result and final staged-candidate integrity/
coverage are checked in the same guarded budget before destination output. Source/
scratch failure returns no success; destination-only close failure can report
CleanupFailed, and final I/O can leave a prefix. Existing I58 caps still bind,
including1MiB Contents,256KiB/certificate; signing text caps4096 UTF-16 code units.
See [8 journeys/30 controls](../../docs/implementation/examples/signature-signing.md).
Implemented — verification deferred; no signing/crypto/output/check execution ran.

I61-02 adds opt-in `Trust.Revocation` for explicitly supplied complete direct-issuer
CRLs. Typed findings cover every non-anchor path target, actual issuer/AKI/SKI/
cRLSign and RSA-SHA2 authentication, policy freshness, missing/unknown evidence,
revoked assertions and conflicts. Null retains NotEvaluated; offline OCSP has the
separate explicit kind above, and no provider/network/cache lookup is selected.
See [28 journeys/16 controls](../../docs/implementation/examples/signature-revocation.md).
Implemented — verification deferred; no generation, crypto or consumer checks ran.

See the shared [22-journey/15-control integrity demo and usage guide](../../docs/implementation/examples/signature-integrity.md)
and Core's [26-journey/17-control inventory guide](../../docs/implementation/examples/signature-inventory.md).
I61-01 adds optional explicit anchors/caller-time path policy with
[16 journeys/12 controls](../../docs/implementation/examples/signature-trust.md).
These selected deliveries are implemented — verification deferred. Selected
external-provider signing has its own scope; default verification keeps trust
unevaluated and path evaluation does not establish revocation or modification policy.

`PdfLibrary.Signatures` targets .NET 10 and references Core only. Its
`PdfSignatureVerifier.Verify` and `VerifyAsync` acquire a fresh private snapshot
through Core's signature guard, then check selected detached CMS integrity against
the original physical PDF byte ranges. Supply the matching explicit scratch
factory through `PdfOpenOptions`; there is no implicit host disk access.

The closed profile is `adbe.pkcs7.detached`, DER SignedData with detached id-data,
SHA-256/384/512, and RSA PKCS#1 v1.5 public keys of 2048–8192 bits (positive odd
exponent, at most 1024 bytes and smaller than the modulus). Exact embedded
issuer/serial or subject-key-identifier facts select the certificate. Identical
certificate copies may coalesce; distinct matches remain ambiguous. Signed
attributes are hashed in their exact DER SET encoding after their message digest
is compared with the PDF-range digest. No private keys, trust stores, chain
building, network, revocation, trusted time, or permitted-change evaluation is
performed by default. Explicit Trust options select bounded native path evaluation
with supplied roots/time, no AIA/revocation downloads and exact returned-material
admission. Read each signer's typed Trust report; aggregate Trust strings remain
unevaluated. Certificate display names are untrusted claims.

The detached report separates inventory/coverage from per-signature and per-signer
integrity. Partial coverage can verify cryptographically while remaining partial.
`AllSignersVerified` requires every parsed signer to verify; it is not document
acceptance, authenticity, trust, or approval of later revisions. Core inventory's
CMS field remains `NotEvaluated`; actual CMS results are in the verifier report.
Unsupported algorithms, BER-only containers, subfilters, and rare universal ASN.1
attribute types without a BCL canonical-form validator return `UnsupportedProfile`.
Common validated unknown attributes remain covered but semantically unevaluated.

`PdfSignatureVerificationOptions` composes source inspection limits with finite
CMS signer/certificate/ASN.1/attribute/hash/storage/work limits and a deadline.
Repeated signature ranges and every active digest count toward aggregate hashed
bytes. Hashing is incremental, with no whole-document digest buffer. Provider
calls use bounded public inputs and conservative admission allowances; their
internal native allocation and runtime are not exactly observable or forcibly
preemptible. Deadline/cancellation checkpoints surround those calls. Owned digest
and attribute scratch is wiped; certificate/key/hash handles are disposed. Source
and scratch cleanup completes before a result is returned.

Implementation is authored with verification deferred. No build, cryptographic
execution, fixture generation, or product checks were run for this implementation.
