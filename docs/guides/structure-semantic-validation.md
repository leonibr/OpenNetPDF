# Semantic advisories on detached structure

`PdfStructure.ValidateSemantics` reports selected missing author-supplied values
after `GetStructure` or `GetStructureAsync` has admitted a structure snapshot.
The snapshot and report own no document, builder, stream or filesystem resource;
validation works after the originating reader or builder has been disposed.
Implementation, tests and the shared-Web demo are delivered with verification deferred.

```csharp
var structure = reader.GetStructure(cancellationToken);
if (structure is not null)
{
    var report = structure.ValidateSemantics(new PdfStructureValidationOptions
    {
        MaxReportedIssues = 100,
        MaxTraversalItems = 10_000,
        MaxDepth = 32,
        MaxWorkUnits = 1_000_000,
        MaxAccountedStorageBytes = 1_048_576
    }, cancellationToken);

    foreach (var issue in report.Issues)
        Console.WriteLine($"{issue.Code}: element {issue.ElementIndex}");

    // TotalIssueCount includes findings beyond the retained issue cap.
    // IsTruncated is true exactly when TotalIssueCount > Issues.Count.
}
```

The snapshot is read without mutation. An element index identifies a location
within that snapshot; it is not a PDF object number or a live editing handle.
Null `ElementIndex` denotes the document. Diagnostics copy no authored text.

To edit imported semantics, resolve a live handle from the exact current builder
snapshot and the exact element object in that snapshot, then use the existing
setter. Any builder mutation invalidates the snapshot, so reacquire it before
resolving another element. Indices, roles, text and structural positions do not
identify elements across snapshots.

```csharp
builder.ImportPages(source, [0], new PdfImportOptions
{
    Structure = PdfStructureImportMode.RequireClosedComponents
}, cancellationToken);

var current = builder.GetStructure(cancellationToken);
if (current is not null)
{
    var figure = current.RootElements.Single()
        .Children.OfType<PdfStructureElementInfo>()
        .Single(element => element.Role == "Figure");
    var handle = builder.GetStructureElementHandle(current, figure, cancellationToken);
    builder.SetStructureElementAlternateDescription(
        handle, "A caller-authored description.", cancellationToken);

    // The setter invalidated `current`; reacquire before resolving any next element.
    current = builder.GetStructure(cancellationToken);
}
```

`GetStructureElementHandle` accepts only a non-null snapshot that is the same
current object cached by this builder and a non-null element contained by
reference in that snapshot. Nulls throw `ArgumentNullException`; stale/foreign
snapshots throw `ArgumentException` with parameter `snapshot`; foreign or
nonmember elements throw `ArgumentException` with parameter `element`. The
lookup does not alter the structure. The returned handle remains subject to
the existing builder ownership and liveness checks. This mapping covers structure
elements only; it does not expose handles for marked-content or object-reference
items or promise broad import preservation.

| Code | Advisory |
| --- | --- |
| `MissingDocumentLanguage` | The snapshot has no nonblank document language, even if individual elements supply their own language. |
| `MissingContentLanguage` | An element directly owns marked content or an object association but has no effective language. The nearest nonblank element/ancestor language overrides the document language; blank overrides retain inheritance. |
| `MissingAlternativeText` | A resolved `Figure` or `Formula` role has neither its own nonblank alternate description nor nonblank actual text. Titles, expanded text and descendant alternatives do not satisfy this rule. |

Null, empty and .NET whitespace-only values count as missing. Other nonblank values
are only present: validation does not judge language-tag syntax, descriptions,
reading order, decorative intent or correspondence with painted content. Containers
with only element children propagate language without receiving a content-language
issue. Figure/Formula alternatives are checked even on empty elements.

Issues appear document first, then elements in tree preorder; an element's language
issue precedes its alternative-text issue. Supply corrections through existing
builder language/element metadata APIs using live handles, then acquire a fresh
snapshot and validate again. Old snapshots and reports retain their original facts.

| Option | Default |
| --- | ---: |
| `MaxTraversalItems` | 524288 |
| `MaxDepth` | 64 |
| `MaxWorkUnits` | 16777216 |
| `MaxReportedIssues` | 1024 |
| `MaxAccountedStorageBytes` | 4194304 |

Every element and marked-content/object child counts as a traversal item; roots
have depth one. Work includes examined UTF-16 characters and traversal. Accounted
storage bounds scratch and returned report storage; it is not a measured heap or
process-memory claim. The retained-issue cap may be zero for a count-only report.
The full bounded scan still runs and counts every issue. Other limits must be
positive; invalid options throw `ArgumentOutOfRangeException` naming the property.

Exceeded traversal/depth/work/storage limits throw `PdfException` with code
`ResourceLimitExceeded`, feature `PDF-080`, operation `ValidateSemantics` and the
option property as `LimitName`. Cancellation throws with the caller's token. Neither
failure returns a partial report. These limits apply to the validation call;
snapshot acquisition separately uses the reader/builder's existing limits.

The sample route `/structure/validation` uses fixed bounded input to show source
inspection, missing semantics, imported-element edits, caller-authored corrections
and a quota refusal. It accepts no PDF upload. Caller-supplied values and an empty
advisory report do not prove structural validity or PDF/UA conformance.
Rendering, browser, accessibility and performance verification remain deferred.

This API does not inspect PDF bytes, ParentTree/IDTree integrity, orphaned MCIDs,
broken object references, untagged page content or unsupported graphs refused by
acquisition. A null structure snapshot and an empty or truncated issue list do not
establish accessibility, structural completeness or PDF/UA conformance. Parser-aware
structural reporting and the remaining family scope are still outstanding.
