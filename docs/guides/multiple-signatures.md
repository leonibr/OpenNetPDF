# Successive approval signatures

Status: **implemented — verification deferred**. The shared route
`/signatures/multiple` contains eight authored journeys/sixteen controls using the
actual signing and public verification APIs. No source/key/certificate generation,
signing, verification, provider/HTTP operation or automated check ran.

`PdfSignatureSigningOptions.ExistingSignatures` defaults to RequireNone, retaining
the earlier signed-input refusal. PreserveApprovalSignatures explicitly authorizes
one more selected approval append in another existing unsigned field. Every prior
required signature must have supported CMS integrity and complete coverage of its
own parser-proven revision except its direct Contents gap. Current whole coverage
of an older signature is generally false. Removed/rebound/ambiguous fields,
unsupported/partial prior profiles, certification/usage rights/MDP transforms and
unevaluated field seed/Lock constraints cannot be ignored to obtain a successful
new signature. Ordinary signed Open/import/edit/rewrite restrictions remain.

```csharp
var report = await PdfSignatureSigner.SignAsync(signedSource, destination,
    new PdfSignatureSigningOptions {
        FieldName = "Approval2",
        SigningCertificate = publicCertificateDer,
        ExistingSignatures = PdfExistingSignatureSigningPolicy.PreserveApprovalSignatures,
        AsyncScratchFactory = boundedExclusiveScratch
    }, signHashAsync, openOptions, token);
// Inspect report.PriorSignatures and its coverage/identity/integrity dimensions.
// OriginalPrefixPreserved does not accept the meaning of later modifications.
```

The original provider-held RSA/SHA256, reservation, exact typed append, immutable
prefix and output contracts remain. Prior and final acquisition/hashing/CMS work
share the same operation budget, counters and deadline; no pool is renewed per
signature. `MaxSigningPriorSignatures` defaults16 and stays positive. The final
staged candidate must retain the required prior facts and add the intended new
whole-current signature before caller output. Final I/O can still leave a prefix.

Detached reports add ExistingSignatures, PriorSignatures, PreservedPrefixBytes and
OriginalPrefixPreserved. Each prior includes source/final signature and field
identity, source/final field identity and coverage, signer integrity, byte ranges,
source/final covered revision, covered end, source/final current-whole coverage
and later bytes. Trust, revocation, trusted time and
permitted changes remain NotEvaluated; no aggregate all-purpose validity flag.

Journeys: native-two, native-three, authored-two, hierarchy-two, nonseekable-two,
leave-open-two, distinct-providers and reversed-fields. The existing native source
writer now produces two/three unsigned fields using its own object/xref offsets;
the public builder creates the authored fields. Existing native vector AP is
retained; extra fields are widgetless. No second PDF serializer/parser or new
visible signing identity is introduced. Each stage independently signs the previous
output and then invokes public I58 verification after its signing transports close.
Original request-owned keys/certificates are disposed and provider response arrays
wiped; final output bytes remain owned only through the awaited download.

Controls: default-policy, prior-cap, invalid-policy, already-signed-target,
prior-partial, prior-unsupported, prior-tampered, provider-key, provider-size,
provider-throw, provider-cancel, pre-cancel, destination-prefix,
destination-dispose, output-cap and work-cap. The prior cap prepares two actual
approvals before requesting a third with a ceiling of1. Negative prior sources
reuse the original CMS producer with a real extra unsigned Approval2 field:
their prior content is actually signed, has a deliberate extra coverage gap,
unsupported subfilter or tampered covered byte. No inert CMS or synthetic success
substitutes for the product's observations. A separate verification afterward
observes retained input facts even when those include a genuine integrity failure.

The shared first-approval sample transport is reused with optional field/policy
arguments; its existing default callers keep RequireNone. All source/scratch/output
buffers cap64KiB and the Contents reservation8KiB. Public multiple-stage inspection
caps historical references64, aggregate Contents256KiB, certificates32, hashed
bytes2MiB; other existing verification limits remain. Signing has at most16 priors,
four supplied certificates/16KiB aggregate DER, CMS16KiB,64 revision objects,
references4096, depth32, storage32MiB and work100million, min-composed with tighter
source/verification ceilings. Library deadlines30s within request180s; native
providers remain cooperatively bounded. No measured gain or performance claim.

HTTP selects fixed recipe/control names only, shares the existing single admission
slot with immediate429/no queue, sets no-store/nosniff and awaits downloads before
clearing buffers. Strict async sources/scratch/destinations refuse sync byte
I/O/disposal. No user-supplied key, upload, path, URL or certificate resolver.

Deferred: independent old/new bytes/fields/AP/identity/ranges/CMS, historical
removal/rebinding/policy/tamper/profile cases, actual cumulative counters and
provider/async/cancel/cleanup/prefix failures, interoperable successive approvals
and CPU/peak memory. Selected signature timestamps have their separate
[I60-02 consumer](signature-timestamps.md); document archival timestamps, encrypted
signing, new field/artwork authoring, certification and modification-policy
acceptance retain their remaining roadmap scope.
