# Partial structure assembly and page removal

I46-04 is **implemented — verification deferred**. The integrated
shared `/structure/assembly` page has fifteen fixed journeys and thirteen narrow
controls. No handler or executable check has run.

```csharp
var options = new PdfImportOptions
{
    Structure = PdfStructureImportMode.ProjectSelectedPages,
    FormFieldNamePrefix = "selected"
};
builder.ImportPages(source, [1, 0, 1], options, token);
var before = builder.GetStructure(token);
var navigationReport = builder.RemovePage(0,
    PdfStructurePageRemovalMode.ProjectRemainingPages, null, token);
var after = builder.GetStructure(token);
```

Source admission precedes page selection. The default RequireClosedComponents
mode preserves existing component-cut and unequal-occurrence refusals. Explicit
ProjectSelectedPages authorizes excluding associations to omitted pages and
clearing stored Pg where specified. It does not override form completeness,
navigation targets, signatures, optional content, unsafe actions or resource
admission. An empty selection remains a no-op. Sources remain caller-owned.

Destination page order follows the selection; logical K order follows the source
hierarchy. For each root component, the kth occurrence of each source page forms
layer k. Thus [1,0,1] creates one layer with pages0+1 and another with page1 only.
An independent page-free root is included once. Repeated ID-free components can
be cloned; exact raw-ID collisions still refuse rather than renaming or dropping
identifiers. Named field prefixes address the separate form-name policy.

Each included component retains its complete element hierarchy, empty branches,
titles, Alt, ActualText, language and IDs. Only excluded-page content-item edges
are removed. Stored Pg maps to its occurrence or clears if absent from that layer;
it is not reassigned to the first surviving page. Surviving items retain explicit
effective page ownership when clearing inherited Pg would change their meaning.
Old immutable snapshots remain independent observations.

Actual page/Form/AP MCIDs and whole-object relationships remain one semantic
candidate. All N/R/D/raw appearance states of an included annotation survive,
including inactive states. Repeated layers clone tagged stream/annotation/resource
identity while immutable untagged payload can share storage. Sparse/trailing-null
inverse arrays retain their complete highwaters. Unused resource bindings to an
excluded tagged domain can be detached only with bounded actual resolved-use
facts from existing admission, never a second parser or mere reachability guess.
No retained tagged program loses its inverse key by stripping dictionary entries.

Explicit ProjectRemainingPages removal retains all elements and stable handles,
including page-free roots after the last page is removed. It removes only the
removed page's content associations/inverse domains and clears matching stored Pg.
Shared whole-object bindings remain while surviving associations use them.
An internally tagged completed group whose sole placement was removed becomes
retired and cannot be drawn again; immutable marked programs are not rewritten
as unstructured artwork. The existing RemovePage overload remains RefuseAssociated.
Missing navigation targets use the existing navigation policy/report.
The navigation-drop-link journey explicitly selects DropReferences: removing
the target page also removes its surviving-page Link and that Link's AP domains,
retaining the now-empty semantic hierarchy in the same atomic candidate.
In this new projection mode, dropping a surviving-page Locked/LockedContents
Link refuses InvalidOperationException. Existing RemovePage overload behavior
and annotations on the removed page remain governed by their own page policy.

Projection is not confidential-page extraction or secure erasure. Retained empty
branches and metadata can describe omitted pages; earlier bytes and snapshots
can retain excluded data. Stored Marked/Suspects/UserProperties and role/language
claims are preserved under their existing compatibility rules, without inferred
accessibility or PDF/UA. Semantic revision removal and automatic relocation remain
separate required work.

Fixed original consumers cover partial/unequal/reversed selection, empty branches,
sparse inverse arrays, page-free roots, unused resources, stable handles and page
removal, Form/AP/widget owners, source closure and two saves. Remove-all observes
the empty-page state, then adds a blank page because Save requires a page. Narrow
controls distinguish default refusals, exact IDs, globals, quotas and retired
group placement. Reports are observations without assertions. All allocation,
work, traversal, storage and deadline limits apply before atomic publication.
No handlers, tests, builds, output checks, rendering, independent-reader checks or
CPU/memory measurements ran.
