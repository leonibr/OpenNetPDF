namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class OptimizationResourceMap(CopiedPdfValue dictionary)
    {
        internal readonly CopiedPdfValue Dictionary=dictionary;
        internal readonly bool[] Used=new bool[dictionary.Entries.Length];
    }

    // This is a resource-use observer of the existing owned execution walker.
    // It never changes a resource target, body, selection, or public snapshot.
    private void PrepareOptimizationResourceUse(Action<long> charge,string operation,CancellationToken token,long started,TimeSpan deadline)
    {
        if(saveOptimization is not {RemoveUnused:true} settings)return;
        var plan=optimizationPlan??new OptimizationPlan(this,settings,0,charge,operation,token,started,deadline);optimizationPlan=plan;
        plan.Reserve(2048);
        var maps=new Dictionary<CopiedPdfValue,OptimizationResourceMap>(ReferenceEqualityComparer.Instance);
        var scopes=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var protectedMaps=new HashSet<CopiedPdfValue>(ReferenceEqualityComparer.Instance);
        var registered=new List<OptimizationResourceMap>();
        using var borrowed=PatternOperation.Borrow(this,operation,plan.Work,plan.Reserve,plan.Release,
            ()=>CheckBoundary(token,started,deadline,operation));
        var candidate=new FormAppearanceCandidate(this,borrowed);
        plan.Reserve(512);var empty=new CopiedPdfValue(CopiedPdfKind.Dictionary);
        var placeholder=new CopiedPdfObject(-1,CopiedPdfStreamKind.Form){Value=empty};
        try
        {
            PrepareTransparencyResourceUses(plan.Work,operation);
            long baselineAuthored=CountOptimizationAuthoredResources(plan);
            // AcroForm DR is an independently meaningful default-appearance
            // root, including widgetless fields and every private DA value.
            // It is not authorized for removal by absence of a page Tf.
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                plan.Work(1);if(batch.FormRoot is { } root)ProtectDefaults(root);
                foreach(var obj in batch.Objects)
                {plan.Work(1);if(obj.SaveReachable)ProtectDefaults(obj.FormOutputValue??obj.Value);}
            }
            for(int i=0;i<pageCount;i++)
            {
                plan.Work(1);var page=pages[i];
                if(page.Copied is { } copied)
                    Walk(page,placeholder,copied.Contents,copied.Resources);
            }
            // Every retained appearance state is observable, not only AS/N.
            // Owned resources permit a source-independent root replay. Forms
            // lacking their own resources are observed in each actual caller.
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            foreach(var obj in batch.Objects)
            {
                plan.Work(1);if(!obj.SaveReachable||obj.Stream is null)continue;
                if(obj.StreamKind is not(CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Form or CopiedPdfStreamKind.TilingPattern))continue;
                var body=Resolve(obj.FormOutputValue??obj.Value);var resources=Field(body,"Resources");
                if(resources is null&&obj.StreamKind!=CopiedPdfStreamKind.Appearance)continue;
                if(pageCount==0)throw Profile();
                if(obj.StreamKind==CopiedPdfStreamKind.TilingPattern)
                {
                    // The existing executor enters tiling programs through
                    // selected patterns. A separate uninvoked cell is retained
                    // whole; its dictionary is not evidence of use.
                    continue;
                }
                Walk(pages[0],obj,null,resources??empty);
            }
            foreach(var map in registered)
            {
                plan.Work(1);if(protectedMaps.Contains(map.Dictionary))continue;
                int count=0;foreach(bool used in map.Used){plan.Work(1);if(used)count++;}
                int removed=map.Used.Length-count;if(removed==0)continue;
                plan.Reserve(checked(256+16L*count));plan.Work(count);
                var entries=new CopiedPdfEntry[count];int at=0;
                for(int i=0;i<map.Used.Length;i++){plan.Work(1);if(map.Used[i])entries[at++]=map.Dictionary.Entries[i];}
                plan.Values.Add(map.Dictionary,new(CopiedPdfKind.Dictionary,entries:entries));
                plan.RemovedBindings=checked(plan.RemovedBindings+removed);
            }
            int baseline=savedCopiedObjects;
            PreparePatternSaveInventory(charge,operation);
            PrepareTransparencyResourceUses(plan.Work,operation);
            plan.Unreachable=checked(baseline-savedCopiedObjects+baselineAuthored-CountOptimizationAuthoredResources(plan));
            if(plan.Unreachable<0)throw new InvalidOperationException("Resource removal enlarged the copied closure.");
            PrepayProjectionLookups(plan);
        }
        catch(PdfException error)when(error.FeatureId is "PDF-024" or "PDF-041")
        {
            // These bytes were admitted before ownership transfer. A broader
            // execution/lookup profile is not permission to infer non-use.
            if(error.Code=="ResourceLimitExceeded")throw new PdfException(error.Code,operation,error.LimitName,"PDF-080");
            var replacement=Profile();if(error.Data.Contains("PdfLibrary.CleanupFailed"))replacement.Data["PdfLibrary.CleanupFailed"]=true;throw replacement;
        }
        finally{maps.Clear();scopes.Clear();protectedMaps.Clear();registered.Clear();placeholder.Value=null!;}

        void Walk(Page page,CopiedPdfObject root,CopiedPdfValue? contents,CopiedPdfValue resources)
        {
            plan.Object();
            _=MeasureFormFlattenExecution(candidate,page,root,obj=>obj.FormOutputValue??obj.Value,token,
                Use,Scope,Selected,contents,Resolve(resources),plan.Decoded,settings.Stream,
                depth=>{plan.Work(1);if(depth>settings.Depth)throw plan.Limit("MaxOptimizationDepth");},plan.Encoded);
        }
        PdfException Profile()
        {
            var error=new PdfException("UnsupportedFeature",operation,featureId:"PDF-060");
            error.Data["PdfLibrary.OptimizationReason"]="I52-resource-use-profile";return error;
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth=0;
            while(value.Kind==CopiedPdfKind.Reference)
            {plan.Edge();if(++depth>settings.Depth)throw plan.Limit("MaxOptimizationDepth");value=value.Target is { } target?target.FormOutputValue??target.Value:throw Profile();}
            return value;
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary,string name)
        {
            dictionary=Resolve(dictionary);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            foreach(var entry in dictionary.Entries){plan.Edge();if(Key(entry.Name,name))return entry.Value;}return null;
        }
        bool Key(byte[] bytes,string key)
        {
            plan.Work(bytes.Length+key.Length+1L);if(bytes.Length!=key.Length)return false;
            for(int i=0;i<bytes.Length;i++)if(bytes[i]!=key[i])return false;return true;
        }
        OptimizationResourceMap Register(CopiedPdfValue raw)
        {
            var dictionary=Resolve(raw);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            if(maps.TryGetValue(dictionary,out var found))return found;
            plan.Object();plan.Reserve(checked(512+dictionary.Entries.Length));plan.Work(dictionary.Entries.Length);
            var map=new OptimizationResourceMap(dictionary);maps.Add(dictionary,map);registered.Add(map);return map;
        }
        void Scope(CopiedPdfValue raw)
        {
            var scope=Resolve(raw);if(scope.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            if(scopes.Contains(scope))return;plan.Reserve(128);scopes.Add(scope);
            foreach(var entry in scope.Entries)
            {
                plan.Edge();bool family=Key(entry.Name,"Font")||Key(entry.Name,"XObject")||Key(entry.Name,"ExtGState")||Key(entry.Name,"ColorSpace")
                    ||Key(entry.Name,"Pattern")||Key(entry.Name,"Shading")||Key(entry.Name,"Properties");
                if(family){var map=Register(entry.Value);if(Key(entry.Name,"ColorSpace"))
                    for(int i=0;i<map.Used.Length;i++){plan.Work(1);if(Key(map.Dictionary.Entries[i].Name,"DefaultGray")||Key(map.Dictionary.Entries[i].Name,"DefaultRGB")||Key(map.Dictionary.Entries[i].Name,"DefaultCMYK")){map.Used[i]=true;Color(scope,map.Dictionary.Entries[i].Value,0);}}}
            }
        }
        void Use(CopiedPdfValue scope,string family,byte[] name)
        {
            var selected=Binding(scope,family,name);Selected(scope,selected);
            if(family=="ColorSpace")Color(scope,selected,0);
        }
        CopiedPdfValue Binding(CopiedPdfValue raw,string family,byte[] name)
        {
            var scope=Resolve(raw);Scope(scope);var familyValue=Field(scope,family)??throw Profile();var map=Register(familyValue);
            for(int i=0;i<map.Used.Length;i++)
            {plan.Edge();if(plan.Bytes(map.Dictionary.Entries[i].Name,name)){map.Used[i]=true;return map.Dictionary.Entries[i].Value;}}
            throw Profile();
        }
        void Color(CopiedPdfValue scope,CopiedPdfValue raw,int depth)
        {
            plan.Edge();if(depth>=settings.Depth)throw plan.Limit("MaxOptimizationDepth");var color=Resolve(raw);
            if(color.Kind==CopiedPdfKind.Name)
            {
                if(Key(color.Bytes,"DeviceGray")||Key(color.Bytes,"DeviceRGB")||Key(color.Bytes,"DeviceCMYK")||Key(color.Bytes,"Pattern"))return;
                Color(scope,Binding(scope,"ColorSpace",color.Bytes),depth+1);return;
            }
            if(color.Kind!=CopiedPdfKind.Array||color.Items.Length==0)throw Profile();
            var kind=Resolve(color.Items[0]);if(kind.Kind!=CopiedPdfKind.Name)throw Profile();
            if(Key(kind.Bytes,"Indexed")||Key(kind.Bytes,"I")||Key(kind.Bytes,"Pattern"))
            {if(color.Items.Length>1)Color(scope,color.Items[1],depth+1);return;}
            if(Key(kind.Bytes,"Separation")||Key(kind.Bytes,"DeviceN"))
            {
                if(color.Items.Length<3)throw Profile();Color(scope,color.Items[2],depth+1);
                if(Key(kind.Bytes,"DeviceN")&&color.Items.Length>4)
                {
                    var attributes=Resolve(color.Items[4]);
                    if(Field(attributes,"Colorants") is { } colorants)
                        foreach(var entry in Resolve(colorants).Entries){plan.Edge();Color(scope,entry.Value,depth+1);}
                    if(Field(attributes,"Process") is { } process&&Field(process,"ColorSpace") is { } processColor)Color(scope,processColor,depth+1);
                }
                return;
            }
            if(Key(kind.Bytes,"ICCBased"))
            {if(color.Items.Length<2)throw Profile();if(Field(color.Items[1],"Alternate") is { } alternate)Color(scope,alternate,depth+1);return;}
            if(Key(kind.Bytes,"CalGray")||Key(kind.Bytes,"CalRGB")||Key(kind.Bytes,"Lab"))return;
            throw Profile();
        }
        void Selected(CopiedPdfValue scope,CopiedPdfValue raw)
        {
            var body=Resolve(raw);if(body.Kind!=CopiedPdfKind.Dictionary)return;
            if(Field(body,"Subtype") is { } subtype&&Resolve(subtype) is {Kind:CopiedPdfKind.Name} name&&Key(name.Bytes,"Type3"))throw Profile();
            if(Field(body,"ColorSpace") is { } color)Color(scope,color,0);
            if(Field(body,"Group") is { } group&&Resolve(group).Kind==CopiedPdfKind.Dictionary&&Field(group,"CS") is { } groupColor)Color(scope,groupColor,0);
            if(Field(body,"Shading") is { } shading&&Field(shading,"ColorSpace") is { } shadingColor)Color(scope,shadingColor,0);
        }
        void ProtectDefaults(CopiedPdfValue raw)
        {
            var value=Resolve(raw);if(value.Kind!=CopiedPdfKind.Dictionary||Field(value,"DR") is not { } defaults)return;
            var dictionary=Resolve(defaults);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw Profile();
            foreach(var entry in dictionary.Entries)
            {
                plan.Edge();var candidateMap=Resolve(entry.Value);if(candidateMap.Kind!=CopiedPdfKind.Dictionary)continue;
                if(!protectedMaps.Contains(candidateMap)){plan.Reserve(128);protectedMaps.Add(candidateMap);}
            }
        }
    }

    private long CountOptimizationAuthoredResources(OptimizationPlan plan)
    {
        long count=checked((long)usedFontObjectCount+usedImageObjectCount);
        // This is the same marked closure and profile-sharing criterion consumed
        // by NumberColorInventory, without allocating or numbering intent owners.
        for(var color=colorSpaces;color is not null;color=color.Next)
        {
            plan.Work(1);if(!color.Used||color.Kind<=ColorSpaceKind.Cmyk)continue;
            if(color.Alternate is { } alternate)alternate.Used=true;
            count=checked(count+1);if(color.Profile is not { } profile)continue;
            bool shared=false;
            for(var earlier=colorSpaces;!ReferenceEquals(earlier,color);earlier=earlier!.Next)
            {
                plan.Work(16);if(earlier!.Used&&earlier.Kind>ColorSpaceKind.Cmyk&&ReferenceEquals(earlier.Profile,profile)
                    &&SameColorAlternate(earlier.Alternate,color.Alternate,color.Components)){shared=true;break;}
            }
            if(!shared)count=checked(count+1);
        }
        for(var profile=iccProfiles;profile is not null;profile=profile.Next)
        {
            plan.Work(1);if(!profile.OutputIntentUsed)continue;bool shared=false;
            for(var color=colorSpaces;color is not null;color=color.Next)
            {plan.Work(16);if(color.Used&&color.Kind>ColorSpaceKind.Cmyk&&ReferenceEquals(color.Profile,profile)&&SameColorAlternate(null,color.Alternate,color.Components)){shared=true;break;}}
            if(!shared)count=checked(count+1);
        }
        return count;
    }

    private void PrepayProjectionLookups(OptimizationPlan plan)
    {
        // Count admitted direct nodes with the existing emitted-depth bound.
        // A conservative bound covers repeated page/resource framing and each
        // count/sync/async fragment traversal; quota is paid before output.
        plan.Reserve(2048);var values=new CopiedPdfValue[CopiedEmitFrameCapacity];var indices=new int[CopiedEmitFrameCapacity];
        long nodes=0;
        for(var batch=copiedBatches;batch is not null;batch=batch.Next)
        {
            foreach(var obj in batch.Objects){plan.Work(1);if(obj.SaveReachable)Count(obj.FormOutputValue??obj.Value);}
            if(batch.FormRoot is { } form)Count(form);
        }
        for(int i=0;i<pageCount;i++){plan.Work(1);if(pages[i].Copied is { } copied)Count(copied.Resources);}
        plan.Work(checked(32L*(pageCount+1L)*nodes));Array.Clear(values);Array.Clear(indices);plan.Release(2048);
        void Count(CopiedPdfValue root)
        {
            int depth=1;values[0]=root;indices[0]=0;
            while(depth!=0)
            {
                plan.Work(1);var value=OptimizationValue(values[depth-1]);
                if(indices[depth-1]==0)nodes=checked(nodes+1);
                CopiedPdfValue? next=value.Kind switch {
                    CopiedPdfKind.Array=>indices[depth-1]<value.Items.Length?value.Items[indices[depth-1]++]:null,
                    CopiedPdfKind.Dictionary=>indices[depth-1]<value.Entries.Length?value.Entries[indices[depth-1]++].Value:null,_=>null};
                if(next is null){values[--depth]=null!;continue;}
                plan.Edge();
                if(depth==values.Length||depth>=plan.Limits.Depth)throw plan.Limit("MaxOptimizationDepth");values[depth]=next;indices[depth++]=0;
            }
        }
    }
}
