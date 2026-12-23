namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Payload ownership belongs to a construction generation, not to its stable
    // annotation identity. A shared surviving payload retains that generation
    // floor; filtering Roots drops obsolete payload references immediately.
    private sealed record AnnotationAllocation(object[] Roots,CopiedPdfObject[] Objects,long Payload,long Storage);
    private sealed record AnnotationBatchAllocation(CopiedPdfBatch Batch,long Storage);
    private sealed record AnnotationSlotAllocation(Page Page,long Storage);
    private AnnotationAllocation[] annotationAllocations=[];
    private AnnotationBatchAllocation[] annotationBatchAllocations=[];
    private AnnotationSlotAllocation[] annotationSlotAllocations=[];
    private long annotationRegistryStorage;

    private sealed class AnnotationRetirementPlan(PdfDocumentBuilder owner)
    {
        internal RemovedBatchPlan[] Batches=[];
        internal CopiedAnnotationSlot[][] AnnotationRows=[];
        internal AnnotationAllocation[] Allocations=[];
        internal AnnotationBatchAllocation[] BatchAllocations=[];
        internal AnnotationSlotAllocation[] Slots=[];
        internal FontUse[] Fonts=[];internal ImageUse[] Images=[];
        internal FontUse[] OldFonts=[];internal ImageUse[] OldImages=[];
        internal long Released,RegistryStorage;
        internal int FontObjects,ImageObjects;
        internal int Objects,FontCount,ImageCount,CopiedFonts,CopiedImages;
        internal void Apply()
        {
            owner.copiedBatches=owner.lastCopiedBatch=null;
            owner.copiedObjectCount=owner.copiedFontCount=owner.copiedImageCount=0;
            owner.copiedPatternCount=owner.copiedShadingCount=owner.copiedFunctionCount=0;owner.copiedPatternDataBytes=0;
            owner.copiedColorSpaceCount=owner.copiedIccProfileCount=owner.copiedColorDeviceMask=0;owner.copiedColorDataBytes=0;
            owner.copiedTransparencyStates=owner.copiedTransparencyGroups=owner.copiedSoftMasks=0;
            for(int rowIndex=0;rowIndex<Batches.Length;rowIndex++)
            {
                var row=Batches[rowIndex];row.Batch.AnnotationSlots=AnnotationRows[rowIndex];
                var batch=row.Batch;batch.Next=null;batch.Objects=row.Objects;batch.Fonts=row.Fonts;
                batch.BaseImageCount=row.Images;batch.MaskImageCount=row.Masks;
                batch.Patterns=row.PatternCounts.Patterns;batch.Shadings=row.PatternCounts.Shadings;batch.Functions=row.PatternCounts.Functions;batch.PatternDataBytes=row.PatternCounts.Data;
                batch.ColorSpaces=row.ColorCounts.Spaces;batch.IccProfiles=row.ColorCounts.Profiles;batch.ColorDeviceMask=row.ColorCounts.Devices;batch.ColorDataBytes=row.ColorCounts.Data;
                batch.TransparencyStates=row.TransparencyStates;batch.TransparencyGroups=row.TransparencyGroups;batch.SoftMasks=row.SoftMasks;
                for(int i=0;i<batch.Objects.Length;i++)batch.Objects[i].Index=i;
                if(!row.Keep)continue;
                if(owner.lastCopiedBatch is null)owner.copiedBatches=batch;else owner.lastCopiedBatch.Next=batch;owner.lastCopiedBatch=batch;
                owner.copiedObjectCount+=batch.Objects.Length;owner.copiedFontCount+=batch.Fonts.Length;owner.copiedImageCount+=row.Images;
                owner.copiedPatternCount+=batch.Patterns;owner.copiedShadingCount+=batch.Shadings;owner.copiedFunctionCount+=batch.Functions;owner.copiedPatternDataBytes+=batch.PatternDataBytes;
                owner.copiedColorSpaceCount+=batch.ColorSpaces;owner.copiedIccProfileCount+=batch.IccProfiles;owner.copiedColorDeviceMask|=batch.ColorDeviceMask;owner.copiedColorDataBytes+=batch.ColorDataBytes;
                owner.copiedTransparencyStates+=batch.TransparencyStates;owner.copiedTransparencyGroups+=batch.TransparencyGroups;owner.copiedSoftMasks+=batch.SoftMasks;
            }
            foreach(var use in OldFonts){use.Id=0;use.Next=null;}foreach(var use in OldImages){use.Id=0;use.Next=null;}
            for(int i=0;i<Fonts.Length;i++){Fonts[i].Id=i+1;Fonts[i].Next=i+1==Fonts.Length?null:Fonts[i+1];}
            for(int i=0;i<Images.Length;i++){Images[i].Id=i+1;Images[i].Next=i+1==Images.Length?null:Images[i+1];}
            owner.usedFonts=Fonts.Length==0?null:Fonts[0];owner.lastUsedFont=Fonts.Length==0?null:Fonts[^1];
            owner.usedImages=Images.Length==0?null:Images[0];owner.lastUsedImage=Images.Length==0?null:Images[^1];
            owner.usedFontCount=Fonts.Length;owner.usedFontObjectCount=FontObjects;owner.usedImageCount=Images.Length;owner.usedImageObjectCount=ImageObjects;
            owner.annotationAllocations=Allocations;owner.annotationBatchAllocations=BatchAllocations;owner.annotationSlotAllocations=Slots;owner.annotationRegistryStorage=RegistryStorage;
            owner.liveStorage-=Released;
            Batches=[];AnnotationRows=[];OldFonts=[];OldImages=[];Fonts=[];Images=[];
        }
    }

    private bool AnnotationOwnsObject(CopiedPdfObject obj,Action<long> work)
    {
        foreach(var generation in annotationAllocations)foreach(var owned in generation.Objects){work(1);if(ReferenceEquals(obj,owned))return true;}return false;
    }
    private bool AnnotationOwnsPayload(object value,Action<long> work)
    {
        foreach(var generation in annotationAllocations)foreach(var root in generation.Roots){work(1);if(ReferenceEquals(value,root))return true;}return false;
    }
    private bool AnnotationOwnsBatch(CopiedPdfBatch batch,Action<long> work)
    {
        foreach(var generation in annotationBatchAllocations){work(1);if(ReferenceEquals(batch,generation.Batch))return true;}return false;
    }

    private AnnotationRetirementPlan StageAnnotationRetirement(AnnotationCandidate c,Page page,AnnotationSlot[] next,
        CopiedPdfObject? previous,CopiedPdfValue? body,CopiedPdfValue? output,CopiedPdfBatch? added,
        long payload,long slotStorage,long transient)
    {
        long started=c.Storage,retained=0;
        long scratch=0;Scratch(2048);
        var live=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var values=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var affected=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);var affectedValues=new HashSet<object>(ReferenceEqualityComparer.Instance);var pending=new List<CopiedPdfObject>();
        var fonts=new List<FontUse>();var imageUses=new List<ImageUse>();
        var plan=new AnnotationRetirementPlan(this);c.Reserve(256);plan.Released=annotationRegistryStorage+transient;
        Scratch(ImportArrayStorage(CopiedEmitFrameCapacity,16));c.Work(2L*CopiedEmitFrameCapacity);var frames=new RemovalFrame[CopiedEmitFrameCapacity];
        Scratch(ImportArrayStorage(CopiedEmitFrameCapacity,24));c.Work(2L*CopiedEmitFrameCapacity);var comparison=new RemovalComparison[CopiedEmitFrameCapacity];
        try
        {
            // The old closure only defines retirement eligibility, never roots.
            if(previous is not null){Affected(previous);Drain(false);}
            pending.Clear();
            foreach(var allocation in annotationAllocations)foreach(var obj in allocation.Objects){c.Work();if(!affected.Contains(obj)){Scratch(96);affected.Add(obj);}}
            for(int p=0;p<pageCount;p++)
            {
                c.Work();var current=pages[p];long slotStart=c.Storage;var slots=ReferenceEquals(current,page)?next:CurrentAnnotationSlots(c,current);scratch+=c.Storage-slotStart;
                foreach(var slot in slots)
                {c.Work();if(slot.Annotation is { } annotation)RootObject(annotation.Native);else if(slot.Widget is { } widget)RootObject(widget);else if(slot.Link?.Native is { } link)Visit(link,true);}
                if(current.Copied is { } copied){Visit(copied.Resources,true);Visit(copied.Contents,true);}
                if(current.Geometry?.ImportedTransparencyGroup is { } group)Visit(group,true);
                for(var stamp=current.Stamps;stamp is not null;stamp=stamp.Next)
                {c.Work();if(stamp.FlattenPaint is { } paint){Visit(paint.AppearanceReference,true);if(paint.Membership is { } membership)Visit(membership,true);}}
                Surface(current);
            }
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            {
                c.Work();if(batch.FormRoot is { } root)Visit(root,true);
                if(batch.OptionalCatalog is { } catalog)Visit(catalog,true);
                foreach(var value in batch.OptionalGroups){c.Work();Visit(value,true);}foreach(var value in batch.OptionalMemberships){c.Work();Visit(value,true);}
            }
            foreach(var definition in nativeOptionalDefinitions){c.Work();Visit(definition.Value,true);}foreach(var root in nativeOptionalCatalogs){c.Work();Visit(root,true);}
            for(var intent=outputIntents;intent is not null;intent=intent.Next){c.Work();if(intent.Native is { } root)Visit(root,true);}
            for(var group=navigationLinks;group is not null;group=group.Next)foreach(var link in group.Links){c.Work();if(link.Native is { } root)Visit(root,true);}
            for(var group=transparencyGroups;group is not null;group=group.Next){c.Work();Surface(group);}
            for(var pattern=patterns;pattern is not null;pattern=pattern.Next){c.Work();Surface(pattern);}
            bool liveForm=false;for(var batch=copiedBatches;batch is not null;batch=batch.Next){c.Work();if(batch.FormRoot is not null)liveForm=true;}
            if(liveForm)foreach(var use in authoredFormFontUses)AddFont(use);
            Drain(true);
            var oldFonts=new List<FontUse>();var oldImages=new List<ImageUse>();Scratch(256);
            for(var use=usedFonts;use is not null;use=use.Next){c.Work();Add(oldFonts,use);}
            for(var use=usedImages;use is not null;use=use.Next){c.Work();Add(oldImages,use);}
            if(c.StampResources is { } stampPlan)
            {foreach(var use in stampPlan.PendingFonts)Add(oldFonts,use);if(stampPlan.PendingImage is { } image)Add(oldImages,image);}
            foreach(var use in oldFonts){c.Work();if(!Contains(fonts,use))plan.Released+=256;}
            foreach(var use in oldImages){c.Work();if(!Contains(imageUses,use))plan.Released+=256;}
            plan.Fonts=Frozen(fonts);plan.Images=Frozen(imageUses);plan.OldFonts=Frozen(oldFonts);plan.OldImages=Frozen(oldImages);
            foreach(var use in fonts){c.Work();plan.FontObjects=checked(plan.FontObjects+FontObjectCount(use.Font));}foreach(var use in imageUses){c.Work();plan.ImageObjects=checked(plan.ImageObjects+use.Image.ObjectCount);}
            plan.FontCount=fonts.Count;plan.ImageCount=imageUses.Count;
            var rows=new List<RemovedBatchPlan>();var annotationRows=new List<CopiedAnnotationSlot[]>();Scratch(256);
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)Batch(batch,false);
            if(added is not null)Batch(added,true);
            plan.Batches=Frozen(rows);plan.AnnotationRows=Frozen(annotationRows);
            long states=transparencyStateCount,groups=transparencyGroupCount,masks=softMaskCount;
            long patternTotal=patternCount,shadings=patternShadingCount,functions=patternFunctionCount,patternBytes=patternDataBytes;
            long spaces=nonDeviceColorSpaceCount,profiles=iccProfileCount,colorBytes=colorDataBytes;int deviceMask=colorDeviceMask;
            foreach(var row in rows)
            {
                c.Work();if(!row.Keep)continue;
                states=checked(states+row.TransparencyStates);groups=checked(groups+row.TransparencyGroups);masks=checked(masks+row.SoftMasks);
                patternTotal=checked(patternTotal+row.PatternCounts.Patterns);shadings=checked(shadings+row.PatternCounts.Shadings);functions=checked(functions+row.PatternCounts.Functions);patternBytes=checked(patternBytes+row.PatternCounts.Data);
                spaces=checked(spaces+row.ColorCounts.Spaces);profiles=checked(profiles+row.ColorCounts.Profiles);colorBytes=checked(colorBytes+row.ColorCounts.Data);deviceMask|=row.ColorCounts.Devices;
            }
            RequireCapacity(options.MaxTransparencyStates,states,"MaxTransparencyStates",c.Operation.Name);
            RequireCapacity(options.MaxTransparencyGroups,groups,"MaxTransparencyGroups",c.Operation.Name);
            RequireCapacity(options.MaxSoftMasks,masks,"MaxSoftMasks",c.Operation.Name);
            RequireCapacity(options.MaxPatterns,patternTotal,"MaxPatterns",c.Operation.Name);
            RequireCapacity(options.MaxShadings,shadings,"MaxShadings",c.Operation.Name);
            RequireCapacity(options.MaxFunctions,functions,"MaxFunctions",c.Operation.Name);
            RequireCapacity(options.MaxPatternDataBytes,patternBytes,"MaxPatternDataBytes",c.Operation.Name);
            RequireCapacity(options.MaxColorSpaces,spaces+System.Numerics.BitOperations.PopCount((uint)deviceMask),"MaxColorSpaces",c.Operation.Name);
            RequireCapacity(options.MaxIccProfiles,profiles,"MaxIccProfiles",c.Operation.Name);
            RequireCapacity(options.MaxColorDataBytes,colorBytes,"MaxColorDataBytes",c.Operation.Name);
            var allocations=new List<AnnotationAllocation>();var batchAllocations=new List<AnnotationBatchAllocation>();var slotAllocations=new List<AnnotationSlotAllocation>();Scratch(384);
            foreach(var allocation in annotationAllocations)
            {
                c.Work();var roots=new List<object>();var identities=new List<CopiedPdfObject>();Scratch(256);
                foreach(var root in allocation.Roots){c.Work();if(values.Contains(root))Add(roots,root);}
                foreach(var obj in allocation.Objects){c.Work();if(live.Contains(obj))Add(identities,obj);else plan.Released+=256;}
                if(roots.Count==0)plan.Released+=allocation.Payload;
                plan.Released+=allocation.Storage;
                if(roots.Count!=0||identities.Count!=0)Allocation(roots,identities,roots.Count==0?0:allocation.Payload);
            }
            if(added is not null||body is not null)
            {
                var roots=new List<object>();var identities=new List<CopiedPdfObject>();Scratch(256);
                if(body is not null)Add(roots,body);if(output is not null)Add(roots,output);
                if(added is not null)foreach(var obj in added.Objects){c.Work();Add(identities,obj);Add(roots,obj.Value);if(obj.FormOutputValue is { } visual)Add(roots,visual);if(obj.Stream is { } bytes)Add(roots,bytes);if(obj.FormParagraphRecipe is { } recipe)Add(roots,recipe);}
                Allocation(roots,identities,payload);
            }
            foreach(var allocation in annotationBatchAllocations)
            {c.Work();bool keep=false;foreach(var row in rows){c.Work();if(ReferenceEquals(row.Batch,allocation.Batch)&&row.Keep)keep=true;}if(keep){c.Reserve(128);Add(batchAllocations,new(allocation.Batch,allocation.Storage));}else plan.Released+=allocation.Storage;}
            if(added is not null){c.Reserve(128);Add(batchAllocations,new(added,512));}
            foreach(var allocation in annotationSlotAllocations){c.Work();if(ReferenceEquals(allocation.Page,page))plan.Released+=allocation.Storage;else {c.Reserve(128);Add(slotAllocations,new(allocation.Page,allocation.Storage));}}
            c.Reserve(128);Add(slotAllocations,new(page,slotStorage));
            plan.Allocations=Frozen(allocations);plan.BatchAllocations=Frozen(batchAllocations);plan.Slots=Frozen(slotAllocations);
            plan.RegistryStorage=ImportArrayStorage(plan.Allocations.Length,IntPtr.Size)+ImportArrayStorage(plan.BatchAllocations.Length,IntPtr.Size)+ImportArrayStorage(plan.Slots.Length,IntPtr.Size)+128L*(plan.BatchAllocations.Length+plan.Slots.Length);
            retained+=plan.RegistryStorage;
            plan.Released+=c.Storage-started-scratch-retained;
            c.Work(checked(1L+rows.Count+copiedObjectCount+(added?.Objects.Length??0)+oldFonts.Count+oldImages.Count+fonts.Count+imageUses.Count));c.Operation.Check();return plan;

            void Allocation(List<object> roots,List<CopiedPdfObject> identities,long storage)
            {
                long own=256+ImportArrayStorage(roots.Count,IntPtr.Size)+ImportArrayStorage(identities.Count,IntPtr.Size);c.Reserve(256);
                var rootArray=Frozen(roots);var objectArray=Frozen(identities);Add(allocations,new(rootArray,objectArray,storage,own));retained+=own;
            }
            void Batch(CopiedPdfBatch batch,bool fresh)
            {
                c.Work();int count=0;foreach(var obj in batch.Objects){c.Work();if(fresh||!affected.Contains(obj)||live.Contains(obj))count++;}
                bool changed=count!=batch.Objects.Length;var objects=changed?c.Array<CopiedPdfObject>(count,IntPtr.Size):batch.Objects;int at=0;
                if(changed)
                {
                    plan.Released+=ImportArrayStorage(batch.Objects.Length,IntPtr.Size);
                    foreach(var obj in batch.Objects){c.Work();if(!affected.Contains(obj)||live.Contains(obj))objects[at++]=obj;else if(!Owned(obj)){plan.Released+=128+obj.ContentEditStorage;if(!obj.ContentEditOwnsNumericStorage&&!AnnotationOwnsPayload(obj.Value,c.Work))plan.Released+=CopiedNumericStorage(obj.Value,frames,c.Work);if(obj.Stream is { } bytes&&!values.Contains(bytes)&&!AnnotationOwnsPayload(bytes,c.Work))plan.Released+=ImportArrayStorage(bytes.Length,1);}}
                }
                var copiedFonts=new List<CopiedPdfFontUse>();Scratch(128);foreach(var use in batch.Fonts){c.Work();if(HasFontValue(values,use.Font)||!RetiredReference(use.Font)&&!HasFontValue(affectedValues,use.Font))Add(copiedFonts,use);}
                var fontArray=copiedFonts.Count==batch.Fonts.Length?batch.Fonts:Frozen(copiedFonts);if(!ReferenceEquals(fontArray,batch.Fonts)){plan.Released+=ImportArrayStorage(batch.Fonts.Length,16);}
                c.Reserve(128);var row=new RemovedBatchPlan(batch){Objects=objects,Fonts=fontArray,Keep=count!=0||batch.FormRoot is not null||batch.OptionalCatalog is not null};
                foreach(var obj in objects){c.Work();if(obj.BaseImage)row.Images++;if(obj.MaskImage)row.Masks++;}
                row.PatternCounts=new(batch.Patterns,batch.Shadings,batch.Functions,batch.PatternDataBytes);
                row.ColorCounts=new(batch.ColorSpaces,batch.IccProfiles,batch.ColorDataBytes,batch.ColorDeviceMask);
                row.TransparencyStates=batch.TransparencyStates;row.TransparencyGroups=batch.TransparencyGroups;row.SoftMasks=batch.SoftMasks;
                for(int p=0;p<pageCount;p++){c.Work();if(ReferenceEquals(pages[p].Copied?.Batch,batch))row.Keep=true;}
                var annotationList=new List<CopiedAnnotationSlot>();Scratch(128);
                foreach(var slot in batch.AnnotationSlots){c.Work();if(slot.Annotation is not { } native||!affected.Contains(native)||live.Contains(native))Add(annotationList,slot);}
                var annotations=annotationList.Count==batch.AnnotationSlots.Length?batch.AnnotationSlots:Frozen(annotationList);
                if(!ReferenceEquals(annotations,batch.AnnotationSlots)){plan.Released+=ImportArrayStorage(batch.AnnotationSlots.Length,IntPtr.Size);}
                Add(annotationRows,annotations);
                if(changed||fresh||HasPrevious(batch.Objects))
                {
                    var scopes=new List<CopiedPdfValue>();Scratch(128);int devices=0;
                    for(int p=0;p<pageCount;p++){c.Work();if(pages[p].Copied is { } source&&ReferenceEquals(source.Batch,batch)){Add(scopes,source.Resources);devices|=source.ColorDeviceMask;}}
                    var scopeArray=Frozen(scopes);var view=c.Array<CopiedPdfObject>(objects.Length,IntPtr.Size);
                    for(int i=0;i<view.Length;i++){c.Work();var obj=objects[i];if(ReferenceEquals(obj,previous)&&body is not null){c.Reserve(256);view[i]=new(-1,obj.StreamKind){Value=body};}else view[i]=obj;}
                    row.Objects=view;
                    var actualPages=c.Array<Page>(pageCount,IntPtr.Size);for(int i=0;i<pageCount;i++){c.Work();actualPages[i]=pages[i];}
                    row.TransparencyStates=row.TransparencyGroups=row.SoftMasks=0;
                    StageRemovedTransparency(row,actualPages,c.Work,c.Reserve,c.Release);
                    row.PatternCounts=CountCopiedPatterns(view,scopeArray,c.Work,c.Reserve,c.Release,false,c.Operation.Name);
                    row.ColorCounts=CountCopiedColors(view,scopeArray,c.Work,c.Reserve,c.Release,false,c.Operation.Name,devices,batch.OutputIntentSnapshotBytes);
                    row.Objects=objects;
                }
                if(row.Keep)
                {
                    if(changed)retained+=ImportArrayStorage(objects.Length,IntPtr.Size);
                    if(!ReferenceEquals(fontArray,batch.Fonts))retained+=ImportArrayStorage(fontArray.Length,System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedPdfFontUse>());
                    if(!ReferenceEquals(annotations,batch.AnnotationSlots))retained+=ImportArrayStorage(annotations.Length,IntPtr.Size);
                }
                else {if(ReferenceEquals(fontArray,batch.Fonts))plan.Released+=ImportArrayStorage(batch.Fonts.Length,16);row.Objects=[];row.Fonts=[];annotationRows[^1]=[];}
                Add(rows,row);plan.Objects=checked(plan.Objects+count);plan.CopiedFonts=checked(plan.CopiedFonts+fontArray.Length);plan.CopiedImages=checked(plan.CopiedImages+row.Images);
            }
        }
        finally{Array.Clear(frames);Array.Clear(comparison);live.Clear();values.Clear();affected.Clear();affectedValues.Clear();pending.Clear();fonts.Clear();imageUses.Clear();c.Release(scratch);}
        bool Owned(CopiedPdfObject obj){foreach(var allocation in annotationAllocations)foreach(var owned in allocation.Objects){c.Work();if(ReferenceEquals(obj,owned))return true;}return false;}
        void Surface(DrawingSurface surface)
        {for(var font=surface.Fonts;font is not null;font=font.Next){c.Work();AddFont(font.Use);}for(var image=surface.Images;image is not null;image=image.Next){c.Work();AddImage(image.Use);if(image.Use.Image.OptionalContentIdentity is NativeImageOptionalBinding binding)Visit(binding.Reference,true);}}
        bool HasPrevious(CopiedPdfObject[] objects){foreach(var obj in objects){c.Work();if(ReferenceEquals(obj,previous))return true;}return false;}
        bool HasFontValue(HashSet<object> set,CopiedPdfValue font)
        {
            if(set.Contains(font))return true;
            foreach(var value in set){c.Work();if(value is CopiedPdfValue candidate&&SameValue(candidate,font,comparison,c.Work))return true;}return false;
        }
        bool RetiredReference(CopiedPdfValue value){if(value.Target is { } target)return affected.Contains(target)&&!live.Contains(target);return false;}
        bool Contains<T>(List<T> list,T value) where T:class{foreach(var old in list){c.Work();if(ReferenceEquals(old,value))return true;}return false;}
        void AddFont(FontUse use){c.Work();foreach(var old in fonts){c.Work();if(ReferenceEquals(old,use))return;}Add(fonts,use);}
        void AddImage(ImageUse use){c.Work();foreach(var old in imageUses){c.Work();if(ReferenceEquals(old,use))return;}Add(imageUses,use);}
        void RootObject(CopiedPdfObject obj){c.Work();if(!live.Contains(obj)){Scratch(96);live.Add(obj);Add(pending,obj);}}
        void Affected(CopiedPdfObject obj){c.Work();if(!affected.Contains(obj)){Scratch(96);affected.Add(obj);Add(pending,obj);}}
        void Drain(bool current)
        {
            for(int i=0;i<pending.Count;i++)
            {
                c.Work();var obj=pending[i];var value=current&&ReferenceEquals(obj,previous)&&body is not null?body:obj.Value;
                if(obj.AnnotationPageIdentity is null&&obj.AnnotationOptionalIdentity is null)Visit(value,current);
                var visual=current&&ReferenceEquals(obj,previous)?output:obj.FormOutputValue;
                if(visual is not null&&!ReferenceEquals(visual,value))Visit(visual,current);
                if(current)
                {
                    if(obj.Stream is { } bytes&&!values.Contains(bytes)){Scratch(96);values.Add(bytes);}
                    if(obj.FormParagraphRecipe is { } recipe&&!values.Contains(recipe)){Scratch(96);values.Add(recipe);}
                    if(obj.FormParagraphRecipe is FormParagraphAppearance paragraph)foreach(var use in paragraph.Paint.Uses)AddFont(use);
                    if(obj.FormFont is { } font)
                    {
                        FontUse? found=null;if(c.StampResources is { } stamp)foreach(var use in stamp.Uses){c.Work();if(ReferenceEquals(use.Font,font)&&use.Shaped==obj.FormFontShaped)found=use;}
                        for(var use=usedFonts;found is null&&use is not null;use=use.Next){c.Work();if(ReferenceEquals(use.Font,font)&&use.Shaped==obj.FormFontShaped)found=use;}
                        if(found is null)throw new InvalidOperationException("An annotation resource has no exact font use.");AddFont(found);
                    }
                    if(obj.ContentEditImage is { } image)
                    {
                        ImageUse? found=c.StampResources?.Image;if(found is not null&&!ReferenceEquals(found.Image,image))found=null;
                        for(var use=usedImages;found is null&&use is not null;use=use.Next){c.Work();if(ReferenceEquals(use.Image,image))found=use;}
                        if(found is null)throw new InvalidOperationException("An annotation resource has no image use.");AddImage(found);
                    }
                }
            }
            pending.Clear();
        }
        void Visit(CopiedPdfValue root,bool current)
        {
            int depth=1;frames[0]=new(){Value=root};
            while(depth!=0)
            {
                c.Work();ref var frame=ref frames[depth-1];var value=frame.Value;
                if(frame.Next==0)
                {
                    if(current&&!values.Contains(value)){Scratch(96);values.Add(value);}
                    if(!current&&!affectedValues.Contains(value)){Scratch(96);affectedValues.Add(value);}
                    if(value.Kind==CopiedPdfKind.Reference&&value.Target is { } target){if(current)RootObject(target);else Affected(target);}
                }
                CopiedPdfValue? child=value.Kind switch{CopiedPdfKind.Array=>frame.Next<value.Items.Length?value.Items[frame.Next++]:null,CopiedPdfKind.Dictionary=>frame.Next<value.Entries.Length?value.Entries[frame.Next++].Value:null,_=>null};
                if(child is null){frames[--depth]=default;continue;}if(depth==frames.Length)throw c.Unsupported();frames[depth++]=new(){Value=child};
            }
        }
        void Scratch(long bytes){c.Reserve(bytes);scratch=checked(scratch+bytes);}
        void Add<T>(List<T> list,T value){if(list.Count==list.Capacity){int capacity=checked(Math.Max(4,list.Capacity*2));Scratch(ImportArrayStorage(capacity,32));c.Work(capacity);list.Capacity=capacity;}list.Add(value);}
        T[] Frozen<T>(List<T> list){var result=c.Array<T>(list.Count,System.Runtime.CompilerServices.Unsafe.SizeOf<T>());for(int i=0;i<result.Length;i++){c.Work();result[i]=list[i];}return result;}
    }
    // RemovePage already proves its full staged survivor closure. Reuse those exact
    // identities rather than treating historical annotation batches as roots.
    private sealed class AnnotationRegistryRemovalPlan(PdfDocumentBuilder owner)
    {
        internal AnnotationAllocation[] Allocations=[];
        internal AnnotationBatchAllocation[] Batches=[];
        internal AnnotationSlotAllocation[] Slots=[];
        internal long Storage,Released,RegistryStorage;
        internal void Apply()
        {
            owner.annotationAllocations=Allocations;owner.annotationBatchAllocations=Batches;
            owner.annotationSlotAllocations=Slots;owner.annotationRegistryStorage=RegistryStorage;
        }
    }
    private AnnotationRegistryRemovalPlan StageAnnotationRegistryRemoval(RemovedBatchPlan? first,Page[] candidate,
        Action<long> reserve,Action<long> release,Action<long> work)
    {
        long scratch=0;Scratch(1024);reserve(256);var plan=new AnnotationRegistryRemovalPlan(this){Released=annotationRegistryStorage};
        var live=new HashSet<CopiedPdfObject>(ReferenceEqualityComparer.Instance);
        var markers=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var allocations=new List<AnnotationAllocation>();var batches=new List<AnnotationBatchAllocation>();var slots=new List<AnnotationSlotAllocation>();
        try
        {
            for(var row=first;row is not null;row=row.Next)
            {
                work(1);if(!row.Keep)continue;
                foreach(var obj in row.Objects)
                {
                    work(1);if(!live.Contains(obj)){Scratch(96);live.Add(obj);}
                    Mark(obj.Value);if(obj.FormOutputValue is { } output)Mark(output);
                    if(obj.Stream is { } bytes)Mark(bytes);if(obj.FormParagraphRecipe is { } recipe)Mark(recipe);
                }
            }
            foreach(var allocation in annotationAllocations)
            {
                work(1);var roots=new List<object>();var objects=new List<CopiedPdfObject>();Scratch(256);
                foreach(var root in allocation.Roots){work(1);if(markers.Contains(root))Add(roots,root);}
                foreach(var obj in allocation.Objects){work(1);if(live.Contains(obj))Add(objects,obj);else plan.Released+=256;}
                plan.Released+=allocation.Storage;
                if(roots.Count==0)plan.Released+=allocation.Payload;
                if(roots.Count==0&&objects.Count==0)continue;
                long storage=256+ImportArrayStorage(roots.Count,IntPtr.Size)+ImportArrayStorage(objects.Count,IntPtr.Size);
                reserve(256);plan.Storage+=256;
                Add(allocations,new(Frozen(roots),Frozen(objects),roots.Count==0?0:allocation.Payload,storage));
            }
            foreach(var allocation in annotationBatchAllocations)
            {
                work(1);bool keep=false;
                for(var row=first;row is not null;row=row.Next){work(1);if(ReferenceEquals(row.Batch,allocation.Batch)&&row.Keep)keep=true;}
                if(!keep){plan.Released+=allocation.Storage;continue;}
                reserve(128);plan.Storage+=128;Add(batches,new(allocation.Batch,allocation.Storage));
            }
            foreach(var allocation in annotationSlotAllocations)
            {
                work(1);bool keep=false;foreach(var page in candidate){work(1);if(ReferenceEquals(page,allocation.Page))keep=true;}
                if(!keep){plan.Released+=allocation.Storage;continue;}
                reserve(128);plan.Storage+=128;Add(slots,new(allocation.Page,allocation.Storage));
            }
            plan.Allocations=Frozen(allocations);plan.Batches=Frozen(batches);plan.Slots=Frozen(slots);
            plan.RegistryStorage=ImportArrayStorage(allocations.Count,IntPtr.Size)+ImportArrayStorage(batches.Count,IntPtr.Size)+ImportArrayStorage(slots.Count,IntPtr.Size)+128L*(batches.Count+slots.Count);
            work(1);return plan;
        }
        finally{live.Clear();markers.Clear();allocations.Clear();batches.Clear();slots.Clear();release(scratch);}
        void Mark(object value){work(1);if(!markers.Contains(value)){Scratch(96);markers.Add(value);}}
        void Scratch(long bytes){reserve(bytes);scratch=checked(scratch+bytes);}
        void Add<T>(List<T> values,T value)
        {if(values.Count==values.Capacity){int count=checked(Math.Max(4,values.Capacity*2));Scratch(ImportArrayStorage(count,32));work(count);values.Capacity=count;}values.Add(value);}
        T[] Frozen<T>(List<T> values)
        {
            long bytes=ImportArrayStorage(values.Count,IntPtr.Size);reserve(bytes);plan.Storage+=bytes;work(values.Count);
            var result=new T[values.Count];for(int i=0;i<result.Length;i++){work(1);result[i]=values[i];}return result;
        }
    }

}
