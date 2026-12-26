namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureAttributeRevisionPlan(AuthoredStructureState state,
        (AuthoredStructureNode Node,long Revision)[] updates,long addedNodes)
    {
        internal void Apply()
        {
            foreach(var update in updates)update.Node.Revision=update.Revision;
            state.Nodes+=addedNodes;state.Snapshot=null;
        }
    }

    private sealed class StructureAttributeRevisionScope(PdfDocumentBuilder owner):IDisposable
    {
        internal long Storage;
        internal StructureAttributeRevisionPlan? Plan;
        internal void Apply()=>Plan?.Apply();
        public void Dispose(){Plan=null;owner.liveStorage-=Storage;Storage=0;}
    }

    private StructureAttributeRevisionScope? StageStructureAttributeRevisionScope(Action<long> work,Action check,
        string operation,Func<AuthoredStructureNode,bool> changed,long? proposedNodes=null)
    {
        if(authoredStructure is not { } state)return null;
        check();RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,64,"MaxAccountedStorageBytes",operation);
        liveStorage+=64;var scope=new StructureAttributeRevisionScope(this){Storage=64};
        try
        {
            void Reserve(long amount){check();RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,amount,"MaxAccountedStorageBytes",operation);liveStorage+=amount;scope.Storage+=amount;}
            var c=new StructureImportContext(StructureResourceLimits.From(options),Reserve,work,check,operation);
            scope.Plan=StageStructureAttributeRevisions(c,state,changed,proposedNodes??state.Nodes);
            return scope;
        }
        catch{scope.Dispose();throw;}
    }

    private bool StructureAttributeNodeTouchesPage(AuthoredStructureNode node,Page page,Action<long> work)
    {
        if(ReferenceEquals(node.StoredPage,page))return true;
        for(var child=node.FirstChild;child is not null;child=child.Next)
        {
            work(1);
            if(child is AuthoredStructureMarkedItem marked&&ReferenceEquals(marked.Page,page)
                ||child is AuthoredStructureObjectItem obj&&ReferenceEquals(obj.Page,page))return true;
        }
        return false;
    }

    private StructureAttributeRevisionScope? StageStructureContentRevision(DrawingSurface surface,Action<long> work,
        Action check,string operation)
        =>StageStructureAttributeRevisionScope(work,check,operation,node=>
        {
            for(var domain=authoredStructure?.FirstPage;domain is not null;domain=domain.Next)
            {work(1);if(ReferenceEquals(domain.Surface,surface)&&ReferenceEquals(domain.Active,node))return true;}
            // Drawing into an already-associated whole Form changes its owners.
            for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
            {work(1);if(ReferenceEquals(binding.Target,surface)&&ReferenceEquals(binding.Owner,node))return true;}
            return false;
        });

    // Stage every ancestor once. Retained attachment revisions are never
    // rewritten to follow an edit, including a future revision becoming current.
    private StructureAttributeRevisionPlan? StageStructureAttributeRevisions(
        StructureImportContext c,AuthoredStructureState state,Func<AuthoredStructureNode,bool> changed,
        long proposedNodes)
    {
        c.Reserve(192);var affected=new HashSet<AuthoredStructureNode>();
        for(var node=state.FirstElement;node is not null;node=node.NextElement)
        {
            c.Work();if(!changed(node))continue;
            for(var ancestor=node;ancestor is not null;ancestor=ancestor.Parent)
            {
                c.Work();if(affected.Contains(ancestor))break;
                c.Reserve(128);affected.Add(ancestor);
            }
        }
        if(affected.Count==0)return null;
        var updates=c.Array<(AuthoredStructureNode,long)>(affected.Count,24);int at=0;long added=0;
        foreach(var node in affected)
        {
            c.Work();long next=NextStructureAttributeRevision(node.Revision,n=>c.Work(n),c.Unsupported,node.Attributes,node.AttributeClasses);
            if(node.Revision is null){added=checked(added+1);c.Reserve(32);}
            updates[at++]=(node,next);
        }
        c.Bound(checked(proposedNodes+added),c.Limits.MaxStructureNodes,"MaxStructureNodes");
        // Publication contains only prepaid assignments and cannot fail.
        c.Work(affected.Count+1L);c.Reserve(64);
        return new(state,updates,added);
    }

    private StructureAttributeRevisionPlan? StageStructureAttributeRevisions(PatternOperation operation,
        AuthoredStructureNode? changed,long proposedNodes)
    {
        if(changed is null)return null;
        var c=new StructureImportContext(StructureResourceLimits.From(options),operation.Reserve,operation.Charge,operation.Check,operation.Name);
        return StageStructureAttributeRevisions(c,changed.State,node=>ReferenceEquals(node,changed),proposedNodes);
    }
}
