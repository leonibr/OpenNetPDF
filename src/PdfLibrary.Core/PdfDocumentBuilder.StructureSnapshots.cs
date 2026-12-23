namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // The public owner operation caches this result only after its final funded
    // Commit. Mutations discard the cache without changing an earlier snapshot.
    private PdfStructure CreateOwnedStructureSnapshot(PatternOperation operation, StructureResourceLimits limits)
    {
        var state = authoredStructure ?? throw new InvalidOperationException("No owned structure exists.");
        operation.Check();
        RequireStructureStreamPlacement(operation.Charge, operation.Name);
        if (state.Snapshot is { } cached) return cached;
        RequireCapacity(limits.MaxStructureElements, state.Elements, "MaxStructureElements", operation.Name);
        RequireCapacity(limits.MaxStructureNodes, state.Nodes, "MaxStructureNodes", operation.Name);
        RequireCapacity(limits.MaxStructureContentItems, state.ContentItems, "MaxStructureContentItems", operation.Name);
        RequireCapacity(limits.MaxStructureTextBytes, state.TextBytes, "MaxStructureTextBytes", operation.Name);
        RequireCapacity(limits.MaxStructureParentTreeEntries, state.ParentTreeEntries, "MaxStructureParentTreeEntries", operation.Name);
        if (state.Elements > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation.Name);
        int count = checked((int)state.Elements);
        long scratchStorage = checked(512L + 128L * count);
        operation.Reserve(scratchStorage);
        var nodes = new AuthoredStructureNode[count];
        var snapshots = new PdfStructureElementInfo[count];
        var index = new Dictionary<AuthoredStructureNode, int>(count, ReferenceEqualityComparer.Instance);
        operation.Reserve(256);var objectIndexes=new Dictionary<StructureObjectBinding,int>(ReferenceEqualityComparer.Instance);
        operation.Reserve(256);var streamIndexes=new Dictionary<object,int>(ReferenceEqualityComparer.Instance);
        var annotationCandidate=new AnnotationCandidate(this,operation);
        int at = 0;
        for (var node = state.FirstElement; node is not null; node = node.NextElement)
        {
            operation.Charge(1);
            if (at >= count || !index.TryAdd(node, at))
                throw new InvalidOperationException("The owned structure element chain is inconsistent.");
            nodes[at++] = node;
        }
        if (at != count) throw new InvalidOperationException("The owned structure element count is inconsistent.");
        var attributeContext=new StructureImportContext(limits,operation.Reserve,operation.Charge,operation.Check,operation.Name){Nodes=state.Nodes,TextBytes=state.TextBytes};
        var attributeViews=CreateOwnedStructureAttributeViews(attributeContext,nodes,index,state.ClassMap);
        int maximumDepth=0;foreach(var node in nodes){operation.Charge(1);maximumDepth=Math.Max(maximumDepth,node.Depth);}
        long orderStorage=ImportArrayStorage(maximumDepth+1,IntPtr.Size);operation.Reserve(orderStorage);
        var pendingOrder=new AuthoredStructureItem?[maximumDepth+1];int orderDepth=0;var ordered=state.FirstRoot;
        while(ordered is not null)
        {
            operation.Charge(1);
            if(ordered is AuthoredStructureObjectItem obj&&!objectIndexes.ContainsKey(obj.Binding)){operation.Reserve(128);objectIndexes.Add(obj.Binding,objectIndexes.Count);}
            if(ordered is AuthoredStructureMarkedItem marked && marked.Stream is { } stream && !streamIndexes.ContainsKey(stream))
            {operation.Reserve(128);streamIndexes.Add(stream,streamIndexes.Count);}
            if(ordered is AuthoredStructureNode element&&element.FirstChild is not null){pendingOrder[orderDepth++]=ordered.Next;ordered=element.FirstChild;}
            else ordered=ordered.Next;
            while(ordered is null&&orderDepth!=0){ordered=pendingOrder[--orderDepth];pendingOrder[orderDepth]=null;}
        }
        pendingOrder=null!;operation.Release(orderStorage);
        // Stage/add/import append parents before children. Reverse projection
        // therefore builds child snapshots without recursive stack growth.
        long edges = 0;
        for (int i = count - 1; i >= 0; i--)
        {
            operation.Charge(1); var node = nodes[i];
            RequireCapacity(limits.MaxStructureDepth, node.Depth, "MaxStructureDepth", operation.Name);
            int childCount = 0;
            for (var child = node.FirstChild; child is not null; child = child.Next)
            {
                operation.Charge(1); childCount++;
                RequireCapacity(limits.MaxStructureNodes, ++edges, "MaxStructureNodes", operation.Name);
            }
            operation.Reserve(checked(384L + 8L * childCount));
            var children = new PdfStructureItem[childCount]; int childAt = 0;
            for (var child = node.FirstChild; child is not null; child = child.Next)
            {
                operation.Charge(1);
                if (child is AuthoredStructureNode element)
                {
                    if (!index.TryGetValue(element, out int childIndex) || childIndex <= i
                        || !ReferenceEquals(element.Parent, node))
                        throw new InvalidOperationException("The owned structure child order is inconsistent.");
                    children[childAt++] = snapshots[childIndex];
                }
                else if(child is AuthoredStructureObjectItem obj)
                {
                    int objectIndex=objectIndexes[obj.Binding];
                    operation.Reserve(96);children[childAt++]=new PdfStructureObjectReferenceInfo(PageIndex(obj.Page),obj.Binding.Kind,
                        obj.Binding.Kind==PdfStructureObjectKind.Annotation?StructureAnnotationIndex(annotationCandidate,obj.Page,obj.Binding.Target):null,objectIndex);
                }
                else if (child is AuthoredStructureMarkedItem marked)
                {
                    AuthoredStructurePage? domain=null;
                    if(marked.Stream is not null)for(var current=state.FirstPage;current is not null;current=current.Next)
                    {operation.Charge(1);if(ReferenceEquals(current.Stream,marked.Stream)){domain=current;break;}}
                    operation.Reserve(96);
                    children[childAt++] = new PdfStructureMarkedContentInfo(PageIndex(marked.Page), marked.Mcid,
                        marked.Stream is null ? PdfStructureStreamScope.Page : domain?.AppearanceOwner is null?PdfStructureStreamScope.FormXObject:PdfStructureStreamScope.AnnotationAppearance,
                        marked.Stream is null ? null : streamIndexes[marked.Stream],domain?.AppearanceOwner is { } owner?StructureAnnotationIndex(annotationCandidate,marked.Page,owner):null,
                        domain?.AppearanceKind,domain?.AppearanceStateName is { } name?operation.Copy(name):null,marked.StreamOwner);
                }
                else throw new InvalidOperationException("The owned structure contains an unknown content item.");
            }
            var metadata = node.Metadata;
            byte[]? id = metadata.ElementId is { } bytes ? operation.Copy(bytes) : null;
            snapshots[i] = new(i, metadata.Role, metadata.ResolvedRole, metadata.Title, metadata.Language,
                metadata.AlternateDescription, metadata.ActualText, metadata.ExpandedText, id, children,
                node.StoredPage is { } page ? PageIndex(page) : null,node.Revision,attributeViews.Direct[i],attributeViews.AttachedClasses[i],
                attributeViews.Effective[i],attributeViews.Headers[i]);
        }
        int roots = 0;
        for (var item = state.FirstRoot; item is not null; item = item.Next)
        {
            operation.Charge(1); roots++;
            RequireCapacity(limits.MaxStructureNodes, ++edges, "MaxStructureNodes", operation.Name);
        }
        operation.Reserve(checked(256L + 8L * roots + 16L * state.RoleMap.Length));
        var rootSnapshots = new PdfStructureElementInfo[roots]; at = 0;
        for (var item = state.FirstRoot; item is not null; item = item.Next)
        {
            operation.Charge(1);
            if (item is not AuthoredStructureNode element || element.Parent is not null
                || !index.TryGetValue(element, out int nodeIndex))
                throw new InvalidOperationException("The owned structure root chain is inconsistent.");
            rootSnapshots[at++] = snapshots[nodeIndex];
        }
        var roles = new PdfStructureRoleMapping[state.RoleMap.Length];
        for (int i = 0; i < roles.Length; i++) { operation.Charge(1); roles[i] = state.RoleMap[i]; }
        var result = new PdfStructure(state.DocumentLanguage, state.MarkInfo, rootSnapshots, roles,attributeViews.Classes);
        nodes = null!; snapshots = null!; index = null!;
        operation.Release(scratchStorage);
        operation.Check();
        return result;

        int PageIndex(Page page)
        {
            operation.Charge(1); int value = page.Index;
            if ((uint)value >= (uint)pageCount || !ReferenceEquals(pages[value], page))
                throw new InvalidOperationException("The owned structure refers to a removed or foreign page.");
            return value;
        }
    }
}
