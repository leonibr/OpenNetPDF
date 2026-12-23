# Selected detached CMS integrity

Status: **implemented — verification deferred**. Core inventory and the
optional package are integrated. These authored Web consumers do not imply
that key/certificate generation, PDF construction, verification or checks ran.

The same shared Web application exposes `/security/signature-integrity`, alongside
the read-only `/security/signatures` inventory page. Twenty-two fixed journeys and
fifteen controls consume `PdfSignatureVerifier.Verify/VerifyAsync`. Source and
scratch close before detached findings are returned. No editable signed Open mode,
signing service or new permission override is introduced.

The optional `PdfLibrary.Signatures` project references only Core and the .NET 10
BCL. Core retains zero package references. The verifier acquires its immutable
source, historical inventory and exact physical range hashing through the guarded
Core bridge in one operation. It does not reopen the input or call a public
inspector recursively. An explicit matching sync/async scratch factory is required
even for a seekable caller stream; no input-sized allocation or disk is selected
implicitly by the library.

```csharp
// boundedScratch is a host-supplied IPdfAsyncScratchFactory returning a fresh,
// exclusive, readable/writable/seekable lease with an enforced capacity.
var report = await PdfSignatureVerifier.VerifyAsync(source,
    new PdfOpenOptions {
        AsyncScratchFactory = boundedScratch,
        MaxInputBytes = 64 * 1024 * 1024,
        MaxScratchBytes = 64 * 1024 * 1024,
        LeaveOpen = true
    },
    new PdfSignatureVerificationOptions {
        Inspection = new PdfSignatureInspectionOptions {
            MaxInputBytes = 64 * 1024 * 1024,
            MaxScratchBytes = 64 * 1024 * 1024
        },
        MaxHashedBytes = 256 * 1024 * 1024
    }, token);

// Inspect every signature and signer alongside Inventory's coverage facts.
// AllSignersVerified alone supplies no trust or modification-policy decision.
```

The selected CMS profile is DER ContentInfo/SignedData with detached id-data,
adbe.pkcs7.detached, SHA-256/384/512 and RSA PKCS#1 v1.5 keys2048–8192 bits.
Canonical structure, all bounded branches, certificate identifier binding and
signed attribute content-type/message-digest are checked before provider success
can establish integrity. Unknown attributes with supported canonical DER values
remain covered but semantically unevaluated. Rare universal ANY types lacking a
canonical-form validator return UnsupportedProfile; no general ASN.1 codec or
acceptance of unproven DER is implied. Padding must be zeros after exactly one
container. Results separate unsupported, malformed, unavailable/ambiguous
certificate, content-digest mismatch, signature mismatch and provider failure.

Every journey creates an original bounded native PDF with a direct hex Contents
reservation and producer-known fixed ByteRange slots. A request-owned RSA2048 key
and self-signed teaching certificate supply actual CMS; neither is persisted.
The certificate interval2025–2035 is teaching metadata, not a trusted clock or a
validity claim. Keys/certificate handles dispose; source, hash, signature and CMS
buffers clear after use. Only public findings enter JSON.

Journeys: detached-sha256/384/512; signed-attributes; wrong-attribute-tag;
wrong-message-digest; duplicate-message-digest; missing-content-type;
signature-tamper; pdf-tamper; nonzero-padding; second-container;
missing-certificate; duplicate-certificate; ambiguous-certificate;
unsupported-subfilter; partial-coverage; previous-revision; trailing-whitespace;
two-signers; two-signers-one-tampered; subject-key-identifier. The latter uses an
actual certificate extension and CMS identifier with version3; the others use
issuer/serial identifiers. Two SignerInfos exercise independent results
and avoid inferring aggregate integrity from only one intact signer.
The ambiguous case creates two different certificates with the same issuer and
serial identifier. The exact-duplicate case repeats one certificate unchanged.
Those are separate inputs, with no outcome synthesized by the sample.

Partial coverage hashes the supplied ranges while leaving an additional prefix
gap. Previous-revision appends a real linked classic-xref revision after signing;
trailing-whitespace appends actual bytes. Coverage and later-byte facts come from
the product inventory, separate from every signer's integrity. A digest match over
some ranges is not whole-current coverage or acceptance of subsequent changes.

Controls lower actual named limits for input, Contents, per/aggregate certificate
bytes, ASN.1 depth/nodes, attributes, signed attributes, hashed bytes, work and
storage. Others select pre-cancellation, invalid limits and missing scratch.
Each uses a fully prepared signed-attribute source before the narrow error catch,
then independently retries verification. Unrelated exceptions propagate.

The fixed source cap is64KiB, Contents reservation8KiB, object cap128, revisions8,
signatures32, field nodes128 and byte-range pairs8. CMS limits are four signers,
eight certificates,8KiB/certificate and64KiB aggregate, depth32/nodes16384,
attributes32/signedAttrs8KiB, hashed bytes1MiB, accounted storage32MiB and
work50million. Library deadlines are30 seconds and the full request token is
90 seconds. Limits share the operation pools; none establish a timing result.
Provider calls are finite and checked around execution but cannot be preempted
or have exact native allocation accounting. Fixed paths/recipes, existing request
admission and strict bounded transports accept no upload, path, URL or certificate
provider from HTTP callers. Source/scratch ownership and actual I/O counters remain
visible without exporting raw CMS/certificates or private handles.

Trust, revocation, trusted time and modification policy remain NotEvaluated even
when AllSignersVerified is reported. No X509Chain, system trust store, AIA, OCSP,
CRL or timestamp fetch belongs to this profile. Signed PDF editing/import/rewrite
refusals remain. PAdES, wider CMS algorithms and integrity interoperability are not
claimed by these selected consumers.

Deferred: independently produced signatures/certificates, every DER/profile and
signedAttrs ambiguity/padding boundary, exact digest/range/historical ownership,
same-guard snapshot/security roles, tamper results, async/limits/cancel/cleanup,
cross-platform native provider behavior, source lifetime and CPU/peak memory.
No generator, provider, verification, HTTP/render/test/build/check execution ran.

BCL producer API references:
[CertificateRequest](https://learn.microsoft.com/en-us/dotnet/api/system.security.cryptography.x509certificates.certificaterequest?view=net-10.0),
[AsnWriter](https://learn.microsoft.com/en-us/dotnet/api/system.formats.asn1.asnwriter?view=net-10.0).
These are original teaching producers using platform APIs, not copied certificate
material or independent cryptographic validation evidence.
