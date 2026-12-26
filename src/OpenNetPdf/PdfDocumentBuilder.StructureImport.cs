namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureImportContext(StructureResourceLimits limits,Action<long> reserve,Action<long> charge,Action check,string operation)
    {
        internal readonly StructureResourceLimits Limits=limits;
        internal readonly string Operation=operation;
        internal long Storage,Elements,Nodes,TextBytes,ContentItems,ParentTreeEntries;
        internal HashSet<PdfStructureAttributeObjectInfo>? RetainedAttributes;
        internal void Check()=>check();
        internal void Work(long n=1){do{check();long part=Math.Min(n,1024);charge(part);n-=part;}while(n!=0);}
        internal void Reserve(long n){check();reserve(n);Storage=checked(Storage+n);}
        internal void Node(long n=1){Nodes=checked(Nodes+n);Bound(Nodes,Limits.MaxStructureNodes,"MaxStructureNodes");Work(n);}
        internal void Bound(long n,long maximum,string name){check();if(n>maximum)throw new PdfException("ResourceLimitExceeded",Operation,limitName:name,featureId:"PDF-080");}
        internal void Element(){Elements=checked(Elements+1);Bound(Elements,Limits.MaxStructureElements,"MaxStructureElements");Node(2);}
        internal void Depth(int n)=>Bound(n,Limits.MaxStructureDepth,"MaxStructureDepth");
        internal void Text(long n){TextBytes=checked(TextBytes+n);Bound(TextBytes,Limits.MaxStructureTextBytes,"MaxStructureTextBytes");Work(n);}
        internal void Content(){ContentItems=checked(ContentItems+1);Bound(ContentItems,Limits.MaxStructureContentItems,"MaxStructureContentItems");Node(2);}
        internal void Parent(long n){ParentTreeEntries=checked(ParentTreeEntries+n);Bound(ParentTreeEntries,Limits.MaxStructureParentTreeEntries,"MaxStructureParentTreeEntries");Node(n);}
        internal T[] Array<T>(int count,int size=16)
        {if(count<0||count>System.Array.MaxLength)throw new PdfException("ResourceLimitExceeded",Operation,limitName:"MaxAccountedStorageBytes",featureId:"PDF-080");Reserve(96L+(long)count*size);Work(count);return new T[count];}
        internal void Add<T>(List<T> list,T value)
        {
            Work();if(list.Count==list.Capacity)
            {int size=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*list.Capacity));if(size<=list.Count)throw new PdfException("ResourceLimitExceeded",Operation,limitName:"MaxAccountedStorageBytes",featureId:"PDF-080");Reserve(64L+32L*size);list.Capacity=size;}
            list.Add(value);
        }
        internal PdfException Unsupported(string boundary)
        {var failure=new PdfException("UnsupportedFeature",Operation,featureId:"PDF-055");failure.Data["PdfLibrary.UnsupportedBoundary"]=boundary;return failure;}
    }

    private sealed class StructureImportPlan(PdfDocumentBuilder owner,AuthoredStructureState state)
    {
        internal AuthoredStructureNode? FirstElement,LastElement;
        internal AuthoredStructureItem? FirstRoot,LastRoot;
        internal AuthoredStructurePage? FirstPage,LastPage;
        internal StructureObjectBinding? FirstObject,LastObject;
        internal string? Language;
        internal PdfStructureMarkInfo? MarkInfo;
        internal PdfStructureMarkInfo? MarkInfoAfterAuthoring;
        internal PdfStructureRoleMapping[] Roles=[];
        internal PdfStructureAttributeClassInfo[]? ClassMap;
        internal long Storage,Elements,Nodes,TextBytes,ContentItems,ParentTreeEntries;
        internal long MarkInfoNodes,MarkInfoStorage;
        // Outer import owns the final check, source cleanup, retention commit
        // and destination guard. Apply is only infallible pointer publication.
        internal void Apply()
        {
            if(FirstRoot is not null){if(state.LastRoot is null)state.FirstRoot=FirstRoot;else state.LastRoot.Next=FirstRoot;state.LastRoot=LastRoot;}
            if(FirstElement is not null){if(state.LastElement is null)state.FirstElement=FirstElement;else state.LastElement.NextElement=FirstElement;state.LastElement=LastElement;}
            if(FirstPage is not null){if(state.LastPage is null)state.FirstPage=FirstPage;else state.LastPage.Next=FirstPage;state.LastPage=LastPage;}
            if(FirstObject is not null){if(state.LastObject is null)state.FirstObject=FirstObject;else state.LastObject.Next=FirstObject;state.LastObject=LastObject;}
            state.DocumentLanguage=Language;state.MarkInfo=MarkInfo;state.MarkInfoAfterAuthoring=MarkInfoAfterAuthoring;state.RoleMap=Roles;state.ClassMap=ClassMap;
            state.Elements=Elements;state.Nodes=Nodes;state.TextBytes=TextBytes;state.ContentItems=ContentItems;state.ParentTreeEntries=ParentTreeEntries;
            state.MarkInfoNodes=MarkInfoNodes;state.MarkInfoStorage=MarkInfoStorage;
            state.Snapshot=null;
            owner.authoredStructure=state;Clear();
        }
        internal void Clear(){FirstElement=LastElement=null;FirstRoot=LastRoot=null;FirstPage=LastPage=null;FirstObject=LastObject=null;Language=null;MarkInfo=MarkInfoAfterAuthoring=null;Roles=[];ClassMap=null;MarkInfoNodes=MarkInfoStorage=0;}
    }

    private StructureImportPlan? StageStructureImport(StructureImportData source,int[] selection,Page[] stagedPages,
        StructureResourceLimits limits,int previousDestinationPageCount,Action<long> reserve,Action<long> charge,Action check,string operation,Func<PdfStructureObjectReferenceInfo,int,object>? resolveObject=null,
        Func<PdfStructureMarkedContentInfo,int,object>? resolveStream=null,PdfStructureImportMode mode=PdfStructureImportMode.RequireClosedComponents)
    {
        check();if(selection.Length==0)return null;
        if(selection.Length!=stagedPages.Length||previousDestinationPageCount<0)throw new InvalidOperationException("Invalid staged structure page ownership.");
        limits=limits.Min(source.Limits);limits.Validate();var c=new StructureImportContext(limits,reserve,charge,check,operation);c.Reserve(1024);
        var state=authoredStructure??new AuthoredStructureState();
        c.Elements=state.Elements;c.Nodes=Math.Max(1,state.Nodes);c.TextBytes=state.TextBytes;c.ContentItems=state.ContentItems;c.ParentTreeEntries=state.ParentTreeEntries;
        c.Bound(c.Elements,limits.MaxStructureElements,"MaxStructureElements");c.Bound(c.Nodes,limits.MaxStructureNodes,"MaxStructureNodes");
        c.Bound(c.TextBytes,limits.MaxStructureTextBytes,"MaxStructureTextBytes");c.Bound(c.ContentItems,limits.MaxStructureContentItems,"MaxStructureContentItems");
        c.Bound(c.ParentTreeEntries,limits.MaxStructureParentTreeEntries,"MaxStructureParentTreeEntries");
        var plan=new StructureImportPlan(this,state);
        plan.MarkInfoNodes=state.MarkInfoNodes;plan.MarkInfoStorage=state.MarkInfoStorage;
        var positions=c.Array<List<int>?>(source.Pages.Count,IntPtr.Size);
        for(int slot=0;slot<selection.Length;slot++)
        {
            c.Work();int page=selection[slot];if((uint)page>=(uint)positions.Length||stagedPages[slot] is null)throw new InvalidOperationException("Invalid staged structure page ownership.");
            if(positions[page] is not { } list){c.Reserve(64);positions[page]=list=new();}c.Add(list,slot);
        }
        StructureImportClaims(c,source.Snapshot,state,previousDestinationPageCount,plan);
        if(plan.MarkInfo is { Marked:true } claim)
        {
            var fallback=state.MarkInfoAfterAuthoring;
            if(fallback is { Marked:false }&&fallback.Suspects==claim.Suspects&&fallback.UserProperties==claim.UserProperties)
                plan.MarkInfoAfterAuthoring=fallback;
            else
            {c.Node(4);c.Reserve(96);plan.MarkInfoNodes=checked(plan.MarkInfoNodes+4);plan.MarkInfoStorage=checked(plan.MarkInfoStorage+96);plan.MarkInfoAfterAuthoring=new(false,claim.Suspects,claim.UserProperties);}
        }
        else plan.MarkInfoAfterAuthoring=plan.MarkInfo;
        plan.Roles=StructureImportRoles(c,source.Snapshot,state);
        plan.ClassMap=StageStructureAttributeClassMerge(c,source.Snapshot.ClassMap,state.ClassMap);
        c.Reserve(128);var ids=new SortedSet<byte[]>(new StructureImportByteComparer(c));
        for(var node=state.FirstElement;node is not null;node=node.NextElement)
        {
            c.Work();c.Depth(node.Depth);if(node.Metadata.ElementId is { } id){c.Reserve(128);if(!ids.Add(id))throw c.Unsupported("I46-structure-id-collision");}
            StructureImportMeaning(c,plan.Roles,node.Metadata.Role,node.Metadata.ResolvedRole);
        }
        if(mode==PdfStructureImportMode.ProjectSelectedPages)
        {
            foreach(var layer in StageStructureProjectionLayers(c,source.Snapshot,positions))
                for(int occurrence=0;occurrence<layer.Count;occurrence++)
                    StructureProjectImportComponent(c,plan,state,layer.Root,positions,stagedPages,occurrence,ids,resolveObject,resolveStream,source.Streams);
        }
        else { _=StageStructureProjectionLayers(c,source.Snapshot,positions,false);foreach(var root in source.Snapshot.RootElements)
        {
            c.Work();c.Reserve(192);var stack=new List<PdfStructureElementInfo>();var pages=new HashSet<int>();c.Add(stack,root);
            while(stack.Count!=0)
            {
                c.Work();var node=stack[^1];stack.RemoveAt(stack.Count-1);
                if(node.PageIndex is { } stored)Page(stored);
                foreach(var item in node.Children)
                {
                    c.Work();if(item is PdfStructureElementInfo child)c.Add(stack,child);
                    else if(item is PdfStructureMarkedContentInfo marked&&(marked.Scope==PdfStructureStreamScope.Page&&marked.StreamIndex is null||marked.Scope is PdfStructureStreamScope.FormXObject or PdfStructureStreamScope.AnnotationAppearance&&marked.StreamIndex is not null))Page(marked.PageIndex);
                    else if(item is PdfStructureObjectReferenceInfo obj)Page(obj.PageIndex);
                    else throw c.Unsupported("I46-structure-component-cut");
                }
            }
            int occurrences=pages.Count==0?1:-1;
            foreach(int page in pages)
            {c.Work();int count=positions[page]?.Count??0;if(occurrences<0)occurrences=count;else if(count!=occurrences)throw c.Unsupported("I46-structure-component-cut");}
            for(int occurrence=0;occurrence<occurrences;occurrence++)
                StructureImportComponent(c,plan,state,root,positions,stagedPages,occurrence,ids,resolveObject,resolveStream,source.Streams);
            void Page(int index)
            {c.Work();if((uint)index>=(uint)positions.Length)throw new InvalidOperationException("Invalid detached structure page.");c.Reserve(96);pages.Add(index);}
        }}
        for(int slot=0;slot<selection.Length;slot++)
        {
            c.Work();var facts=source.Pages[selection[slot]];
            if(facts.OriginalParentTreeKey is null&&facts.InverseArrayLength is null)continue;
            if(facts.OriginalParentTreeKey is null||facts.InverseArrayLength is not { } length||length<0)throw new InvalidOperationException("Invalid detached structure inverse domain.");
            c.Parent(checked(1L+length));c.Node();c.Reserve(160);var page=new AuthoredStructurePage(stagedPages[slot],length,true);
            if(plan.LastPage is null)plan.FirstPage=page;else plan.LastPage.Next=page;plan.LastPage=page;
        }
        ValidateStructureAttributeImportCandidate(c,state,plan);
        c.Check();plan.Storage=c.Storage;plan.Elements=c.Elements;plan.Nodes=c.Nodes;plan.TextBytes=c.TextBytes;
        plan.ContentItems=c.ContentItems;plan.ParentTreeEntries=c.ParentTreeEntries;return plan;
    }
}
