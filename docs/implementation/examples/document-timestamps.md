# Document timestamp verification

`/security/document-timestamps` is the bounded shared Web consumer for I62-02.
Status is **implemented — verification deferred**. No source/token/certificate/CRL generation, crypto,
Verify, HTTP request, build or automated check ran during authoring.

The 29 journeys are `whole-current`, `accuracy-absent`, `default-null`,
`unknown-trust`, `caller-time`, `claimed-time`, `policy-not-accepted`,
`window-outside`, `accuracy-too-wide`, `expired-caller`, `revoked`,
`status-missing`, `conflicting-status`, `partial-range`, `imprint-wrong`,
`token-wrong`, `nonzero-padding`, `covered-byte-tamper`, `late-dss`,
`same-revision-dss`, `earlier-dss`, `removed-dss`, `replaced-dss`, `current-only`,
`two-timestamps`, `decreasing-time`, `overlapping-time`, `nonce-absent`,
`nonseekable`. Every journey has sync and async report links.

An original finite producer assigns native PDF objects, reference slots, stream
lengths, xrefs, revision ends and direct 8-KiB hex Contents reservations. It fixes
numeric ByteRanges at known offsets and hashes exactly those original bytes with
SHA256 before filling the excluded slot. It does not scan/parse serialized PDFs,
guess imported IDs or rewrite a previous signed prefix. Deliberate source tampering
changes a producer-known covered color operand after token creation. Partial ranges
can retain a genuine token over those ranges without establishing whole coverage.

The existing teaching TSA authors the actual RFC3161 response/token, using an
explicit request-owned SHA2/RSA key/certificate, signed time and optional accuracy.
Its new borrowed-identity constructor never disposes the caller's key/certificate;
the original timestamp-signing examples retain their original constructor/defaults.
Only public DER is materialized; keys/certificates dispose inside source creation,
before actual public verification. Source/token/CRL owned arrays are wiped on
retirement. This is fixture authoring, not a production document-timestamp creation
API or a public TSA service.

The document profile is `/Type /DocTimeStamp /SubFilter /ETSI.RFC3161` referenced
by an actual signature field. The imprint covers PDF ByteRanges; it is not an
approval RSA-signature-value timestamp. Each journey invokes the actual verifier
three times independently: null DocumentTimestamps, then two selected observations.
`default-null` leaves all three null. Whole typed reports expose the actual inventory,
token/imprint, coverage, TSA path/status, policy times/intervals and evidence
chronology; no recipe label is asserted as a product finding.

Trust is explicit and separate from approval Trust. The default teaching genTime
is `2026-01-01T00:00:00Z`; caller evaluation is two hours later. `expired-caller`
uses caller time three days later and a TSA leaf expiring the following day.
Normal selected policy explicitly chooses ClaimedGenerationTime, the teaching CA
anchor, issuer CRL, policy `1.3.6.1.4.1.55555.1`, lower bound ten seconds before
genTime, upper bound two hours after, and a five-second accuracy ceiling.
`caller-time` selects CallerEvaluationTime instead. `unknown-trust` supplies no
TSA Trust; `policy-not-accepted` supplies no accepted policy. Missing accuracy is
unknown; `accuracy-too-wide` signs 120 seconds. Window, expiry, missing/revoked/
conflicting CRL and integrity variants return actual distinct policy observations.

An EstablishedAtUpperBound result is conditional on the explicit TSA policy,
complete own-revision coverage, verified token/imprint, accepted policy, historical
TSA path and every non-anchor status, and an authenticated bounded interval inside
the supplied window/horizon. It is not an independent proof of clock honesty.
Public verification has no original nonce/request context; a nonce is a signed
claim only. No anchor is inferred from CMS or DSS certificates.

DSS sources declare ESIC ExtensionLevel1 and carry original public CA/CRL streams.
Earlier/same/late membership, later replacement/removal and current-only acquisition
exercise physical definition versus historical reference membership. Later evidence
cannot seal itself retroactively, even if independently authenticated. The two-token
variants use actual incremental revisions with separately hashed physical ranges;
interval overlap/decrease is not repaired by later integrity. TU/VRI/TS placeholders
are not used as substitutes for real document tokens.

The 13 controls are `timestamps-cap`, `chronology-cap`, `claim-time-cap`,
`input-cap`, `scratch-cap`, `contents-cap`, `work-cap`, `storage-cap`,
`invalid-limit`, `invalid-accuracy`, `reversed-window`, `missing-time`,
`pre-cancel`. Setup precedes exact PDF-080/Max-property, options-argument or
original-token cancellation catches and an independent retry. Unrelated failures
propagate. Document-token/profile findings are returned by the product, not caught
and converted into success by the sample.

Source and scratch are 64 KiB each, revision cap8, signature cap16, field cap32,
Contents8KiB each/64KiB aggregate. Selected document limits are tokens8,
chronology references128 and claim-time bytes64. Existing reader/verifier storage
32MiB, work50million, finite ASN/certificate/revocation/embedded limits and
30-second cooperative operation deadlines compose with these caps. The three-call
request has180seconds. Strict async input reads37bytes/call and rejects sync I/O
and disposal; matching scratch is bounded/awaited. Each source/scratch closes before
its detached report is used; original caller buffers retire before return.

The page uses shared immediate admission (429/no queue), fixed allowlists and
no-store/nosniff. It accepts no uploads, URLs, keys, arbitrary trust material or
host paths. It initiates no TSA/revocation network lookup or system trust selection.
No raw token/source/certificate/CRL is returned. PAdES/LTV, permitted modification,
archival renewal, timestamp output creation and interoperability/release evidence
remain separate requirements; implementation is not acceptance.
