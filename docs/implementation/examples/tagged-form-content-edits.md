# Edit text in a tagged Form XObject

The shared Web journey is `/content/tagged-form`. It imports fixed PDFs with an
ordinary Form XObject, edits selected Form text through `ReplaceText` or
`RemoveText`, then saves and reopens the output. One source has one MCID/MCR;
another has distinct Figure and Formula MCIDs owned by separate structure
elements. These are paused R3 surfaces, outside R1 support.

**Known failure:** the intended uniquely invoked nested Form path below currently
refuses because nested leaf invocations are not counted. Related tagged-edit
Core/Web cases remain quarantined with owner AM; they are not passing coverage.
Do not rely on this nested workflow until the R3 repair and re-enabled cases pass.
The ledger's R44-C1 finding
records the concrete failure and repair obligation. The following describes the
intended contract, not a successful nested save/reopen result.

```csharp
var selection = builder.GetPageContent(0, cancellationToken).Elements
    .Single(element => element.Kind == PdfContentElementKind.Text
        && element.Text == "Inside Form");

builder.ReplaceText(selection, "Changed", cancellationToken);
// Or: builder.RemoveText(selection, cancellationToken);
```

The selected Form stream must be invoked exactly once on its declared page. It
may be invoked directly or through nested ordinary Form calls within the existing
edit depth and work limits. A nested path is supported only when every ancestor
Form is untagged, has no `/StructParents`, structure stream domain or MCR, and
the child call is outside ancestor MCID and `ActualText` scopes. The selected
Form domain may contain multiple distinct, well-formed MCIDs, each with one
matching MCR. The selected show must be inside exactly one such MCID and outside
every `ActualText` scope. Editing changes only the selected show. Every selected
Form MCR retains its MCID, owner, `/Pg`, `/Stm`, `/StructParents`, and ParentTree
inverse when the leaf Form is cloned. The library copy-on-write clones the call
path's ancestor Forms and rebinds only that occurrence; unselected tagged text
and relationships remain unchanged.

Repeated/shared selected-Form invocations, tagged ancestors, annotation
appearances, ambiguous, duplicate or malformed MCID/MCR associations,
`ActualText`, unsupported text rewrites and non-text edits fail with
`UnsupportedFeature` / `PDF-055`. The sample's repeated-call fixture is refused
during source admission; the tagged-ancestor fixture is refused during editing.
A refusal or failed staging leaves any existing builder's Form content and
structure unchanged. Existing selection, content, work, byte, storage, depth and
cancellation limits still apply.

Replacement wording remains the caller's responsibility. The library does not
claim reflow, secure erasure, PDF/UA conformance, rendering fidelity or
interoperability from this edit. The focused Core and Web checks cover this
profile only; external PDF/rendering checks remain deferred. Actual full-suite
results and held cases are in the ledger. The nested single-invocation path has
the known refusal above; its implementation is not accepted.
