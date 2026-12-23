# Optional-content page rendering

I48-03 is **implemented — verification deferred**. The shared `/render/layers` consumer is integrated
with 31 original fixed sources and nine controls. No source generation,
render, request or verification has run; this is not release acceptance.

The API adds nullable `PdfRenderOptions.OptionalContentState`.
Null requests this document's default Initial/View configuration. For explicit
choices, acquire `document.GetOptionalContent` or its async counterpart, then
use that graph's existing evaluator to select a View state. Pass that snapshot
to rendering while the original document remains live. Foreign graph identities
and Print/Export event states refuse under the render guard before pixels.
No browser/user/OS/printer environment is inferred.

The fixed sources cover default ON/OFF, deliberate overrides, alternate
configuration, all four membership policies, a nested visibility expression,
marked-content nesting, object-level image/Form/group visibility, inline images,
tiling and explicit View usage. Six additional sources embed the unchanged licensed ABeeZee font for hidden text advance, nonclipping text and clipping modes4–7. Hidden state-setting operations retain their
effects on later visible paint. Dedicated cases carry path/color/clipping,
pattern selection and a soft mask across EMC; another never visibly uses its
hidden soft mask. This distinguishes state preservation from drawing hidden
content. Structural/resource/active-cycle validation remains binding even when
pixel execution is suppressed. Hidden content remains recoverable: layer hiding
is neither redaction nor access control.

The consumer uses fixed one-page 200×160-point source files bounded to 64KiB,
at most37-byte nonseekable reads, explicit finite memory scratch, and matching
async reads/disposal. Its default18 DPI produces50×40 pixels; work100 million,
storage64MiB, resource/depth/replay limits and30-second operation deadlines are
configured bounds, not measured costs. Source/document close before owned row
access. Pixel responses complete before disposal. Shared single-operation
admission rejects overlap with429 and no queue.

Five runtime consumers acquire a valid source before their narrow render catch:
pixel/work caps, exact-token cancellation, foreign state and non-View state.
Four additional native source controls observe the original Open/OpenAsync
diagnostic for a hidden unknown operator, active Form cycle, invalid image
dimensions or unfinished marker. Unknown syntax retains PDF-030, the cycle
PDF-001, dimensions PDF-016 and markers PDF-023; these are not new layer-wide
malformed classifications. Unrelated errors propagate. These are unexecuted
observations, not test results.
Independent default/state/membership/hidden-state pixels, decoder/function work,
graph ownership, quotas/cancellation/async/source-close/cleanup and CPU/peak-memory
evidence remain deferred. Annotation/widget AP execution is separate I48-04
scope; vector SVG visibility integration is separate I51-04 scope.
