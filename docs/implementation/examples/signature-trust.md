# Explicit certificate-path policy

Status: **implemented — verification deferred** for I61-01's selected
path-only outcome. `/security/signature-trust` is part of the existing shared Web
sample. Sixteen journeys/twelve controls are authored consumers, without source,
certificate, CMS, native provider, verification, HTTP or check execution.

`PdfSignatureVerificationOptions.Trust` is optional and null by default. Opt-in
requires explicit DER anchors and an explicit EvaluationTime. Missing time/anchors
is an argument failure; PDF M, CMS signingTime and the machine clock do not supply
the missing policy. Mutable caller DER is copied under the live verification
budget; the same guarded source snapshot and operation cover integrity and trust.

```csharp
var options = new PdfSignatureVerificationOptions {
    Trust = new PdfSignatureTrustOptions {
        TrustAnchors = [approvedRootDer],
        IntermediateCertificates = suppliedIntermediateDers,
        EvaluationTime = policyInstant
    }
};
// Use the same explicit matching scratch/source options as the integrity guide.
var report = await PdfSignatureVerifier.VerifyAsync(source, openOptions, options, token);
// Read each verified signer's Trust report alongside CMS and coverage findings.
```

The initial policy selects bounded DER RSA certificates with SHA-256/384/512 RSA
PKCS#1 signatures. A BCL X509Chain uses CustomRootTrust, explicit supplied time,
NoFlag, disabled AIA downloads and NoCheck revocation. Its success alone is not
enough: actual returned material must match the copied leaf/supplied/embedded DER
and end at an explicit anchor. Unknown material and unsupported key/algorithm
profiles never cause a weaker fallback or unbounded alternate-path search.
Unsupported supplied/embedded candidate material can conservatively refuse the
initial profile even if an unused supported alternative might exist. Platform
chain selection can differ; this API does not promise deterministic cross-host
paths or prove that no other path exists.

Per signer, `Trust` reports PathStatus, caller EvaluationTime, actual PathLength,
ExplicitAnchorIndex when established, bounded typed StatusFlags and DiagnosticReason.
Only actual Verified CMS signers are eligible; integrity failures remain
NotEvaluated prerequisites. The report's aggregate Trust strings intentionally
remain NotEvaluated; they are not shorthand for every path result or acceptance.
Coverage, later bytes and permitted-change policy are independent facts.

Sources use request-owned RSA2048 roots/leaves and, where selected, an RSA2048
intermediate. Leaf validity is2025–2030, root2020–2040, intermediate2021–2038.
Evaluation is fixed caller input2026,2031 for expired-leaf or2024 for future-leaf.
These dates do not establish trusted time. Wrong-root uses another original key.
The non-CA intermediate has valid signature arithmetic but conflicting CA/usage
constraints; construction uses the BCL explicit issuer generator so it can supply
that intentionally invalid policy input. Unsupported-certificate-algorithm uses
an actual ECDSA-P256 issuer and RSA2048 CMS signer, outside the selected RSA path
profile. All keys/certificate handles dispose before public verification begins;
no private key is exported or persisted. Public source/DER buffers clear afterward.

Journeys: explicit-root; supplied-intermediate; embedded-intermediate;
missing-intermediate; wrong-root; expired-leaf; future-leaf; invalid-leaf-usage;
invalid-ca-constraints; default-no-trust; partial-coverage; invalid-integrity;
duplicate-anchors; duplicate-intermediates; two-signers;
unsupported-certificate-algorithm. Every journey first verifies without trust,
then performs two independent selected calls. No expected result is substituted
for actual product findings. Signature integrity's original producer is reused;
the sample adds no second PDF serializer or parser.

Controls select actual anchor/intermediate/path/certificate/chain-build/work/storage
limits, missing time, empty roots, invalid limits and original cancellation, then
retry with the normal policy. Sources/scratch cap64KiB; verification objects128,
revisions8, signatures32, field nodes128 and range pairs8. CMS caps: four signers,
eight certificates/8KiB each/64KiB aggregate, ASN.1 depth32/nodes32768,
attributes32/signedAttrs8KiB, hashed bytes1MiB, accounted storage32MiB and
work50million. Trust requests at most four roots/four intermediates/path depth6,
certificates8KiB/aggregate64KiB and eight native builds. These ceilings share
underlying operation allowances rather than renewing them. Library deadline30s,
whole-request token90s; provider work is cooperative and not forcibly preemptible.
Strict matching sync/async source/scratch disposal and actual I/O counters are
reused from inventory. Request admission is the existing single slot/no queue;
JSON is no-store/nosniff with fixed recipes and no uploads, paths or remote URLs.

Revocation, trusted signing time, DocMDP/FieldMDP permitted changes and PAdES
acceptance remain NotEvaluated even if TrustedPathAtSuppliedTime is returned.
No CRL/OCSP/AIA network fetch, root installation or system-store mutation belongs
to this outcome. Selected [offline CRL evaluation](signature-revocation.md) uses
separate explicit options; other revocation and later evidence handling retain
I61/I62 scopes. Signed document editing/import/rewrite restrictions are unchanged.

Deferred: independent supported/unsupported certificate chains, critical extensions,
constraints/usage/algorithms/path selection, supplied-material identity and roots,
time boundaries, integrity prerequisites/coverage separation, every budget/provider/
async/cancel/cleanup boundary, cross-platform behavior and CPU/peak memory. No
generator or consumer was executed while authoring this delivery.

Primary platform policy references: [custom roots](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509chaintrustmode?view=net-10.0),
[explicit time](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy.verificationtimeignored?view=net-10.0),
[AIA download control](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.x509chainpolicy.disablecertificatedownloads?view=net-10.0).
