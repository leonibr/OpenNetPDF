# Permanent path redaction sample

`/redaction` connects the shared Web application to `RedactionSample.Run` and
`Control`. Status is **implemented — verification deferred**. No generator, redaction, PDF reopen,
HTTP request, build or automated check was executed while authoring this example.

The page provides 23 journeys, each with sync/async reports and PDF downloads:
`fill`, `stroke`, `curve`, `nonuniform`, `reflection`, `shear`, `boundary`,
`rotation`, `nonzero-origin`, `outside-crop`, `shared-program`,
`independent-programs`, `no-match`, `leave-open`, `nonseekable`, `mixed-ctm`,
`save-restore-path`, `curve-v`, `curve-y`, `compound`, `miter-dash`, `close-stroke`,
`negative-origin`.

Each request opens one original fixed source, obtains its path inventory, calls
the public `PdfRedactor.Redact` or `RedactAsync` twice independently, observes the
unchanged source and reopens both resulting artifacts for path inventories. The
source remains caller-owned throughout both operations and closes before detached
reports or downloads return. Reports include actual operation and ownership facts;
the first owned output is the downloadable artifact, and the second is retired.

Selection uses a positive region on page 0 in **unrotated default user space**.
The ordinary region is `[10,10,80,80]`; `no-match` uses `[100,100,110,110]`, and
`negative-origin` uses `[-100,-80,-20,0]` on a page with a negative MediaBox origin.
Page rotation and CropBox do not convert those coordinates. Boundary contact
selects a whole fill/stroke unit, including its complete compound path. Certified
conservative envelopes may remove more than the visibly intersecting fragment;
no partial-path slicing or minimal-removal guarantee is made. Selected shared
root-program units are removed across their actual uses. Byte-identical but
independently owned programs are not selected by resemblance.

The additional geometry journeys construct real mixed construction CTMs, a path
that survives q/Q graphics-state restoration, v/y implicit cubic controls, a
compound even-odd unit, square-cap/miter/dash style and implicit close-and-stroke.
Their actual removal/retained-path reports remain unexecuted observations, not
independent geometry, roundoff or fidelity evidence.

The clear, untagged initial profile supports ordinary fills and nonzero-width
strokes within its proven geometry bounds. Unsupported clipping dependencies,
semantics, Forms, appearance programs, tiling and image-bearing content refuse
explicitly. It does not deliver text removal, image redaction or document-wide
metadata sanitization. Encrypted/signed origins are not laundered into clear
rewritten output. Broader I63, I64 and I65 outcomes remain separate work.

This is a full rewritten candidate with a mandatory **runtime audit** of actual
serializer/removal identities before output copy. That audit is a product
invariant, not a deferred workflow check. Annotation overlays, rasterization and
ordinary `RemovePath` edits are not substitutes. Reopened public path inventories
are observations, not an independent security audit or proof that an arbitrary
secret is absent everywhere. Original files, caller buffers, prior downloads,
backups and external storage are outside the resulting-artifact scope.

The 24 controls are `clip`, `hairline`, `singular`, `tagged`, `form-root`,
`appearance-root`, `tiling-root`, `image-root`, `hidden-root`, `metadata-root`, `refuse-shared`,
`output-cap`, `scratch-cap`, `work-cap`, `paint-cap`, `decoded-cap`,
`rewritten-cap`, `segments-cap`, `missing-factory`, `nonempty-scratch`,
`invalid-region`, `pre-cancel`, `destination-prefix`, `destination-dispose`.
They observe exact supported profile/limit/argument/cancellation/transport shapes;
unrelated failures propagate. Unsupported-root sources contain real typed objects
and references, never malformed stand-ins or expected findings substituted for
product observations. Unsupported profiles use PDF-053 with the actual
RedactionReason; limits use PDF-080 and the exact Max property. Destination-only
disposal failure is reported through CleanupFailed. A final output failure may
leave a prefix of the audited candidate and cannot return a successful report.

Sources, per-operation output and scratch are bounded to 64 KiB. The sample's
options bound requests to 4, pages to 2, program objects to 64, invocations to 128,
graph edges to 4,096, depth to 16, paint units to 256, path segments to 4,096,
decoded and rewritten bytes to 256 KiB each, accounted storage to 32 MiB, work to
100 million and diagnostics to 256. Individual controls reduce their selected
cap to 1. Each operation has a cooperative 30-second deadline; the complete
request has 180 seconds. Existing reader/extraction limits also remain binding.
These are finite teaching limits, not measured throughput or memory promises.

The page uses the shared immediate admission gate with 429/no queue, fixed recipe
allowlists and no uploads, network, host paths or removed-text query parameters.
Responses set no-store/nosniff. Strict async sources and matching scratch retain
their actual awaited I/O/disposal behavior. Downloads await the response write
before disposing the owned result and clearing its bytes. No extra public
redaction API or alternate parser/serializer is introduced by the page.
