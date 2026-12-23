namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct StructureSaveItem(int ElementObject, int PageObject, int Mcid, int ObjectTarget=0, int StreamObject=0,int StreamOwnerObject=0);
    private sealed record StructureSaveElement(int Object, int ParentObject, int PageObject,
        AuthoredStructureMetadata Metadata, StructureSaveItem[] Children,long? Revision=null,
        PdfStructureAttributeAttachmentsInfo? Attributes=null,PdfStructureAttributeClassAttachmentsInfo? AttributeClasses=null,
        StructureSaveFragment[]? AttributeMetadata=null);
    private enum StructureSaveFragmentKind { Syntax, TextString, ByteString, Reference }
    private readonly record struct StructureSaveFragment(StructureSaveFragmentKind Kind,string? Text=null,bool Ascii=false,byte[]? Bytes=null,int ReferenceId=0);
    private sealed record StructureSaveAttributeObject(int Object,StructureSaveFragment[] Body);
    private sealed record StructureSavePage(int Key, int PageObject, int[] Parents, object? StreamTarget=null,
        int StreamObject=0, CopiedPdfValue? Output=null, Page? PageTarget=null, bool GeneratedPatternScope=false);
    private sealed record StructureSaveObject(int Key,int ParentObject,int Object,object Target,CopiedPdfValue? Output);
    private sealed record StructureSaveRole(string Role, string Target);
    private sealed class StructureSavePlan
    {
        internal int RootObject, ParentTreeObject, IdTreeObject, NextObject;
        internal long Storage;
        internal string? Language;
        internal PdfStructureMarkInfo? MarkInfo;
        internal int[] Roots = [], IdOrder = [];
        internal long[] ObjectBytes = [];
        internal StructureSaveElement[] Elements = [];
        internal StructureSavePage[] Pages = [];
        internal StructureSaveRole[] Roles = [];
        internal StructureSaveObject[] Objects=[];
        internal StructureSaveAttributeObject[] AttributeObjects=[];
        internal StructureSaveFragment[] ClassMapMetadata=[];
        internal Dictionary<object,int>? ObjectKeys;
        internal Dictionary<Page, int>? PageKeys;
        internal Dictionary<object,int>? StreamKeys;
        internal void Clear()
        {
            foreach(var attribute in AttributeObjects)if(attribute is not null)ClearStructureAttributeFragments(attribute.Body);
            foreach(var element in Elements)if(element is not null)ClearStructureAttributeFragments(element.AttributeMetadata);
            ClearStructureAttributeFragments(ClassMapMetadata);
            Language = null; MarkInfo = null; Roots = []; IdOrder = []; ObjectBytes = []; Elements = []; Pages = []; Roles = []; PageKeys = null;StreamKeys=null;Objects=[];ObjectKeys=null;AttributeObjects=[];ClassMapMetadata=[];
        }
    }

    // Caller owns the enclosing operation and its reservation. Failed staging
    // refunds here; success transfers Storage until caller's finally releases it.
    private StructureSavePlan? StageStructureSave(int nextObject, Func<Page, int> actualPageObject,
        int firstPatternFormObject,
        Action<long> reserve, Action<long> work, Action<long> release, Action check,
        string operation, Func<string, string, bool> roleMeaningMatches)
    {
        check(); if (authoredStructure is not { } state) return null;
        RequireStructureStreamPlacement(work, operation);
        if (nextObject <= 0) throw new InvalidOperationException("Structure object numbering must be positive.");
        RequireCapacity(options.MaxStructureElements, state.Elements, "MaxStructureElements", operation);
        RequireCapacity(options.MaxStructureNodes, state.Nodes, "MaxStructureNodes", operation);
        RequireCapacity(options.MaxStructureTextBytes, state.TextBytes, "MaxStructureTextBytes", operation);
        RequireCapacity(options.MaxStructureContentItems, state.ContentItems, "MaxStructureContentItems", operation);
        RequireCapacity(options.MaxStructureParentTreeEntries, state.ParentTreeEntries, "MaxStructureParentTreeEntries", operation);
        long storage = 0, nodes = 1, items = 0, parentEntries = 0, patternMapStorage = 0;
        int[]? patternScopeObjectsByPage = null;
        StructureSavePlan? plan = null;
        try
        {
            Reserve(256); plan = new() { RootObject = Number(), Language = state.DocumentLanguage, MarkInfo = state.MarkInfo };
            if (PatternScopeObjectCount != 0)
            {
                patternMapStorage = ImportArrayStorage(pageCount, 4);
                Reserve(patternMapStorage); work(pageCount);
                patternScopeObjectsByPage = new int[pageCount];
                var nextPatternObject = firstPatternFormObject;
                for (var i = 0; i < pageCount; i++)
                {
                    work(1);
                    if (!UsePatternPageScope(pages[i])) continue;
                    patternScopeObjectsByPage[i] = nextPatternObject;
                    nextPatternObject = checked(nextPatternObject + 1);
                }
                if ((long)nextPatternObject - firstPatternFormObject != PatternScopeObjectCount)
                    throw new InvalidOperationException("Generated pattern page scope count mismatch.");
            }
            int count = 0, pageTotal = 0, rootCount = 0, ids = 0,objectTotal=0;
            for(var binding=state.FirstObject;binding is not null;binding=binding.Next){Node(2);objectTotal++;parentEntries=checked(parentEntries+2);}
            RequireCapacity(options.MaxStructureParentTreeEntries,parentEntries,"MaxStructureParentTreeEntries",operation);
            for (var n = state.FirstElement; n is not null; n = n.NextElement)
            { work(1); RequireCapacity(options.MaxStructureElements, ++count, "MaxStructureElements", operation); }
            for (var p = state.FirstPage; p is not null; p = p.Next)
            {
                Node(); if (p.Active is not null) throw new InvalidOperationException("Structure sequences must be balanced before saving.");
                if (p.NextMcid < 0 || !p.HasParentKey && p.NextMcid != 0) throw Invalid();
                if (p.Stream is null && p.NextMcid != 0 && UsePatternPageScope(p.Page))
                {
                    if (p.Page.Copied is not null || PatternPageScopeObject(p.Page) == 0)
                        throw StructureBoundary(operation, "I46-structure-stream-relocation");
                }
                if (p.HasParentKey) { pageTotal = checked(pageTotal + 1); parentEntries = checked(parentEntries + 1L + p.NextMcid); }
                RequireCapacity(options.MaxStructureParentTreeEntries, parentEntries, "MaxStructureParentTreeEntries", operation);
            }
            for (var r = state.FirstRoot; r is not null; r = r.Next) { Node(); rootCount = checked(rootCount + 1); }
            plan.Elements = Array<StructureSaveElement>(count);
            plan.Roots = Array<int>(rootCount, 4); plan.Pages = Array<StructureSavePage>(pageTotal);
            Reserve(checked(256L + 64L * count));
            var elements = new Dictionary<AuthoredStructureNode, int>(count, ReferenceEqualityComparer.Instance);
            Reserve(checked(256L + 128L * pageTotal));
            var pageRows = new Dictionary<Page, int>(pageTotal, ReferenceEqualityComparer.Instance);
            plan.PageKeys = new(pageTotal, ReferenceEqualityComparer.Instance);
            Reserve(256L+128L*pageTotal);plan.StreamKeys=new(ReferenceEqualityComparer.Instance);
            int at = 0;
            for (var n = state.FirstElement; n is not null; n = n.NextElement)
            {
                Node(); if (!ReferenceEquals(n.State, state) || !elements.TryAdd(n, at++)) throw Invalid();
                RequireCapacity(options.MaxStructureDepth, n.Depth, "MaxStructureDepth", operation);
            }
            int firstElementObject = nextObject;
            for (int i = 0; i < count; i++) { work(1); _ = Number(); }
            plan.ParentTreeObject = Number();
            at = 0;
            for (var p = state.FirstPage; p is not null; p = p.Next)
            {
                work(1); if (!p.HasParentKey) continue;
                if(p.Stream is null)
                {
                    if (!pageRows.TryAdd(p.Page, at)) throw Invalid();
                    var generatedForm = p.NextMcid == 0 ? 0 : PatternPageScopeObject(p.Page);
                    if (generatedForm == 0 && !plan.PageKeys.TryAdd(p.Page, at)) throw Invalid();
                }
                else if(!plan.StreamKeys.TryAdd(p.Stream,at))throw Invalid();
                Node(p.NextMcid + 1L); var parents = Array<int>(p.NextMcid, 4);
                int generatedScopeObject=p.Stream is null&&p.NextMcid!=0?PatternPageScopeObject(p.Page):0;
                int streamObject=generatedScopeObject!=0?generatedScopeObject:p.Stream is null?0:StructureTargetObjectNumber(p.Stream,work);
                if(p.Stream is not null&&streamObject<=0)throw Invalid();
                CopiedPdfValue? output=null;
                if(p.Stream is CopiedPdfObject nativeStream)
                {
                    var body=nativeStream.FormOutputValue??nativeStream.Value;int retained=0;
                    foreach(var entry in body.Entries){work(1);if(!CopiedKey(entry.Name,"StructParents",work))retained++;}
                    var entries=Array<CopiedPdfEntry>(retained+1,24);int e=0;
                    foreach(var entry in body.Entries){work(1);if(!CopiedKey(entry.Name,"StructParents",work))entries[e++]=entry;}
                    Reserve(288);entries[e]=new("StructParents"u8.ToArray(),new(CopiedPdfKind.Number,integer:at,real:at));output=new(CopiedPdfKind.Dictionary,entries:entries);
                }
                Reserve(160); plan.Pages[at] = new(at, PageObject(p.Page), parents,
                    generatedScopeObject!=0?p.Page:p.Stream,streamObject,output,p.Page,generatedScopeObject!=0); at++;
            }
            if (patternScopeObjectsByPage is not null)
            {
                System.Array.Clear(patternScopeObjectsByPage); patternScopeObjectsByPage = null;
                Release(patternMapStorage); patternMapStorage = 0;
            }
            plan.Objects=Array<StructureSaveObject>(objectTotal,48);Reserve(256+128L*objectTotal);plan.ObjectKeys=new(ReferenceEqualityComparer.Instance);
            at=0;
            for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
            {
                Node();int key=pageTotal+at;int number=StructureTargetObjectNumber(binding.Target,work);
                if(number<=0 || !plan.ObjectKeys.TryAdd(binding.Target,at))throw Invalid();
                CopiedPdfValue? output=null;
                if(binding.Target is CopiedPdfObject native)
                {
                    var body=native.FormOutputValue??native.Value;int retained=0;
                    foreach(var entry in body.Entries){work(1);if(!CopiedKey(entry.Name,"StructParent",work))retained++;}
                    var entries=Array<CopiedPdfEntry>(retained+1,24);int e=0;
                    foreach(var entry in body.Entries){work(1);if(!CopiedKey(entry.Name,"StructParent",work))entries[e++]=entry;}
                    Reserve(256);entries[e]=new("StructParent"u8.ToArray(),new(CopiedPdfKind.Number,integer:key,real:key));output=new(CopiedPdfKind.Dictionary,entries:entries);
                }
                Reserve(96);plan.Objects[at++]=new(key,ElementObject(binding.Owner),number,binding.Target,output);
            }
            at = 0;
            for (var r = state.FirstRoot; r is not null; r = r.Next)
            {
                work(1); if (r is not AuthoredStructureNode root || root.Parent is not null) throw Invalid();
                plan.Roots[at++] = ElementObject(root);
            }
            at = 0;
            for (var n = state.FirstElement; n is not null; n = n.NextElement)
            {
                work(1); var metadata = n.Metadata;
                if (!roleMeaningMatches(metadata.Role, metadata.ResolvedRole)) throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-055");
                int children = 0;
                for (var k = n.FirstChild; k is not null; k = k.Next) { Node(); children = checked(children + 1); }
                var frozen = Array<StructureSaveItem>(children, 32); int childAt = 0;
                for (var k = n.FirstChild; k is not null; k = k.Next)
                {
                    work(1);
                    if (k is AuthoredStructureNode child)
                    {
                        if (!ReferenceEquals(child.Parent, n)) throw Invalid();
                        frozen[childAt++] = new(ElementObject(child), 0, 0);
                    }
                    else if(k is AuthoredStructureObjectItem obj)
                    {
                        RequireCapacity(options.MaxStructureContentItems,++items,"MaxStructureContentItems",operation);
                        if(!plan.ObjectKeys.TryGetValue(obj.Binding.Target,out int row)||!ReferenceEquals(obj.Binding.Owner,n))throw Invalid();
                        frozen[childAt++]=new(0,PageObject(obj.Page),0,plan.Objects[row].Object);
                    }
                    else if (k is AuthoredStructureMarkedItem marked)
                    {
                        RequireCapacity(options.MaxStructureContentItems, ++items, "MaxStructureContentItems", operation);
                        int row;
                        if(marked.Stream is null){if(!pageRows.TryGetValue(marked.Page,out row))throw Invalid();}
                        else if(!plan.StreamKeys.TryGetValue(marked.Stream,out row))throw Invalid();
                        var page = plan.Pages[row];
                        if ((uint)marked.Mcid >= (uint)page.Parents.Length || page.Parents[marked.Mcid] != 0) throw Invalid();
                        page.Parents[marked.Mcid] = ElementObject(n);
                        int streamOwner=0;
                        if(marked.StreamOwner)
                        {
                            AuthoredStructurePage? domain=null;
                            for(var scope=state.FirstPage;scope is not null;scope=scope.Next){work(1);if(ReferenceEquals(scope.Stream,marked.Stream)){domain=scope;break;}}
                            if(domain?.AppearanceOwner is not { } owner||(streamOwner=StructureTargetObjectNumber(owner,work))<=0)throw Invalid();
                        }
                        frozen[childAt++] = new(0, page.PageObject, marked.Mcid,StreamObject:page.StreamObject,StreamOwnerObject:streamOwner);
                    }
                    else throw Invalid();
                }
                if (metadata.ElementId is { } id)
                {
                    ids++; var copy = Array<byte>(id.Length, 1);
                    for (int i = 0; i < copy.Length; i++) { work(1); copy[i] = id[i]; }
                    Reserve(256); metadata = metadata with { ElementId = copy };
                }
                Reserve(128); plan.Elements[at++] = new(ElementObject(n), n.Parent is null ? plan.RootObject : ElementObject(n.Parent),
                    n.StoredPage is null ? 0 : PageObject(n.StoredPage), metadata, frozen,n.Revision,n.Attributes,n.AttributeClasses);
            }
            plan.Roles = Array<StructureSaveRole>(state.RoleMap.Length);
            for (int i = 0; i < plan.Roles.Length; i++)
            {
                Node(); var role = state.RoleMap[i]; ValidateName(role.Role); ValidateName(role.MappedRole);
                Reserve(96); plan.Roles[i] = new(role.Role, role.MappedRole);
            }
            foreach (var element in plan.Elements) ValidateName(element.Metadata.Role);
            plan.IdOrder = Array<int>(ids, 4); int idAt = 0;
            for (int i = 0; i < plan.Elements.Length; i++) { work(1); if (plan.Elements[i].Metadata.ElementId is not null) plan.IdOrder[idAt++] = i; }
            if (ids != 0)
            {
                plan.IdTreeObject = Number(); var temporary = Array<int>(ids, 4);
                for (long width = 1; width < ids; width *= 2)
                {
                    for (long start = 0; start < ids; start += 2 * width)
                    {
                        int left = (int)start, middle = (int)Math.Min(start + width, ids), right = middle, end = (int)Math.Min(start + 2 * width, ids);
                        for (int dest = left; dest < end; dest++)
                        { work(1); temporary[dest] = left < middle && (right >= end || CompareIds(plan.IdOrder[left], plan.IdOrder[right]) <= 0) ? plan.IdOrder[left++] : plan.IdOrder[right++]; }
                    }
                    for (int i = 0; i < ids; i++) { work(1); plan.IdOrder[i] = temporary[i]; }
                }
                for (int i = 1; i < ids; i++) if (CompareIds(plan.IdOrder[i - 1], plan.IdOrder[i]) == 0) throw Invalid();
                work(ids); System.Array.Clear(temporary);
                Release(ImportArrayStorage(ids, 4));
            }
            Reserve(1024);
            try{StageStructureAttributeSave(plan,state,Number,Reserve,Release,work,Node,check,operation);}
            finally{Release(1024);}
            RequireCapacity(options.MaxIndirectObjects, (long)nextObject - 1, "MaxIndirectObjects", operation);
            plan.ObjectBytes = Array<long>(StructureObjectCount(plan), 8);
            check(); plan.NextObject = nextObject; plan.Storage = storage; return plan;

            int ElementObject(AuthoredStructureNode node)
            { work(1); return elements.TryGetValue(node, out int index) ? checked(firstElementObject + index) : throw Invalid(); }
            int CompareIds(int a, int b)
            {
                var left = plan.Elements[a].Metadata.ElementId!; var right = plan.Elements[b].Metadata.ElementId!;
                for (int i = 0; i < Math.Min(left.Length, right.Length); i++) { work(1); int c = left[i].CompareTo(right[i]); if (c != 0) return c; }
                work(1); return left.Length.CompareTo(right.Length);
            }
        }
        catch
        {
            if (patternScopeObjectsByPage is not null) System.Array.Clear(patternScopeObjectsByPage);
            plan?.Clear(); release(storage); throw;
        }

        int Number() { work(1); RequireCapacity(options.MaxIndirectObjects, nextObject, "MaxIndirectObjects", operation); return checked(nextObject++); }
        int PageObject(Page page) { work(1); int value = actualPageObject(page); if (value <= 0) throw Invalid(); return value; }
        void Reserve(long bytes) { reserve(bytes); storage = checked(storage + bytes); }
        void Release(long bytes) { release(bytes); storage -= bytes; }
        T[] Array<T>(int length, int size = 8)
        { if (length < 0 || length > System.Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation); Reserve(ImportArrayStorage(length, size)); work(length); return new T[length]; }
        void Node(long amount = 1) { work(amount); RequireCapacity(options.MaxStructureNodes, nodes = checked(nodes + amount), "MaxStructureNodes", operation); }
        void ValidateName(string value) { foreach (char ch in value) { work(1); if (ch > 255) throw Invalid(); } }
        int PatternPageScopeObject(Page page)
        {
            work(1);
            if (patternScopeObjectsByPage is null || (uint)page.Index >= (uint)patternScopeObjectsByPage.Length
                || !ReferenceEquals(pages[page.Index], page)) return 0;
            return patternScopeObjectsByPage[page.Index];
        }
        static InvalidOperationException Invalid() => new("The retained structure graph cannot be serialized.");
    }
}
