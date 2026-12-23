using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Imports and detached graph snapshots do not change an existing page's
    // optional-content bindings. Explicit semantic replacement does.
    private object? contentOptionalIdentity;
    private sealed class ContentSelectionKey
    {
        internal required PdfDocumentBuilder Owner;
        internal required Page Page;
        internal required object Program, Resources;
        internal required int Ordinal;
        internal required CopiedPdfPage? Copied;
        internal required PageContent? Content;
        internal required PdfPageGeometry? Geometry;
        internal required object? OptionalIdentity;
        internal required int CommandCount, StampCount;
        internal required DefaultColorMap? Defaults;
        internal PdfBlendingColorSpace BlendingColor;
        internal ColorSpaceDefinition? BlendingHandle;
        internal int RootScopeDepth;
        internal TextRun? AuthoredText;
        internal CommandChunk? AuthoredChunk;
        internal int AuthoredIndex;
        internal CopiedPdfObject? StructureForm;
        internal AuthoredStructurePage? StructureFormScope;
        internal int DirectFormInvocationCount;
        internal bool AuthoredAssociated;
        internal bool StructureAssociatedPage;
        internal int? AuthoredMcid;
        internal int AuthoredMcidScopes;
        internal int? ContentMcid;
        internal int ContentMcidScopes;
        internal bool ActualTextScope;
        internal AuthoredStructureNode? StructureOwner;
        internal long EditGeneration;
    }

    private readonly record struct ContentMarkedScope(int? Mcid, bool ActualText);

    private sealed class ContentInventoryContext : IDisposable
    {
        internal readonly PdfDocumentBuilder Owner;
        internal readonly PatternOperation Operation;
        internal readonly Page Page;
        internal readonly CancellationToken Token;
        internal readonly long Started = Stopwatch.GetTimestamp();
        internal readonly List<PdfContentElement> Elements = new();
        internal readonly List<int> Invocation = new();
        internal long PathSegments, Commands, TextUnits;
        internal int FormInvocations;
        internal readonly Dictionary<CopiedPdfObject, int> DirectFormInvocations = new(ReferenceEqualityComparer.Instance);
        internal int RootScopeDepth;
        internal bool AuthoredStructureAssociated;
        internal int? AuthoredMcid;
        internal int AuthoredMcidScopes;
        internal bool AuthoredActualText;
        internal bool SelectedAssociatedText;
        internal TextRun? CurrentText;
        internal TextStamp? CurrentFlattenedStamp;
        internal long? ProgramByteLimit;
        internal Action<long>? DecodedBytes;
        internal Action<long>? EncodedBytes;
        internal ContentInventoryContext(PdfDocumentBuilder owner, PatternOperation operation, Page page, CancellationToken token)
        { Owner = owner; Operation = operation; Page = page; Token = token; operation.Reserve(2048); }
        internal void Work(long amount = 1) => Operation.Charge(amount);
        internal void Storage(long delta) { if (delta >= 0) Operation.Reserve(delta); else Operation.Release(-delta); }
        internal PdfException Malformed() => new("MalformedInput", Operation.Name, featureId: "PDF-024");
        internal PdfException Unsupported() => new("UnsupportedFeature", Operation.Name, featureId: "PDF-024");
        internal void Segment(long amount = 1)
        { Work(amount); RequireCapacity(Owner.options.MaxContentEditPathSegments, checked(PathSegments + amount), "MaxContentEditPathSegments", Operation.Name); PathSegments += amount; }
        internal void Command()
        { Work(); RequireCapacity(Owner.options.MaxContentCommandsPerPage, ++Commands, "MaxContentCommandsPerPage", Operation.Name); }
        internal void Enter(int ordinal)
        {
            Work(); RequireCapacity(Owner.options.MaxContentEditFormDepth, Invocation.Count + 1L, "MaxContentEditFormDepth", Operation.Name);
            RequireCapacity(Owner.options.MaxContentEditInvocations, ++FormInvocations, "MaxContentEditInvocations", Operation.Name);
            Grow(Invocation, Invocation.Count + 1); Invocation.Add(ordinal);
        }
        internal void Exit() { Invocation.RemoveAt(Invocation.Count - 1); }
        internal void Grow<T>(List<T> list, int needed)
        {
            if (needed < 0 || needed > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", Operation.Name);
            if (needed <= list.Capacity) return;
            int capacity = (int)Math.Min(Array.MaxLength, Math.Max(needed, Math.Max(4L, 2L * list.Capacity)));
            long next = ImportArrayStorage(capacity, System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
            long previous = list.Capacity == 0 ? 0 : ImportArrayStorage(list.Capacity, System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
            Storage(next); Work(capacity); list.Capacity = capacity; Storage(-previous);
        }
        internal void Add(PdfContentElementKind kind, string op, int ordinal, object program, object resources,
            string? text = null, int? width = null, int? height = null, CommandChunk? authoredChunk = null, int authoredIndex = 0,
            int? contentMcid = null, int contentMcidScopes = 0, bool actualTextScope = false,
            CopiedPdfObject? formTarget = null)
        {
            Work(); RequireCapacity(Owner.options.MaxContentEditElements, Elements.Count + 1L, "MaxContentEditElements", Operation.Name);
            if (text is not null)
            {
                RequireCapacity(Owner.options.MaxTextCodeUnitsPerRun, text.Length, "MaxTextCodeUnitsPerRun", Operation.Name);
                RequireCapacity(Owner.options.MaxLifetimeTextCodeUnits - Owner.lifetimeTextUnits, text.Length, "MaxLifetimeTextCodeUnits", Operation.Name);
                Owner.lifetimeTextUnits += text.Length; TextUnits = checked(TextUnits + text.Length);
            }
            Storage(checked(512L + ImportArrayStorage(Invocation.Count + 1, sizeof(int))));
            var path = new int[Invocation.Count + 1];
            for (int i = 0; i < Invocation.Count; i++) { Work(); path[i] = Invocation[i]; }
            path[^1] = ordinal;
            var key = new ContentSelectionKey { Owner = Owner, Page = Page, Program = program, Resources = resources,
                Ordinal = ordinal, Copied = Page.Copied, Content = Page.Content, Geometry = Page.Geometry,
                OptionalIdentity = Owner.contentOptionalIdentity, CommandCount = Page.Content?.Count ?? 0,
                StampCount = Page.StampCount, Defaults = Page.DefaultColors, RootScopeDepth = CurrentFlattenedStamp is null ? RootScopeDepth : Invocation.Count,
                BlendingColor = Page.BlendingColorSpace, BlendingHandle = Page.BlendingColorSpaceHandle };
            key.AuthoredText = CurrentText; key.EditGeneration = Page.EditGeneration;
            key.AuthoredAssociated = AuthoredStructureAssociated;
            key.AuthoredMcid = AuthoredMcid;
            key.AuthoredMcidScopes = AuthoredMcidScopes;
            key.ContentMcid = contentMcid;
            key.ContentMcidScopes = contentMcidScopes;
            key.StructureForm = formTarget;
            key.ActualTextScope = AuthoredActualText || actualTextScope;
            if (CurrentFlattenedStamp is { } flattened) key.Program = flattened;
            key.AuthoredChunk = authoredChunk; key.AuthoredIndex = authoredIndex;
            Grow(Elements, Elements.Count + 1);
            Elements.Add(new(Elements.Count, kind, op, path, text, width, height, key));
        }
        internal void RecordDirectFormInvocation(CopiedPdfObject target)
        {
            Work();
            if (DirectFormInvocations.TryGetValue(target, out int count)) DirectFormInvocations[target] = checked(count + 1);
            else { Storage(128); DirectFormInvocations.Add(target, 1); }
        }
        public void Dispose()
        {
            CurrentText = null; Elements.Clear(); Invocation.Clear();
            Elements.Capacity = 0; Invocation.Capacity = 0;
            DirectFormInvocations.Clear();
        }
    }

    /// <summary>Inspects all ordinary painting occurrences, including hidden content.</summary>
    public PdfPageContentSnapshot GetPageContent(int pageIndex, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(GetPageContent), cancellationToken, AuthorizationAccess.Extract);
        var page = PageAt(pageIndex);
        if (page.Content is { HasPath: true } or { Depth: not 0 } || page.OptionalContentDepth != 0)
            throw new InvalidOperationException("Content inspection requires a terminated and balanced page program.");
        using var context = new ContentInventoryContext(this, operation, page, cancellationToken);
        int ordinal = 0;
        if (page.HasScale) { context.Command(); context.Command(); ordinal = 2; }
        ordinal = ReadStampContentInventory(context, page, ordinal, PdfStampLayer.Underlay);
        bool scoped = UsePatternPageScope(page);
        if (scoped)
        {
            context.Command(); context.Enter(ordinal++); context.RootScopeDepth++;
            try { _ = Body(0); }
            finally { context.RootScopeDepth--; context.Exit(); }
        }
        else
        {
            if (page.Stamps is not null) { context.Command(); ordinal++; }
            ordinal = Body(ordinal);
            if (page.Stamps is not null) { context.Command(); ordinal++; }
        }
        _ = ReadStampContentInventory(context, page, ordinal, PdfStampLayer.Overlay);
        if (page.HasScale) context.Command();
        foreach (var element in context.Elements)
        {
            operation.Charge(1);
            if (element.Binding is ContentSelectionKey key && key.StructureForm is { } form)
                key.DirectFormInvocationCount = context.DirectFormInvocations.TryGetValue(form, out int count) ? count : 0;
        }
        operation.Reserve(checked(128L + ImportArrayStorage(context.Elements.Count, IntPtr.Size)));
        var elements = new PdfContentElement[context.Elements.Count];
        for (int i = 0; i < elements.Length; i++) { operation.Charge(1); elements[i] = context.Elements[i]; }
        operation.Check(); return new(pageIndex, elements);

        int Body(int start)
        {
            if (page.Copied is { } copied) start = ReadCopiedContentInventory(context, copied.Contents, copied.Resources, start);
            return ReadAuthoredContentInventory(context, page, start);
        }
    }

    private ContentSelectionKey RequireContentSelection(PdfContentElement element, PdfContentElementKind kind, PatternOperation operation)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (element.Binding is not ContentSelectionKey key || !ReferenceEquals(key.Owner, this))
            throw new ArgumentException("The selection belongs to another builder.", nameof(element));
        if (key.Page.Index < 0 || key.Page.Index >= pageCount || !ReferenceEquals(pages[key.Page.Index], key.Page)
            || !ReferenceEquals(key.Copied, key.Page.Copied) || !ReferenceEquals(key.Content, key.Page.Content)
            || !ReferenceEquals(key.Geometry, key.Page.Geometry) || !ReferenceEquals(key.Defaults, key.Page.DefaultColors)
            || !ReferenceEquals(key.OptionalIdentity, contentOptionalIdentity) || key.CommandCount != (key.Page.Content?.Count ?? 0)
            || key.BlendingColor != key.Page.BlendingColorSpace || !ReferenceEquals(key.BlendingHandle, key.Page.BlendingColorSpaceHandle)
            || key.StampCount != key.Page.StampCount)
            throw new InvalidOperationException("The selected page content has changed or was removed.");
        if (element.Kind != kind) throw new ArgumentException("The selection has a different paint kind.", nameof(element));
        if (key.EditGeneration != key.Page.EditGeneration) throw new InvalidOperationException("The selected page content has changed.");
        bool structureAssociatedPage = HasStructureContent(key.Page, operation.Charge)
            || HasStructureObjectContent(key.Page, operation.Charge);
        if (structureAssociatedPage)
        {
            key.StructureAssociatedPage = true;
            if (kind != PdfContentElementKind.Text || key.Program is TextStamp)
                throw StructureBoundary(operation.Name, "I46-structure-content-edit");
            bool authoredRoot = key.Page.Copied is null && key.AuthoredText is not null
                && ReferenceEquals(key.Program, key.Page);
            bool copiedRoot = key.Page.Copied is { } copied && ReferenceEquals(key.Program, copied.Contents);
            bool copiedTaggedForm = key.Page.Copied is not null && key.StructureForm is { StreamKind: CopiedPdfStreamKind.Form } form
                && ReferenceEquals(key.Program, form) && element.InvocationPath.Count >= key.RootScopeDepth + 2
                && key.DirectFormInvocationCount == 1;
            if (element.InvocationPath.Count != key.RootScopeDepth + 1 && !copiedTaggedForm
                || !authoredRoot && !copiedRoot && !copiedTaggedForm)
                throw StructureBoundary(operation.Name, "I46-structure-content-edit");
            if (key.ActualTextScope)
                throw StructureBoundary(operation.Name, "I46-structure-content-edit");
            if (authoredRoot && key.AuthoredAssociated || copiedRoot && key.ContentMcidScopes != 0 || copiedTaggedForm)
            {
                int? mcid = authoredRoot ? key.AuthoredMcid : key.ContentMcid;
                int scopeCount = authoredRoot ? key.AuthoredMcidScopes : key.ContentMcidScopes;
                AuthoredStructureNode? owner;
                if (copiedTaggedForm)
                {
                    if (mcid is null || scopeCount != 1 || key.ActualTextScope
                        || !FindFormMcrOwner(key.Page, key.StructureForm!, mcid.Value, operation.Charge,
                            out owner, out var scope))
                        throw StructureBoundary(operation.Name, "I46-structure-content-edit");
                    key.StructureFormScope = scope;
                }
                else if (mcid is null || scopeCount != 1 || key.ActualTextScope
                    || FindPageMcrOwner(key.Page, mcid.Value, operation.Charge) is not { } pageOwner)
                    throw StructureBoundary(operation.Name, "I46-structure-content-edit");
                else owner = pageOwner;
                key.AuthoredMcid = mcid;
                key.StructureOwner = owner;
            }
            else if (authoredRoot && key.AuthoredMcidScopes != 0 || copiedRoot && key.ContentMcidScopes != 0)
                throw StructureBoundary(operation.Name, "I46-structure-content-edit");
        }
        operation.InvalidateStructureOnCommit = true;
        return key;
    }

    private AuthoredStructureNode? FindPageMcrOwner(Page page, int mcid, Action<long> work)
    {
        AuthoredStructureNode? owner = null;
        for (var node = authoredStructure?.FirstElement; node is not null; node = node.NextElement)
            for (var child = node.FirstChild; child is not null; child = child.Next)
            {
                work(1);
                if (child is not AuthoredStructureMarkedItem marked || marked.Stream is not null
                    || !ReferenceEquals(marked.Page, page) || marked.Mcid != mcid) continue;
                if (owner is not null) return null;
                owner = node;
            }
        return owner;
    }

    private bool FindFormMcrOwner(Page page, CopiedPdfObject form, int mcid, Action<long> work,
        out AuthoredStructureNode? owner, out AuthoredStructurePage? scope)
    {
        owner = null; scope = null; int markedCount = 0, selectedCount = 0, scopeCount = 0;
        for (var current = authoredStructure?.FirstPage; current is not null; current = current.Next)
        {
            work(1);
            if (!ReferenceEquals(current.Page, page) || !ReferenceEquals(current.Stream, form)) continue;
            scope = current; scopeCount++;
        }
        for (var node = authoredStructure?.FirstElement; node is not null; node = node.NextElement)
            for (var child = node.FirstChild; child is not null; child = child.Next)
            {
                work(1);
                if (child is not AuthoredStructureMarkedItem marked || !ReferenceEquals(marked.Page, page)
                    || !ReferenceEquals(marked.Stream, form)) continue;
                if (marked.Mcid < 0) return false;
                markedCount++;
                int matchingMcidCount = 0;
                for (var candidate = authoredStructure?.FirstElement; candidate is not null; candidate = candidate.NextElement)
                    for (var candidateChild = candidate.FirstChild; candidateChild is not null; candidateChild = candidateChild.Next)
                    {
                        work(1);
                        if (candidateChild is AuthoredStructureMarkedItem other && ReferenceEquals(other.Page, page)
                            && ReferenceEquals(other.Stream, form) && other.Mcid == marked.Mcid)
                            matchingMcidCount++;
                    }
                if (matchingMcidCount != 1) return false;
                if (marked.Mcid == mcid) { selectedCount++; owner = node; }
            }
        return scopeCount == 1 && markedCount > 0 && selectedCount == 1 && owner is not null;
    }
}
