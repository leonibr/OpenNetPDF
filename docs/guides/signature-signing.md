# External-provider approval signing

`/signatures/sign` is **implemented — verification deferred**. The
complete I59-01 implementation is integrated. Source generation, cryptography,
signing, verification, HTTP requests and automated checks were not executed.

Inherited I58 ceilings remain min-binding, including1MiB Contents and256KiB per
certificate; signing text has a selected4096 UTF-16 code-unit bound. Scratch I/O
counters include actual staging overwrite retirement. Source/scratch cleanup
failures return no success; destination-only close failure can set CleanupFailed.
Final destination I/O/cancellation may leave a prefix.

Eight fixed journeys consume `PdfSignatureSigner.Sign`/`SignAsync`:
`native`, `authored`, `widgetless`, `null-value`, `hierarchy`, `claims`,
`nonseekable` and `leave-open`. The authored source uses a public builder and an
existing widgetless unsigned `Approval` field; native original sources have a
fontless page and an existing signature widget/AP. `hierarchy` selects the actual
qualified `Review.Approval` field. Signing does not regenerate visible artwork.

Each journey creates one request-owned RSA-2048 key and a self-signed teaching
certificate. No private key is exported, persisted, loaded from a store or sent
to the PDF library. The provider signs the exact borrowed SHA-256 hash passed by
the API. Two independent appends are made to the same unsigned source. The demo
does not generate CMS, rewrite or patch a signed output, or assume randomized
signatures differ. After each signing transport closes, a separate public
`PdfSignatureVerifier.Verify`/`VerifyAsync` consumer obtains detached I58 inventory,
coverage and CMS integrity. The signing report also exposes its actual internal
final-candidate findings. All reports remain readable after their owners close.

This selected profile is clear PDF1.7, first approval, detached CMS, SHA-256 and
RSA PKCS#1 v1.5. Trust, revocation, trusted time and permitted modifications remain
NotEvaluated. Optional fixed time/reason/location are claims. Existing signed-input
edit/import restrictions remain; certification, successive signatures, visible
appearance creation, encrypted signing and PAdES remain later scope.

## Ownership and bounds

Source arrays and output buffers are demo-owned. Strict async sources accept at
most 37 bytes/read and reject synchronous reads/disposal. Existing internal
inventory scratch providers grant only private bounded memory, with matching
sync/async I/O/disposal and erasure on retirement. No disk fallback is configured.
The output is separately bounded and rejects sync byte I/O on async requests.
LeaveOpen source/destination flags are reported before fallback owner cleanup.
Provider response memory is copied by the product and cleared later by its demo
owner; the library must not wipe caller/provider backing. Keys/certificates close
and all owned source/output arrays are cleared on success, failure or download
completion. The response write is awaited before retiring downloaded bytes.

Source/output/scratch: 64KiB each; Contents: 8192 bytes; signing certificates:
four/16KiB aggregate; CMS: 16KiB; revision objects: 64; references: 4096; depth: 32;
accounted storage: 32MiB; work: 100 million. Reader/public verification calls use
their own explicitly bounded options (32MiB storage, 50 million work, 30 seconds).
The signing operation itself uses one aggregate guard, not nested public budgets.
The complete two-output request has a 180-second deadline. Cooperative callbacks
are not forcibly terminated. Public verification is an additional demo operation,
not a claim that checks ran during implementation.

## Controls

Thirty fixed controls cover provider key/size/failure/cancellation,
insufficient reservation, seed/Lock/read-only/existing signature/missing field,
all eleven MaxSigning-prefixed caps, invalid options, required matching scratch,
nonempty scratch, pre-cancellation and readonly/nonempty/prefix-failing/disposal-failing
destinations. Setup occurs before narrow catches. Exact signing operation,
PDF-051 reason/code, PDF-080 limit, argument parameter or original cancellation
token must match; unrelated failures propagate. A sync-only scratch factory is
valid for a synchronous operation. A destination may retain a prefix when final
copy or cleanup fails; the fixed prefix control accepts at most 128 bytes before
its own typed failure, and actual I/O facts are reported rather than inferred.
Destination-only disposal failure after otherwise complete output is observed
through the actual successful report's `CleanupFailed`; source/scratch failures
must propagate instead. Invalid/missing signing options match `signingOptions`,
invalid acquired scratch matches `ScratchFactory`, and output validation matches
`destination`.

The shared admission gate is immediate/no queue with 429 when busy. No uploads,
host paths, private-key query fields, network, certificate store or revocation
service are used. This feature's source and Web consumers are unexecuted;
interoperability, resource measurements and independent release evidence remain
deferred.
