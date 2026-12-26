# Explicit host revocation providers

`/security/signature-revocation-provider` is **implemented — verification
deferred**. No source/key/certificate/nonce/CRL/OCSP
generation, signing, Verify, provider invocation, HTTP request, build or check ran
during implementation.

The actual API is `PdfSignatureRevocationOptions.ProviderKind`, matching
`Provider`/`AsyncProvider`, and the existing Verify/VerifyAsync options. The borrowed
request exposes target/issuer DER, purpose, caller time and, for OCSP, actual
request DER and a32-byte nonce. `PdfRevocationProviderResult` returns Available with
bounded opaque evidence, or explicit Unavailable. There is no URL option, default
transport, hidden fallback mode, retry or persistent library cache.

## Sixteen fixed journeys

- `ocsp-echo`, `crl-returned`: actual in-memory issuer responses for exact known
  target/issuer pairs. OCSP echoes the received nonce; CRL has no OCSP challenge.
- `unavailable`: explicit provider result, not an exception converted to success.
- `nonce-missing`, `nonce-wrong`: signed responses with omitted or altered nonce.
- `cache-replay`: host retains the first complete response DER and returns it to
  the next independent Verify request. The library must reauthenticate/rebind it
  to that operation's fresh nonce; no trusted cached status or nonce-free retry.
- `stale-ocsp`, `stale-crl`: stale offline evidence plus an explicit provider.
- `fresh-no-call`, `revoked-no-call`, `conflict-no-call`, `unknown-no-call`:
  supplied fresh evidence is not replaced to obtain a preferred status. Actual
  target/provider/artifact findings are returned, never asserted by recipe name.
- `chain-targets`: issuer responses for both non-anchor targets in a selected
  three-certificate path; calls remain per target/operation.
- `owned-response`: host retains its own response backing until all observations
  finish; bounded byte comparisons report whether the product left it intact.
- `async-yield`: the matching async callback suspends through Task.Yield without
  sync fallback/Task.Run/network. Sync requests still use the sync callback.
- `offline-only`: no configured provider; explicit offline revocation policy
  retains its ordinary missing-evidence findings. This is not a new default URL.

One offline and two independent provider-enabled public verifications share a
request-owned teaching host. The host reuses the original OCSP/CRL authoring and
signed-PDF helpers; no second parser/serializer or crypto primitive is introduced.
The nonce extension uses the encoded OCTET STRING value described by
[RFC8954](https://www.rfc-editor.org/rfc/rfc8954.html#section-2), inside normal
X.509 extnValue. The existing39/18 offline OCSP sample defaults remain unchanged.
Issuer keys are held only while callbacks need to sign original teaching data;
the PDF signer key is disposed during source creation. No key export/persistence.

Requests expire on callback return/await. The sample copies a nonce only for its
response construction and clears that private copy afterward. It retains only
bounded scalar request observations, not borrowed requests/DER. Host-owned DER
and comparison copies are wiped after both calls; source certificate/PDF arrays
and issuer keys also retire before detached reports return. Raw nonce/DER/private
keys are absent from reports. Actual target ProviderStatus/ProviderCalls/evidence
indices and artifact authentication/nonce findings remain separate.

## Controls and limits

Seventeen controls cover MaxRevocationProviderCalls, MaxProviderArtifacts,
MaxRevocationRequestBytes, existing total artifacts/CRL/OCSP/aggregate bytes,
work/storage, invalid/mismatched mode/kind/limits/result, wrong evidence kind,
original host throw/cancellation and pre-cancellation. Setup precedes exact
Verify/VerifyAsync PDF-080 catches, `options`/`providerResult` argument catches or
original-token/typed host failures. Retry uses a fresh host and uncancelled outer
token. A callback exception is not an unavailable response or integrity mismatch.

Sample caps: source/scratch64KiB, provider calls4, artifacts/response4, request4KiB,
CRL8KiB/OCSP16KiB, aggregate evidence64KiB, artifacts8/targets8, entries/responses16,
extensions32 and public-key checks16. Existing verifier/certificate/path/ASN.1/hash
caps remain shared within each operation; storage32MiB/work50million/depth32/
nodes32768/deadline30s. The three-operation request has180s. Teaching host ownership
is separately fixed at16 original response buffers,16KiB each, plus one comparison
copy each; no unbounded cache. A trusted callback ignoring cancellation cannot be
forcibly preempted, and its CPU/native allocation is not a measured performance
claim. The host does no source I/O or external work beyond bounded BCL authoring.

Strict input/scratch transport reuses the existing internal inventory helpers.
Async source reads at most37bytes/call and rejects sync reads/disposal; matching
private scratch rejects sync byte I/O/disposal and wipes on retirement. Report
ownership distinguishes library closure from final owner cleanup. Fixed routes
accept no uploads, URLs, keys, credentials or host paths. Shared admission is
immediate/noqueue with429/no-store/nosniff.

No network is implemented. A real host must independently authorize URLs/DNS/
ports/redirects, block private/link-local/metadata/cross-tenant destinations, avoid
ambient credentials and bound bytes/decompression/time. Document locators are
untrusted hints, never authorization. No automatic library dispatch does not mean
an arbitrary malicious callback is sandboxed. Broader profiles, timestamps,
modification acceptance, archival evidence and independent interoperability/
resource/release verification remain later/deferred work.
