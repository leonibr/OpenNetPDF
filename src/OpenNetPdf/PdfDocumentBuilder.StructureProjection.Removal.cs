namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct StructureProjectionChildren(AuthoredStructureNode Node,AuthoredStructureItem[] Children,bool ClearPage);

    private sealed class StructureProjectionRemovalPlan(AuthoredStructureState state)
    {
        internal StructureProjectionChildren[] Children=[];
        internal AuthoredStructurePage[] Domains=[],RetiredDomains=[];
        internal StructureObjectBinding[] Objects=[],RetiredObjects=[];
        internal long Storage,ContentItems,ParentTreeEntries;
        internal StructureAttributeRevisionPlan? Revisions;

        // All array walks are charged during staging. Nodes, metadata, IDs,
        // parent links, preorder identities and public live handles stay intact.
        internal void Apply()
        {
            foreach(var row in Children)
            {
                if(row.ClearPage)row.Node.StoredPage=null;
                row.Node.FirstChild=row.Children.Length==0?null:row.Children[0];
                row.Node.LastChild=row.Children.Length==0?null:row.Children[^1];
                for(int i=0;i<row.Children.Length;i++)row.Children[i].Next=i+1==row.Children.Length?null:row.Children[i+1];
            }
            for(int i=0;i<Domains.Length;i++)Domains[i].Next=i+1==Domains.Length?null:Domains[i+1];
            foreach(var domain in RetiredDomains)domain.Next=null;
            state.FirstPage=Domains.Length==0?null:Domains[0];state.LastPage=Domains.Length==0?null:Domains[^1];
            for(int i=0;i<Objects.Length;i++)Objects[i].Next=i+1==Objects.Length?null:Objects[i+1];
            foreach(var binding in RetiredObjects)binding.Next=null;
            state.FirstObject=Objects.Length==0?null:Objects[0];state.LastObject=Objects.Length==0?null:Objects[^1];
            state.ContentItems=ContentItems;state.ParentTreeEntries=ParentTreeEntries;state.Snapshot=null;
            Revisions?.Apply();
        }
        internal void Clear(){Children=[];Domains=RetiredDomains=[];Objects=RetiredObjects=[];Revisions=null;}
    }

    // The caller stages actual navigation first. retainAnnotation observes that
    // candidate's stable identities and charges its own lookup work. The retired
    // lists also feed output-key/resource retirement before the outer commit;
    // publishing only this semantic plan is not a complete removal transaction.
    private StructureProjectionRemovalPlan? StageStructureProjectionRemoval(Page removed,
        StructureResourceLimits limits,Action<long> reserve,Action<long> work,Action check,string operation,
        Func<object,bool>? retainAnnotation=null)
    {
        check();if(authoredStructure is not { } state)return null;
        var c=new StructureImportContext(limits,reserve,work,check,operation);c.Reserve(256);
        var plan=new StructureProjectionRemovalPlan(state){ContentItems=state.ContentItems,ParentTreeEntries=state.ParentTreeEntries};
        int nodes=0,domains=0,bindings=0;
        for(var node=state.FirstElement;node is not null;node=node.NextElement){c.Work();c.Depth(node.Depth);nodes=checked(nodes+1);}
        for(var domain=state.FirstPage;domain is not null;domain=domain.Next)
        {
            c.Work();domains=checked(domains+1);
            if(domain.Active is not null)throw new InvalidOperationException("Structure sequences must be closed before projecting pages.");
            if(domain.Stream is GroupRecording group&&group.Handle is null)throw new InvalidOperationException("Structured groups must be completed before projecting pages.");
        }
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next){c.Work();bindings=checked(bindings+1);}
        c.Bound(state.Elements,limits.MaxStructureElements,"MaxStructureElements");
        c.Bound(state.Nodes,limits.MaxStructureNodes,"MaxStructureNodes");
        c.Bound(state.TextBytes,limits.MaxStructureTextBytes,"MaxStructureTextBytes");
        c.Bound(state.ContentItems,limits.MaxStructureContentItems,"MaxStructureContentItems");
        c.Bound(state.ParentTreeEntries,limits.MaxStructureParentTreeEntries,"MaxStructureParentTreeEntries");
        var keptDomains=c.Array<AuthoredStructurePage>(domains,IntPtr.Size);var retiredDomains=c.Array<AuthoredStructurePage>(domains,IntPtr.Size);int kd=0,rd=0;
        for(var domain=state.FirstPage;domain is not null;domain=domain.Next)
        {
            c.Work();bool keep=!ReferenceEquals(domain.Page,removed);
            if(keep&&domain.AppearanceOwner is { } owner&&retainAnnotation is not null){c.Work();keep=retainAnnotation(owner);}
            if(keep)keptDomains[kd++]=domain;
            else{retiredDomains[rd++]=domain;if(domain.HasParentKey)plan.ParentTreeEntries=checked(plan.ParentTreeEntries-1L-domain.NextMcid);}
        }
        plan.Domains=Copy(keptDomains,kd);plan.RetiredDomains=Copy(retiredDomains,rd);
        plan.Children=c.Array<StructureProjectionChildren>(nodes,24);int n=0;
        for(var node=state.FirstElement;node is not null;node=node.NextElement)
        {
            c.Work();int count=0;for(var child=node.FirstChild;child is not null;child=child.Next){c.Work();if(Keep(child))count++;}
            var children=c.Array<AuthoredStructureItem>(count,IntPtr.Size);int at=0;
            for(var child=node.FirstChild;child is not null;child=child.Next)
            {c.Work();if(Keep(child))children[at++]=child;else plan.ContentItems=checked(plan.ContentItems-1);}
            plan.Children[n++]=new(node,children,ReferenceEquals(node.StoredPage,removed));
        }
        var keptObjects=c.Array<StructureObjectBinding>(bindings,IntPtr.Size);var retiredObjects=c.Array<StructureObjectBinding>(bindings,IntPtr.Size);int ko=0,ro=0;
        for(var binding=state.FirstObject;binding is not null;binding=binding.Next)
        {
            c.Work();bool keep=false;
            foreach(var row in plan.Children)foreach(var child in row.Children){c.Work();if(child is AuthoredStructureObjectItem obj&&ReferenceEquals(obj.Binding,binding))keep=true;}
            if(keep)keptObjects[ko++]=binding;else{retiredObjects[ro++]=binding;plan.ParentTreeEntries=checked(plan.ParentTreeEntries-2);}
        }
        plan.Objects=Copy(keptObjects,ko);plan.RetiredObjects=Copy(retiredObjects,ro);
        plan.Revisions=StageStructureAttributeRevisions(c,state,Changed,state.Nodes);
        if(plan.ContentItems<0||plan.ParentTreeEntries<0)throw new InvalidOperationException("Invalid retained structure accounting.");
        c.Work(checked(1L+2L*nodes+domains+bindings+state.ContentItems));c.Check();plan.Storage=c.Storage;return plan;

        bool Keep(AuthoredStructureItem item)
        {
            c.Work();if(item is AuthoredStructureNode)return true;
            if(item is AuthoredStructureObjectItem obj)
            {if(ReferenceEquals(obj.Page,removed))return false;if(obj.Binding.Kind!=PdfStructureObjectKind.Annotation||retainAnnotation is null)return true;c.Work();return retainAnnotation(obj.Binding.Target);}
            if(item is not AuthoredStructureMarkedItem marked)throw new InvalidOperationException("Invalid owned structure item.");
            if(ReferenceEquals(marked.Page,removed))return false;
            if(marked.Stream is null)return true;
            foreach(var domain in plan.Domains){c.Work();if(ReferenceEquals(domain.Page,marked.Page)&&ReferenceEquals(domain.Stream,marked.Stream))return true;}
            return false;
        }
        bool Changed(AuthoredStructureNode node)
        {
            foreach(var row in plan.Children)
            {
                c.Work();if(!ReferenceEquals(row.Node,node))continue;
                if(row.ClearPage)return true;
                int count=0;for(var item=node.FirstChild;item is not null;item=item.Next){c.Work();count++;}
                return count!=row.Children.Length;
            }
            throw new InvalidOperationException("Missing structure removal row.");
        }
        T[] Copy<T>(T[] source,int count)
        {var result=c.Array<T>(count,IntPtr.Size);for(int i=0;i<count;i++){c.Work();result[i]=source[i];}return result;}
    }
}
