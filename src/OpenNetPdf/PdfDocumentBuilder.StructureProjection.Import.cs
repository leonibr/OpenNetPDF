namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Projection preserves every element edge and raw metadata. Only actual
    // page-bound content edges and a node's own stored Pg may be excluded.
    private static void StructureProjectImportComponent(StructureImportContext c,StructureImportPlan plan,AuthoredStructureState state,
        PdfStructureElementInfo root,List<int>?[] positions,Page[] stagedPages,int occurrence,SortedSet<byte[]> ids,Func<PdfStructureObjectReferenceInfo,int,object>? resolveObject,
        Func<PdfStructureMarkedContentInfo,int,object>? resolveStream,StructureImportStream[] streams,bool project=true)
    {
        c.Reserve(256);var changed=new HashSet<AuthoredStructureNode>(ReferenceEqualityComparer.Instance);
        var frames=new List<StructureImportCloneFrame>();var first=Clone(root,null,1);
        if(plan.LastRoot is null)plan.FirstRoot=first;else plan.LastRoot.Next=first;plan.LastRoot=first;
        Push(root,first);
        while(frames.Count!=0)
        {
            c.Work();var frame=frames[^1];
            if(frame.Next==frame.Source.Children.Count){frames.RemoveAt(frames.Count-1);continue;}
            var source=frame.Source.Children[frame.Next++];AuthoredStructureItem item;
            if(source is PdfStructureElementInfo child)
            {
                var node=Clone(child,frame.Target,checked(frame.Target.Depth+1));item=node;Append(frame.Target,item);Push(child,node);
            }
            else if(source is PdfStructureMarkedContentInfo marked&&marked.Scope==PdfStructureStreamScope.Page&&marked.StreamIndex is null)
            {
                if(marked.MarkedContentId<0)throw new InvalidOperationException("Invalid detached marked-content identity.");
                if(TryPage(marked.PageIndex) is not { } page){Changed(frame.Target);continue;}
                c.Content();c.Reserve(96);item=new AuthoredStructureMarkedItem(page,marked.MarkedContentId);Append(frame.Target,item);
            }
            else if(source is PdfStructureMarkedContentInfo streamItem&&streamItem.Scope is PdfStructureStreamScope.FormXObject or PdfStructureStreamScope.AnnotationAppearance&&streamItem.StreamIndex is { } streamIndex)
            {
                if(TryPage(streamItem.PageIndex) is not { } page){Changed(frame.Target);continue;}
                if(resolveStream is null)throw c.Unsupported("I46-stream-rendering-domain");
                if((uint)streamIndex>=(uint)streams.Length||streamItem.MarkedContentId<0)throw new InvalidOperationException("Invalid detached stream identity.");
                var facts=streams[streamIndex];object target=resolveStream(streamItem,occurrence);
                AuthoredStructurePage? scope=null;
                for(var current=plan.FirstPage;current is not null;current=current.Next)
                {c.Work();if(ReferenceEquals(current.Stream,target)){scope=current;break;}}
                if(scope is null)
                {
                    if(facts.PageIndex!=streamItem.PageIndex||facts.InverseArrayLength<0)throw new InvalidOperationException("Invalid detached stream domain.");
                    c.Parent(checked(1L+facts.InverseArrayLength));c.Node();c.Reserve(192);
                    scope=new(page,facts.InverseArrayLength,true,target);
                    if(streamItem.Scope==PdfStructureStreamScope.AnnotationAppearance)
                    {
                        if(resolveObject is null||streamItem.AnnotationIndex is not { } annotation||streamItem.AppearanceKind is not { } kind)throw c.Unsupported("I46-appearance-stream-owner-domain");
                        c.Reserve(128);scope.AppearanceOwner=resolveObject(new(streamItem.PageIndex,PdfStructureObjectKind.Annotation,annotation,0),occurrence);
                        scope.AppearanceKind=kind;
                        if(facts.AppearanceStateName is { } stateBytes){c.Text(stateBytes.Length);scope.AppearanceStateName=c.Array<byte>(stateBytes.Length,1);for(int i=0;i<stateBytes.Length;i++){c.Work();scope.AppearanceStateName[i]=stateBytes[i];}}
                    }
                    if(plan.LastPage is null)plan.FirstPage=scope;else plan.LastPage.Next=scope;plan.LastPage=scope;
                }
                else if(!ReferenceEquals(scope.Page,page))throw c.Unsupported("I46-stream-rendering-domain");
                c.Content();c.Reserve(112);item=new AuthoredStructureMarkedItem(page,streamItem.MarkedContentId,target,streamItem.HasNativeStreamOwner);Append(frame.Target,item);
            }
            else if(source is PdfStructureObjectReferenceInfo obj)
            {
                if(TryPage(obj.PageIndex) is not { } page){Changed(frame.Target);continue;}
                if(resolveObject is null)throw c.Unsupported("I46-object-rendering-domain");
                object target=resolveObject(obj,occurrence);StructureObjectBinding? binding=null;
                for(var owned=plan.FirstObject;owned is not null;owned=owned.Next)
                {c.Work();if(ReferenceEquals(owned.Target,target)){if(!ReferenceEquals(owned.Owner,frame.Target))throw c.Unsupported("I46-object-rendering-domain");binding=owned;break;}}
                if(binding is null)
                {
                    c.Parent(2);c.Node();c.Reserve(192);binding=new(target,obj.Kind,frame.Target);
                    if(plan.LastObject is null)plan.FirstObject=binding;else plan.LastObject.Next=binding;plan.LastObject=binding;
                }
                c.Content();c.Reserve(96);item=new AuthoredStructureObjectItem(page,binding);Append(frame.Target,item);
            }
            else throw c.Unsupported("I46-structure-component-cut");
        }
        foreach(var node in changed){c.Work();if(node.Revision is null)c.Node();c.Reserve(16);
            node.Revision=NextStructureAttributeRevision(node.Revision,c.Work,boundary=>c.Unsupported(boundary),node.Attributes,node.AttributeClasses);}
        AuthoredStructureNode Clone(PdfStructureElementInfo source,AuthoredStructureNode? parent,int depth)
        {
            c.Depth(depth);c.Element();var metadata=StructureImportMetadata(c,source);
            StructureImportMeaning(c,plan.Roles,metadata.Role,metadata.ResolvedRole);
            if(metadata.ElementId is { } id)
            {c.Reserve(128);if(!ids.Add(id))throw c.Unsupported("I46-structure-id-collision");}
            c.Reserve(256);var node=new AuthoredStructureNode(state,metadata,parent,depth)
            {StoredPage=source.PageIndex is { } page?TryPage(page):null,Revision=source.Revision,Attributes=source.Attributes,
                AttributeClasses=RebindStructureAttributeClasses(c,source.AttributeClasses,plan.ClassMap)};
            RetainStructureAttributeAttachments(c,node.Attributes,node.AttributeClasses,node.Revision);
            if(source.PageIndex is not null&&node.StoredPage is null)Changed(node);
            // This chain is always preorder. Snapshot/save planning can consume
            // it iteratively without changing any pre-existing live handle.
            if(plan.LastElement is null)plan.FirstElement=node;else plan.LastElement.NextElement=node;plan.LastElement=node;return node;
        }
        void Push(PdfStructureElementInfo source,AuthoredStructureNode target)
        {c.Reserve(64);c.Add(frames,new StructureImportCloneFrame(source,target));}
        void Changed(AuthoredStructureNode node){
            for(AuthoredStructureNode? current=node;current is not null;current=current.Parent){c.Work();if(changed.Contains(current))break;c.Node();c.Reserve(128);changed.Add(current);}
        }
        Page? TryPage(int source)
        {
            c.Work();if((uint)source>=(uint)positions.Length)throw new InvalidOperationException("Invalid detached structure page.");
            if(positions[source] is not { } slots||(uint)occurrence>=(uint)slots.Count)
            {if(!project)throw new InvalidOperationException("Invalid detached structure occurrence.");return null;}
            return stagedPages[slots[occurrence]];
        }
        static void Append(AuthoredStructureNode target,AuthoredStructureItem item)
        {if(target.LastChild is null)target.FirstChild=item;else target.LastChild.Next=item;target.LastChild=item;}
    }

}
