# Annotation resource lifetimes

Batch09 F1 remediation is **implemented — verification deferred**.
The common Core edit transaction, page-removal refunds, disposal and shared Web
consumers are integrated. Fixed journeys stage bounded edit cycles and two
saves/reopens. Automated public-boundary tests cover selected cases; current
build/test results and remaining failures are in the execution ledger.
The `/annotations/retirement` section uses the existing public annotation,
stamp and form APIs. It adds no public allocation-counter or resource-manager API.

Removing an annotation or replacing its artwork must release newly unreachable
live Native/Popup/AP objects and owned resource uses. Whole replacement preserves
the main annotation identity and its current slot while replacing its old payload.
Removal also handles an owned popup through its parent. Indices belong to the
current page sequence; recompute them after changes that alter that sequence.

Retirement uses the complete surviving root union. Other annotations, links,
widgets, ordinary page painting and previously flattened appearances can still
need the same image, font, appearance or copied resource. Shared surviving uses
must remain valid through later edits and saves. Resources used only by removed
artwork must not remain live merely because they belonged to an older batch.
Save-time omission alone does not release the builder's retained objects.
An allocation shared by surviving payload roots keeps its generation's
conservative floor until the last root retires. Registered font/image handles
still own their source data independently of active annotation uses, and imported
metadata retains its existing accounting. Lifetime text/work budgets do not reset.

The candidate graph, payload ownership, font/image use sets, object counts and
storage refunds must publish together. Failure preserves the prior visible
state and ownership; consumed lifetime work is not refunded. Temporary traversal
and old/new overlap remain bounded and accounted before allocation. Disposal and
later page removal must not refund an already retired payload a second time.

The fixed Web journeys use bounded repeat counts and server-owned limits. They
cover note add/remove, popup replacement, Latin text-stamp removal, Japanese
Subset replacement, image replacement, surviving shared font/image uses and
unrelated flattened content. An original native shared-AP journey imports the
page twice and closes the source before replacing one page's target. Reports
observe actual annotation slots before and
after edits, close owned source/paragraph inputs, save twice, dispose builders
and acquire detached reopened state. Unexpected failures propagate; these
journeys do not turn a failed operation into a successful report.

Public observations and repeated saves do not independently prove internal
allocation recovery or rendered fidelity. No internal resource counter is
fabricated from annotation counts, output size or repeated-operation success.
The report/download and explicit sync/async routes are exercised by selected
public HTTP tests; their observations are not measured memory/CPU results.

Resource retirement is not secure erasure. Earlier PDFs, native source bytes,
caller-owned font/image inputs, detached snapshots and incremental history may
retain data. This behavior concerns ownership of the live builder graph and its
current full-rewrite output. Existing lock, semantic-tag, reply, signature and
unsupported-resource boundaries remain binding.

Selected Core and public HTTP tests exercise repeated edits under small quotas,
shared resources, flattened survivors, rollback, page removal and two-save
reopening. They do not establish measured allocation recovery. Independent
rendering, interoperability and performance remain unverified.
