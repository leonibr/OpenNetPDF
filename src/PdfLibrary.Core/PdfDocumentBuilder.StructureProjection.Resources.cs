namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureProjectionResourceRemovalPlan
    {
        internal long Storage;
        internal readonly Dictionary<CopiedPdfObject,CopiedPdfValue> Values=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<CopiedPdfObject,CopiedPdfValue> Outputs=new(ReferenceEqualityComparer.Instance);
        internal readonly Dictionary<Page,CopiedPdfPage> Pages=new(ReferenceEqualityComparer.Instance);
        internal CopiedPdfValue ValueFor(CopiedPdfObject value)=>Values.TryGetValue(value,out var replacement)?replacement:value.Value;
        internal CopiedPdfValue OutputFor(CopiedPdfObject value)=>Outputs.TryGetValue(value,out var replacement)?replacement:value.FormOutputValue??ValueFor(value);
        internal CopiedPdfValue ResourcesFor(Page page)=>Pages.TryGetValue(page,out var replacement)?replacement.Resources:page.Copied?.Resources??throw new InvalidOperationException("The page has no copied resource scope.");
        internal void Apply()
        {
            foreach(var row in Values)row.Key.Value=row.Value;
            foreach(var row in Outputs)row.Key.FormOutputValue=row.Value;
            foreach(var row in Pages)row.Key.Copied=row.Value;
        }
        internal void Clear(){Values.Clear();Outputs.Clear();Pages.Clear();}
    }

    // Dictionary edits only. The source was fully admitted and its actual
    // resolved invocation facts were captured before semantic projection.
    private void PruneImportedStructureProjectionResources(CopiedPdfBatch batch,StructureImportData source,
        int[] selection,CopiedPdfValue[] resources,CopiedPdfValue[] contents,
        Dictionary<int,Dictionary<CopiedPdfObject,CopiedPdfObject>>? maps,
        Action<long> retain,Action<long> reserve,Action<long> release,Action<long> work,string operation)
    {
        if(selection.Length==0||source.Objects.Length==0&&source.Streams.Length==0)return;
        if(resources.Length!=selection.Length||contents.Length!=selection.Length)throw new InvalidOperationException("Invalid projected resource scopes.");
        long outerScratch=0;
        Scratch(1024+ImportArrayStorage(selection.Length,4));
        var layers=new int[selection.Length];int maximum=0;
        var observedLayers=new Dictionary<CopiedPdfObject,int>(ReferenceEqualityComparer.Instance);
        retain(1024);var plan=new StructureProjectionResourceRemovalPlan();
        try
        {
            for(int slot=0;slot<selection.Length;slot++)
            {
                for(int prior=0;prior<slot;prior++){work(1);if(selection[prior]==selection[slot])layers[slot]++;}
                maximum=Math.Max(maximum,layers[slot]);
            }
            for(int layer=0;layer<=maximum;layer++)
            {
                long layerScratch=0;
                LayerScratch(1024);
                var selected=new HashSet<int>();var tagged=new HashSet<(long,int)>();var kept=new HashSet<(long,int)>();
                var used=new HashSet<(long,int)>();var pending=new List<PdfStructureElementInfo>();
                try
                {
                    for(int slot=0;slot<selection.Length;slot++)if(layers[slot]==layer){work(1);LayerScratch(128);selected.Add(selection[slot]);}
                    foreach(var target in source.Objects)
                    {work(1);if(target.Kind!=PdfStructureObjectKind.Annotation){LayerScratch(128);tagged.Add((target.SourceObject,target.SourceGeneration));}}
                    foreach(var target in source.Streams){work(1);LayerScratch(128);tagged.Add((target.SourceObject,target.SourceGeneration));}
                    foreach(var root in source.Snapshot.RootElements)Push(root);
                    while(pending.Count!=0)
                    {
                        work(1);var node=pending[^1];pending.RemoveAt(pending.Count-1);
                        foreach(var child in node.Children)
                        {
                            work(1);
                            if(child is PdfStructureElementInfo element){Push(element);continue;}
                            if(child is PdfStructureObjectReferenceInfo obj&&obj.Kind!=PdfStructureObjectKind.Annotation&&selected.Contains(obj.PageIndex))
                            {
                                if((uint)obj.ObjectIndex>=(uint)source.Objects.Length)throw new InvalidOperationException("Invalid projected object token.");
                                var token=source.Objects[obj.ObjectIndex];LayerScratch(128);kept.Add((token.SourceObject,token.SourceGeneration));
                            }
                            else if(child is PdfStructureMarkedContentInfo marked&&marked.StreamIndex is { } index&&selected.Contains(marked.PageIndex))
                            {
                                if((uint)index>=(uint)source.Streams.Length)throw new InvalidOperationException("Invalid projected stream token.");
                                var token=source.Streams[index];LayerScratch(128);kept.Add((token.SourceObject,token.SourceGeneration));
                            }
                        }
                    }
                    foreach(var fact in source.ResourceUses)
                    {work(1);if(selected.Contains(fact.PageIndex)){LayerScratch(128);used.Add((fact.SourceObject,fact.SourceGeneration));}}
                    foreach(var token in tagged)
                    {work(1);if(!kept.Contains(token)&&used.Contains(token))throw ProjectionResourceBoundary(operation);}
                    using var context=new StructureProjectionResourceContext(this,plan,
                        obj=>obj.SourceObject is { } number&&tagged.Contains((number,obj.SourceGeneration))&&!kept.Contains((number,obj.SourceGeneration)),
                        obj=>obj.SourceObject is { } number&&used.Contains((number,obj.SourceGeneration)),
                        retain,reserve,release,work,operation,Observe);
                    for(int slot=0;slot<selection.Length;slot++)
                    {
                        work(1);if(layers[slot]!=layer)continue;
                        resources[slot]=context.ResourceRoot(resources[slot]);context.Root(resources[slot]);context.Root(contents[slot]);
                        foreach(var annotation in batch.AnnotationSlots)
                        {work(1);if(annotation.Occurrence==slot&&annotation.Annotation is { } owner)context.Root(plan.OutputFor(owner));}
                        foreach(var widget in batch.FormWidgets)
                        {work(1);if(widget.Page==slot&&widget.Widget.Target is { } owner)context.Root(plan.OutputFor(owner));}
                    }
                    // Native link styles are bound later. Visit the exact
                    // occurrence view now, without changing the shared styles.
                    foreach(var links in batch.NavigationLinks)
                    {
                        work(1);if(!selected.Contains(links.SourcePageIndex))continue;
                        foreach(var native in links.Links)
                        {
                            work(1);var view=layer!=0&&maps is not null&&maps.TryGetValue(layer,out var map)
                                ?RewriteStructureDirectValue(native,map,retain,work,operation):native;
                            context.Root(view);
                        }
                    }
                    context.Drain();

                    void Observe(CopiedPdfObject value)
                    {
                        work(1);
                        if(observedLayers.TryGetValue(value,out int prior))
                        {
                            if(prior!=layer)
                            {
                                if(plan.Values.ContainsKey(value)||plan.Outputs.ContainsKey(value))throw ProjectionResourceBoundary(operation);
                                observedLayers[value]=-1;
                            }
                        }
                        else{Scratch(128);observedLayers.Add(value,layer);}
                    }
                    void Push(PdfStructureElementInfo element)
                    {
                        if(pending.Count==pending.Capacity){int capacity=checked(Math.Max(4,pending.Capacity*2));LayerScratch(64L+8L*capacity);pending.Capacity=capacity;}
                        pending.Add(element);
                    }
                }
                finally{pending.Clear();release(layerScratch);}
                void LayerScratch(long bytes){reserve(bytes);layerScratch=checked(layerScratch+bytes);}
            }
            // Every modified indirect ancestor must have one kth-layer identity.
            foreach(var row in plan.Values){work(1);if(observedLayers.TryGetValue(row.Key,out int layer)&&layer<0)throw ProjectionResourceBoundary(operation);}
            foreach(var row in plan.Values)work(1);
            foreach(var row in plan.Outputs)work(1);
            foreach(var row in plan.Pages)work(1);
            plan.Apply();
        }
        finally{plan.Clear();observedLayers.Clear();release(outerScratch);}
        void Scratch(long bytes){reserve(bytes);outerScratch=checked(outerScratch+bytes);}
    }

    private StructureProjectionResourceRemovalPlan StageStructureProjectionResourceRemoval(Page[] candidate,
        StructureProjectionRemovalPlan semantic,Action<long> reserve,Action<long> release,Action<long> work,string operation)
    {
        long retained=0;Allocate(1024);var plan=new StructureProjectionResourceRemovalPlan();long scratch=0;
        try
        {
            Workspace(768);var excluded=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
            var used=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
            foreach(var domain in semantic.RetiredDomains)
            {work(1);if(domain.Stream is CopiedPdfObject stream){Workspace(128);excluded.Add(stream);}}
            foreach(var binding in semantic.RetiredObjects)
            {work(1);if(binding.Kind!=PdfStructureObjectKind.Annotation&&binding.Target is CopiedPdfObject target){Workspace(128);excluded.Add(target);}}
            foreach(var page in candidate)
            {
                work(1);if(page.Copied is not { } copied)continue;
                foreach(var actual in copied.StructureResourceUses)
                {work(1);if(excluded.Contains(actual))throw ProjectionResourceBoundary(operation);Workspace(128);used.Add(actual);}
            }
            using(var context=new StructureProjectionResourceContext(this,plan,excluded.Contains,used.Contains,Allocate,reserve,release,work,operation,null))
            {
                foreach(var page in candidate)
                {
                    work(1);
                    if(page.Copied is { } copied)
                    {
                        var resources=context.ResourceRoot(copied.Resources);
                        if(!ReferenceEquals(resources,copied.Resources)){Allocate(512);plan.Pages.Add(page,copied with{Resources=resources});}
                        context.Root(resources);context.Root(copied.Contents);
                    }
                    foreach(var slot in page.AnnotationOrder)
                    {
                        work(1);if(slot.Link is { } link)
                        {if(!DroppedLink(link)&&link.Native is { } native)context.Root(native);}
                        else if(slot.Widget is { } widget)context.Root(plan.OutputFor(widget));
                        else if(slot.Annotation is { } annotation)context.Root(plan.OutputFor(annotation.Native));
                    }
                    for(var stamp=page.Stamps;stamp is not null;stamp=stamp.Next)
                    {
                        work(1);if(stamp.FlattenPaint is not { } paint)continue;
                        context.Root(paint.AppearanceReference);if(paint.Membership is { } membership)context.Root(membership);
                    }
                    if(page.Geometry?.ImportedTransparencyGroup is { } group)context.Root(group);
                }
                context.Drain();
            }
            foreach(var row in plan.Values)work(1);
            foreach(var row in plan.Outputs)work(1);
            foreach(var row in plan.Pages)work(1);
            plan.Storage=retained;return plan;
        }
        catch{plan.Clear();release(retained);throw;}
        finally{release(scratch);}

        bool DroppedLink(NavigationLink link)
        {
            object identity=link.StructureIdentity??link;
            foreach(var domain in semantic.RetiredDomains)
            {work(1);if(ReferenceEquals(domain.AppearanceOwner,identity)||ReferenceEquals(domain.AppearanceOwner,link))return true;}
            foreach(var binding in semantic.RetiredObjects)
            {work(1);if(binding.Kind==PdfStructureObjectKind.Annotation&&(ReferenceEquals(binding.Target,identity)||ReferenceEquals(binding.Target,link)))return true;}
            return false;
        }
        void Allocate(long bytes){reserve(bytes);retained=checked(retained+bytes);}
        void Workspace(long bytes){reserve(bytes);scratch=checked(scratch+bytes);}
    }

    private static PdfException ProjectionResourceBoundary(string operation)
    {
        var error=new PdfException("UnsupportedFeature",operation,featureId:"PDF-055");
        error.Data["PdfLibrary.UnsupportedBoundary"]="I46-object-resource-component-cut";return error;
    }

    private sealed class StructureProjectionResourceContext : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly StructureProjectionResourceRemovalPlan plan;
        private readonly Func<CopiedPdfObject,bool> excluded,used;
        private readonly Action<long> retain,reserve,release,work;
        private readonly Action<CopiedPdfObject>? observe;
        private readonly string operation;
        private readonly HashSet<CopiedPdfObject> seen;
        private readonly List<CopiedPdfObject> pending;
        private long scratch;
        private int processed;

        internal StructureProjectionResourceContext(PdfDocumentBuilder owner,StructureProjectionResourceRemovalPlan plan,
            Func<CopiedPdfObject,bool> excluded,Func<CopiedPdfObject,bool> used,Action<long> retain,Action<long> reserve,Action<long> release,
            Action<long> work,string operation,Action<CopiedPdfObject>? observe)
        {
            this.owner=owner;this.plan=plan;this.excluded=excluded;this.used=used;this.retain=retain;this.reserve=reserve;
            this.release=release;this.work=work;this.operation=operation;this.observe=observe;
            Workspace(512);seen=new(ReferenceEqualityComparer.Instance);pending=new();
        }
        internal void Root(CopiedPdfValue value)=>owner.StructureDirectReferences(value,Queue,Workspace,work,operation);
        private void Queue(CopiedPdfObject value)
        {
            work(1);observe?.Invoke(value);
            if(excluded(value))throw ProjectionResourceBoundary(operation);
            if(seen.Contains(value))return;
            Workspace(128);seen.Add(value);
            if(pending.Count==pending.Capacity){int capacity=checked(Math.Max(4,pending.Capacity*2));Workspace(64L+8L*capacity);pending.Capacity=capacity;}
            pending.Add(value);
        }
        internal void Drain()
        {
            while(processed<pending.Count)
            {
                var target=pending[processed++];work(1);var body=plan.ValueFor(target);
                if(body.Kind==CopiedPdfKind.Dictionary&&IsForm(target,body)&&Find(body,"Resources") is { } resources)
                {
                    var replacement=ResourceRoot(resources);
                    if(!ReferenceEquals(replacement,resources))
                    {
                        Set(target,Replace(body,"Resources",replacement));
                        if(target.FormOutputValue is { } output)
                        {retain(256);plan.Outputs[target]=Replace(output,"Resources",replacement);}
                    }
                }
                Root(plan.ValueFor(target));
            }
        }
        internal CopiedPdfValue ResourceRoot(CopiedPdfValue value)=>Dictionary(value,resources=>
        {
            var family=Find(resources,"XObject");if(family is null)return resources;
            var replacement=Dictionary(family,objects=>
            {
                int count=0;
                foreach(var entry in objects.Entries){work(1);if(!ExcludedBinding(entry.Value))count++;}
                if(count==objects.Entries.Length)return objects;
                retain(352L+24L*count);var entries=new CopiedPdfEntry[count];int at=0;
                foreach(var entry in objects.Entries){work(1);if(!ExcludedBinding(entry.Value))entries[at++]=entry;}
                return new(CopiedPdfKind.Dictionary,entries:entries){OptionalInlineNodes=objects.OptionalInlineNodes,OptionalInlineTextBytes=objects.OptionalInlineTextBytes};
            });
            return ReferenceEquals(replacement,family)?resources:Replace(resources,"XObject",replacement);
        });
        private bool ExcludedBinding(CopiedPdfValue value)
        {
            int depth=0;CopiedPdfObject? root=null;
            while(value.Kind==CopiedPdfKind.Reference)
            {
                work(1);if(++depth>=CopiedEmitFrameCapacity)throw ProjectionResourceBoundary(operation);
                var target=value.Target??throw new InvalidOperationException("Unbound projected resource.");
                root??=target;
                if(excluded(target))return true;
                value=plan.ValueFor(target);
            }
            if(root is null||used(root))return false;
            // An unused ancestor may itself contain Do bytes naming the removed
            // child. Detach that whole binding instead of breaking its program.
            Workspace(512);var visited=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
            var queue=new List<CopiedPdfObject>();bool found=false;
            Enqueue(root);
            for(int at=0;at<queue.Count&&!found;at++)
            {work(1);owner.StructureDirectReferences(plan.ValueFor(queue[at]),Enqueue,Workspace,work,operation);}
            return found;

            void Enqueue(CopiedPdfObject target)
            {
                work(1);if(excluded(target)){found=true;return;}
                if(visited.Contains(target))return;
                Workspace(128);visited.Add(target);
                if(queue.Count==queue.Capacity){int capacity=checked(Math.Max(4,queue.Capacity*2));Workspace(64L+8L*capacity);queue.Capacity=capacity;}
                queue.Add(target);
            }
        }
        private CopiedPdfValue Dictionary(CopiedPdfValue value,Func<CopiedPdfValue,CopiedPdfValue> change)
        {
            var root=value;CopiedPdfObject? last=null;int depth=0;
            while(value.Kind==CopiedPdfKind.Reference)
            {
                work(1);if(++depth>=CopiedEmitFrameCapacity)throw ProjectionResourceBoundary(operation);
                last=value.Target??throw new InvalidOperationException("Unbound projected resource dictionary.");
                observe?.Invoke(last);if(excluded(last))throw ProjectionResourceBoundary(operation);
                value=plan.ValueFor(last);
            }
            if(value.Kind!=CopiedPdfKind.Dictionary)throw ProjectionResourceBoundary(operation);
            var replacement=change(value);if(ReferenceEquals(value,replacement))return root;
            if(last is null)return replacement;
            Set(last,replacement);return root;
        }
        private void Set(CopiedPdfObject value,CopiedPdfValue replacement)
        {work(1);observe?.Invoke(value);retain(256);plan.Values[value]=replacement;}
        private CopiedPdfValue? Find(CopiedPdfValue dictionary,string name)
        {
            foreach(var entry in dictionary.Entries){work(1);if(CopiedKey(entry.Name,name,work))return entry.Value;}
            return null;
        }
        private bool IsForm(CopiedPdfObject target,CopiedPdfValue body)
        {
            if(target.StreamKind is CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern)return true;
            var subtype=Find(body,"Subtype");return subtype is {Kind:CopiedPdfKind.Name}&&CopiedKey(subtype.Bytes,"Form",work);
        }
        private CopiedPdfValue Replace(CopiedPdfValue dictionary,string name,CopiedPdfValue replacement)
        {
            if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw ProjectionResourceBoundary(operation);
            retain(352L+24L*dictionary.Entries.Length);var entries=new CopiedPdfEntry[dictionary.Entries.Length];bool found=false;
            for(int i=0;i<entries.Length;i++)
            {work(1);var entry=dictionary.Entries[i];bool match=CopiedKey(entry.Name,name,work);entries[i]=match?new(entry.Name,replacement):entry;found|=match;}
            if(!found)throw ProjectionResourceBoundary(operation);
            return new(CopiedPdfKind.Dictionary,entries:entries){OptionalInlineNodes=dictionary.OptionalInlineNodes,OptionalInlineTextBytes=dictionary.OptionalInlineTextBytes};
        }
        private void Workspace(long bytes){reserve(bytes);scratch=checked(scratch+bytes);}
        public void Dispose(){seen.Clear();pending.Clear();release(scratch);scratch=0;}
    }
}
