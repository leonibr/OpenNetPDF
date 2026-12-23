# Signature timestamp tokens

Status: **implemented — verification deferred**. The shared Web sample exposes
`/signatures/timestamp`: ten bounded journeys and twenty-five controls. No token,
key, certificate, PDF, Sign/Verify, HTTP request or check executed during authoring.

Set `PdfSignatureSigningOptions.Timestamp` to `PdfSignatureTimestampOptions` with
the matching `Provider` or `AsyncProvider`. The callback receives a borrowed encoded
RFC3161 request and the original cancellation token, then returns caller-owned
response memory. Copying and bounds are library responsibilities; transport and
exclusive callback access are host responsibilities. Never retain borrowed input.
There is no URL/default HTTP client, fallback, retry, implicit clock or trust store.
`RequestedPolicyOid` optionally binds policy; request/response defaults are4KiB/1MiB.

The library requests a private32-byte positive nonce and SHA256 imprint over the
raw RSA signature value. It consumes the actual returned DER response/token before
placing the signature-time-stamp unsigned attribute into the new CMS reservation.
Response status, imprint, nonce, requested policy, TSTInfo signed attributes,
critical timestamp-only EKU, included TSA signer and SHA256 ESSCertIDv2 certificate
binding must satisfy the selected bounded profile. CMS signatures use supported
SHA2/RSA profiles. Existing approvals are never retrofitted. Failure aborts signing;
there is no silent timestamp omission or larger-reservation retry.

For later inspection, set `PdfSignatureVerificationOptions.TimestampVerification`
to `new PdfSignatureTimestampVerificationOptions { MaxTokens = 16 }`. Default null
leaves timestamp evaluation disabled. Actual token integrity, signature-value
imprint, policy, serial, exact generation-time claim, accuracy, ordering and nonce
presence are separate facts. Public verification lacks the original request; it
cannot establish original nonce binding. All token work shares the operation's
ASN/certificate/hash/storage/work budgets. Caps do not promise simultaneous maxima.

`PdfSignatureSigningReport.Timestamp` and `TimestampProviderCalls` expose signing
facts; `PdfCmsSignerIntegrity.Timestamp` exposes per-signer verification facts.
Trusted time and TSA path remain NotEvaluated. A timestamp claim alone establishes
neither revocation, permitted modifications, certification, PAdES nor LTV. Document
archival timestamps/evidence-store chronology remain separate product scope.

The Web sample creates fixed self-signed ephemeral BCL teaching identities, real
request-bound DER tokens, two independent approvals, disabled/enabled public
verification and actual disposal observations. Sources reuse the existing typed
PDF producer and strict signing transports. There are no uploads, public TSA calls
or persisted keys. Replay deliberately returns the previous request's nonce.
Normal ESSCertIDv2 omits its default algorithm; explicit SHA256+NULL is a distinct
value, while explicitly encoding the exact absent-parameter default violates DER.
This profile follows [RFC5035](https://www.rfc-editor.org/rfc/rfc5035.html#section-4)
and the [RFC3161 protocol](https://www.rfc-editor.org/rfc/rfc3161.html), with the
library's closed profile and finite limits described above.

The sample grants64KiB source/output/scratch,8KiB Contents,4KiB request and32KiB
response, plus existing CMS/certificate/ASN/storage/work caps. A shared admission
slot returns429 without queuing, responses use no-store/nosniff, and downloads
finish before owned output wipes. Matching sync/async delegates are explicit;
providers ignoring cooperative cancellation cannot be forcibly interrupted.

Deferred evidence: independent protocol/DER/default/ESS/EKU/request-binding and
signature validation, external interoperability, duplicate/malformed/unsupported
profiles, aggregate limits, mode/cancellation/transport/cleanup, and CPU/allocation/
peak-memory measurements. These authored journeys are not acceptance evidence.
