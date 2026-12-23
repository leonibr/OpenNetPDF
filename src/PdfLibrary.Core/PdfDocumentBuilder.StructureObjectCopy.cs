namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Clone only resource paths reaching tagged XObjects. Encoded immutable
    // payloads and unrelated resources remain shared; semantic dictionaries do not.
    private Dictionary<int,Dictionary<CopiedPdfObject,CopiedPdfObject>>? CloneStructureObjectOccurrences(CopiedPdfBatch batch,StructureImportData source,int[] selection,
        CopiedPdfValue[] resources,CopiedPdfValue[] contents,int maxObjects,Action<long> reserve,Action<long> work,string operation)
    {
        if(source.Objects.Length==0&&source.Streams.Length==0)return null;
        reserve(768);var affected=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var targets=new HashSet<(long,int)>();
        foreach(var target in source.Objects){work(1);if(target.Kind!=PdfStructureObjectKind.Annotation){reserve(128);targets.Add((target.SourceObject,target.SourceGeneration));}}
        foreach(var target in source.Streams){work(1);reserve(128);targets.Add((target.SourceObject,target.SourceGeneration));}
        foreach(var obj in batch.Objects)
        {work(1);if(obj.SourceObject is { } sourceNumber&&targets.Contains((sourceNumber,obj.SourceGeneration))){reserve(128);affected.Add(obj);}}
        if(affected.Count==0)return null;
        reserve(256);var ownerObjects=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        foreach(var annotation in batch.AnnotationSlots){work(1);if(annotation.Annotation is { } owner){reserve(128);ownerObjects.Add(owner);}}
        foreach(var owner in batch.FormHierarchyObjects){work(1);reserve(128);ownerObjects.Add(owner);}
        foreach(var widget in batch.FormWidgets){work(1);if(widget.Widget.Target is { } owner){reserve(128);ownerObjects.Add(owner);}}
        if(batch.FormRoot?.Target is { } rootOwner){reserve(128);ownerObjects.Add(rootOwner);}
        reserve(256);var parents=new Dictionary<CopiedPdfObject,List<CopiedPdfObject>>(ReferenceEqualityComparer.Instance);
        foreach(var obj in batch.Objects)
        {work(1);if(!ownerObjects.Contains(obj))StructureDirectReferences(obj.Value,child=>{work(1);if(!parents.TryGetValue(child,out var list)){reserve(192);parents.Add(child,list=new());}reserve(96);list.Add(obj);},reserve,work,operation);}
        reserve(ImportArrayStorage(batch.Objects.Length,IntPtr.Size));var queue=new List<CopiedPdfObject>(batch.Objects.Length);queue.AddRange(affected);
        for(int i=0;i<queue.Count;i++)
            if(parents.TryGetValue(queue[i],out var list))foreach(var parent in list){work(1);if(affected.Add(parent)){reserve(128);queue.Add(parent);}}
        reserve(256);var maps=new Dictionary<int,Dictionary<CopiedPdfObject,CopiedPdfObject>>();var appended=new List<CopiedPdfObject>();
        for(int slot=0;slot<selection.Length;slot++)
        {
            int occurrence=0;for(int prior=0;prior<slot;prior++){work(1);if(selection[prior]==selection[slot])occurrence++;}
            if(occurrence==0)continue;
            if(!maps.TryGetValue(occurrence,out var map))
            {
                reserve(256+128L*affected.Count);map=new(ReferenceEqualityComparer.Instance);maps.Add(occurrence,map);
                foreach(var original in affected)
                {
                    work(1);if(batch.Objects.Length+appended.Count>=maxObjects)throw ContentLimit("MaxClosureObjects",operation);
                    reserve(512);var clone=new CopiedPdfObject(batch.Objects.Length+appended.Count,original.StreamKind)
                    {SourceObject=original.SourceObject,SourceGeneration=original.SourceGeneration,Stream=original.Stream,
                     BaseImage=original.BaseImage,MaskImage=original.MaskImage,ImageValidated=original.ImageValidated,
                     AnnotationPoints=original.AnnotationPoints,AnnotationCommands=original.AnnotationCommands,
                     AnnotationDecodedBytes=original.AnnotationDecodedBytes,AnnotationDepth=original.AnnotationDepth,
                     OptionalMetadata=original.OptionalMetadata,
                     PatternDecodedBytes=original.PatternDecodedBytes,PatternMeshRecords=original.PatternMeshRecords,
                     IccDecodedBytes=original.IccDecodedBytes,IndexedLookupBytes=original.IndexedLookupBytes};
                    map.Add(original,clone);reserve(96);appended.Add(clone);
                    if(clone.BaseImage)batch.BaseImageCount++;if(clone.MaskImage)batch.MaskImageCount++;
                }
                foreach(var pair in map){work(1);pair.Value.Value=RewriteStructureDirectValue(pair.Key.Value,map,reserve,work,operation);}
            }
            resources[slot]=RewriteStructureDirectValue(resources[slot],map,reserve,work,operation);
            contents[slot]=RewriteStructureDirectValue(contents[slot],map,reserve,work,operation);
            foreach(var annotation in batch.AnnotationSlots)
            {work(1);if(annotation.Occurrence==slot&&annotation.Annotation is { } owner)RewriteOwner(owner);}
            foreach(var widget in batch.FormWidgets)
            {work(1);if(widget.Page==slot&&widget.Widget.Target is { } owner)RewriteOwner(owner);}
            void RewriteOwner(CopiedPdfObject owner)
            {
                owner.Value=RewriteStructureDirectValue(owner.Value,map,reserve,work,operation);
                if(owner.FormOutputValue is { } output)owner.FormOutputValue=RewriteStructureDirectValue(output,map,reserve,work,operation);
            }
        }
        if(appended.Count==0)return maps;
        reserve(ImportArrayStorage(batch.Objects.Length+appended.Count,IntPtr.Size));var objects=new CopiedPdfObject[batch.Objects.Length+appended.Count];
        for(int i=0;i<batch.Objects.Length;i++){work(1);objects[i]=batch.Objects[i];}
        for(int i=0;i<appended.Count;i++){work(1);objects[batch.Objects.Length+i]=appended[i];}batch.Objects=objects;return maps;
    }

    private void BindStructureNavigationOccurrences(NavigationImportPlan plan,Page[] staged,int[] selection,
        Dictionary<int,Dictionary<CopiedPdfObject,CopiedPdfObject>>? maps,Action<long> reserve,Action<long> work,string operation)
    {
        if(maps is null||maps.Count==0)return;
        for(var page=plan.Links;page is not null;page=page.Next)
        {
            int slot=-1;for(int i=0;i<staged.Length;i++){work(1);if(ReferenceEquals(page.Page,staged[i])){slot=i;break;}}
            if(slot<0)continue;int occurrence=0;for(int i=0;i<slot;i++){work(1);if(selection[i]==selection[slot])occurrence++;}
            if(!maps.TryGetValue(occurrence,out var map))continue;
            foreach(var link in page.Links){work(1);if(link.Native is { } native)link.Native=RewriteStructureDirectValue(native,map,reserve,work,operation);}
        }
    }

    private void StructureDirectReferences(CopiedPdfValue root,Action<CopiedPdfObject> visit,Action<long> reserve,Action<long> work,string operation)
    {
        reserve(256);var stack=new Stack<(CopiedPdfValue Value,int Depth)>();stack.Push((root,0));
        while(stack.Count!=0)
        {
            work(1);var frame=stack.Pop();var value=frame.Value;
            if(frame.Depth>=CopiedEmitFrameCapacity)throw ContentLimit("MaxReferenceDepth",operation);
            if(value.Kind==CopiedPdfKind.Reference){visit(value.Target??throw new InvalidOperationException("A copied reference is unbound."));continue;}
            foreach(var child in value.Items){reserve(96);stack.Push((child,frame.Depth+1));}
            foreach(var child in value.Entries){reserve(96);stack.Push((child.Value,frame.Depth+1));}
        }
    }
    private CopiedPdfValue RewriteStructureDirectValue(CopiedPdfValue root,Dictionary<CopiedPdfObject,CopiedPdfObject> objects,Action<long> reserve,Action<long> work,string operation)
    {
        reserve(512);var done=new Dictionary<CopiedPdfValue,CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var stack=new Stack<(CopiedPdfValue Value,bool Ready,int Depth)>();stack.Push((root,false,0));
        while(stack.Count!=0)
        {
            work(1);var frame=stack.Pop();var value=frame.Value;if(done.ContainsKey(value))continue;
            if(frame.Depth>=CopiedEmitFrameCapacity)throw ContentLimit("MaxReferenceDepth",operation);
            if(value.Kind==CopiedPdfKind.Reference)
            {reserve(256);done.Add(value,objects.TryGetValue(value.Target!,out var target)?new(CopiedPdfKind.Reference,target:target){OptionalInlineNodes=value.OptionalInlineNodes,OptionalInlineTextBytes=value.OptionalInlineTextBytes}:value);continue;}
            if(value.Kind is not (CopiedPdfKind.Array or CopiedPdfKind.Dictionary)){reserve(128);done.Add(value,value);continue;}
            if(!frame.Ready)
            {
                reserve(96);stack.Push((value,true,frame.Depth));
                foreach(var child in value.Items){reserve(96);stack.Push((child,false,frame.Depth+1));}
                foreach(var child in value.Entries){reserve(96);stack.Push((child.Value,false,frame.Depth+1));}continue;
            }
            reserve(256+ImportArrayStorage(value.Items.Length,IntPtr.Size)+ImportArrayStorage(value.Entries.Length,24));
            var items=new CopiedPdfValue[value.Items.Length];var entries=new CopiedPdfEntry[value.Entries.Length];
            for(int i=0;i<items.Length;i++){work(1);items[i]=done[value.Items[i]];}
            for(int i=0;i<entries.Length;i++){work(1);entries[i]=new(value.Entries[i].Name,done[value.Entries[i].Value]);}
            done.Add(value,new(value.Kind,items:items,entries:entries){OptionalInlineNodes=value.OptionalInlineNodes,OptionalInlineTextBytes=value.OptionalInlineTextBytes});
        }
        return done[root];
    }

    private void RequireImportedStructureObjectOwnership(Page[] staged,(Page Page,AnnotationSlot[] Slots)[] annotations,
        StructureImportPlan? plan,Action<long> reserve,Action<long> work,string operation)
    {
        bool Owned(object target){for(var item=plan?.FirstObject;item is not null;item=item.Next){work(1);if(ReferenceEquals(item.Target,target))return true;}return false;}
        void Check(object target,CopiedPdfValue dictionary)
        {
            work(1);if(FormEntry(dictionary,"StructParent") is { Kind:not CopiedPdfKind.Null } && !Owned(target))throw StructureBoundary(operation,"I46-object-resource-component-cut");
            if(FormEntry(dictionary,"StructParents") is {Kind:not CopiedPdfKind.Null})
            {
                bool owned=false;for(var domain=plan?.FirstPage;domain is not null;domain=domain.Next){work(1);if(ReferenceEquals(domain.Stream,target))owned=true;}
                if(!owned)throw StructureBoundary(operation,"I46-object-resource-component-cut");
            }
        }
        reserve(256);var seen=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var queue=new Queue<CopiedPdfValue>();
        foreach(var page in staged){reserve(96);queue.Enqueue(page.Copied!.Resources);}
        foreach(var group in annotations)foreach(var slot in group.Slots)
        {
            work(1);if(slot.Link is { } link && link.Native is { } native){Check(link,native);reserve(96);queue.Enqueue(native);}
            var obj=slot.Widget??slot.Annotation?.Native;if(obj is not null){Check(obj,obj.Value);reserve(96);queue.Enqueue(obj.Value);}
        }
        while(queue.Count!=0)
            StructureDirectReferences(queue.Dequeue(),obj=>{work(1);if(seen.Add(obj)){reserve(192);Check(obj,obj.Value);queue.Enqueue(obj.Value);}},reserve,work,operation);
    }

    private object ResolveImportedStructureObject(PdfStructureObjectReferenceInfo item,int occurrence,StructureImportData source,
        int[] selection,Page[] staged,(Page Page,AnnotationSlot[] Slots)[] annotationBindings,Action<long> reserve,Action<long> work,string operation)
    {
        int slot=-1,index=0;
        for(int i=0;i<selection.Length;i++){work(1);if(selection[i]==item.PageIndex && index++==occurrence){slot=i;break;}}
        if(slot<0)throw StructureBoundary(operation,"I46-structure-component-cut");
        if(item.Kind==PdfStructureObjectKind.Annotation)
        {
            foreach(var binding in annotationBindings)
            {
                work(1);if(!ReferenceEquals(binding.Page,staged[slot]))continue;
                int ordinal=item.AnnotationIndex??throw new InvalidOperationException("An annotation association lost its source ordinal.");
                // A dropped navigation target must never shift a structure index.
                foreach(var original in staged[slot].Copied!.Batch.AnnotationSlots)
                    if(original.Occurrence==slot && original.Ordinal==ordinal)
                    {
                        if(original.Annotation is { } native)return native;
                        if(original.LinkIndex>=0)
                            foreach(var s in binding.Slots){work(1);if(s.Link is { } link && link.SourcePageIndex==item.PageIndex && link.SourceLinkIndex==original.LinkIndex)return link;}
                        else
                            foreach(var order in staged[slot].Copied!.Batch.FormAnnotationOrder){work(1);if(order.OccurrencePage==slot&&order.Ordinal==ordinal&&order.Widget is { } widget)return widget;}
                    }
            }
            throw StructureBoundary(operation,"I46-object-resource-component-cut");
        }
        if((uint)item.ObjectIndex>=(uint)source.Objects.Length)throw new InvalidOperationException("Invalid structure object snapshot.");
        var token=source.Objects[item.ObjectIndex];CopiedPdfObject? found=null;
        reserve(256);var seen=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var pending=new Queue<CopiedPdfValue>();pending.Enqueue(staged[slot].Copied!.Resources);
        while(pending.Count!=0)
        {
            var root=pending.Dequeue();
            StructureDirectReferences(root,obj=>{work(1);if(obj.SourceObject==token.SourceObject && obj.SourceGeneration==token.SourceGeneration){if(found is not null&&!ReferenceEquals(found,obj))throw StructureBoundary(operation,"I46-object-rendering-domain");found=obj;}if(seen.Add(obj)){reserve(192);pending.Enqueue(obj.Value);}},reserve,work,operation);
        }
        return found??throw StructureBoundary(operation,"I46-object-rendering-domain");
    }

    private object ResolveImportedStructureStream(PdfStructureMarkedContentInfo item,int occurrence,StructureImportData source,
        int[] selection,Page[] staged,(Page Page,AnnotationSlot[] Slots)[] annotations,Action<long> reserve,Action<long> work,string operation)
    {
        if(item.StreamIndex is not { } index||(uint)index>=(uint)source.Streams.Length)throw new InvalidOperationException("Invalid detached structure stream.");
        var token=source.Streams[index];int slot=-1,seenPage=0;
        for(int i=0;i<selection.Length;i++){work(1);if(selection[i]==item.PageIndex&&seenPage++==occurrence){slot=i;break;}}
        if(slot<0)throw StructureBoundary(operation,"I46-structure-component-cut");
        if(item.Scope==PdfStructureStreamScope.AnnotationAppearance)
        {
            if(item.AnnotationIndex is not { } annotation||item.AppearanceKind is not { } kind)throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            reserve(128);var owner=ResolveImportedStructureObject(new(item.PageIndex,PdfStructureObjectKind.Annotation,annotation,0),occurrence,source,selection,staged,annotations,reserve,work,operation);
            var body=owner is CopiedPdfObject native?native.Value:owner is NavigationLink link&&link.Native is { } visual?visual:throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            var ap=FormEntry(CopiedDereference(body,work),"AP")??throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            var entry=FormEntry(CopiedDereference(ap,work),kind==PdfStructureAppearanceKind.Normal?"N":kind==PdfStructureAppearanceKind.Rollover?"R":"D")??throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            if(token.AppearanceStateName is { } state)
            {
                var states=CopiedDereference(entry,work);CopiedPdfValue? selected=null;
                foreach(var candidate in states.Entries){work(1L+candidate.Name.Length+state.Length);if(candidate.Name.AsSpan().SequenceEqual(state)){selected=candidate.Value;break;}}
                entry=selected??throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            }
            if(entry.Target is not { } appearance||appearance.SourceObject!=token.SourceObject||appearance.SourceGeneration!=token.SourceGeneration)throw StructureBoundary(operation,"I46-appearance-stream-owner-domain");
            return appearance;
        }
        reserve(512);var seen=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var pending=new Queue<CopiedPdfValue>();
        pending.Enqueue(staged[slot].Copied!.Resources);CopiedPdfObject? found=null;
        while(pending.Count!=0)
            StructureDirectReferences(pending.Dequeue(),obj=>
            {
                work(1);
                if(obj.SourceObject==token.SourceObject&&obj.SourceGeneration==token.SourceGeneration)
                {if(found is not null&&!ReferenceEquals(found,obj))throw StructureBoundary(operation,"I46-stream-rendering-domain");found=obj;}
                if(seen.Add(obj)){reserve(192);pending.Enqueue(obj.Value);}
            },reserve,work,operation);
        return found??throw StructureBoundary(operation,"I46-stream-rendering-domain");
    }
}
