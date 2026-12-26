using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private long formImportSerial,formLifecycleStorage;
    private FormLifecycle? formLifecycle;
    private sealed record OwnedFormWidget(Page Page,CopiedPdfObject Native,int Field,PdfFormWidgetInfo Info,bool Merged);
    private sealed record OwnedFormPart(CopiedPdfBatch Batch,PdfForm Snapshot,OwnedFormWidget[] Widgets)
    { internal FormOwnedAnnotationOrder[] AnnotationOrder { get; init; } = []; }
    private sealed class FormTree(CopiedPdfObject native,PdfFormHierarchyNode info)
    {
        internal readonly CopiedPdfObject Native=native;
        internal readonly PdfFormHierarchyNode Info=info;
        internal readonly List<FormTree> Children=[];
        internal FormTree? Parent;
        internal int Index;
    }
    private sealed class FormLifecycle
    {
        internal OwnedFormPart[] Parts=[];
        internal PdfForm Snapshot=null!;
        internal (CopiedPdfObject Object,CopiedPdfValue Output)[] Outputs=[];
        internal long Storage,PersistentStorage;
        internal (CopiedPdfObject Object,CopiedPdfValue Value)[] Values=[];
        internal (CopiedPdfBatch Batch,(int Page,CopiedPdfValue Widget)[] Widgets,int[] Fields)[] Metadata=[];
        internal CopiedPdfValue ValueFor(CopiedPdfObject obj,Action<long> charge){foreach(var item in Values){charge(1);if(ReferenceEquals(item.Object,obj))return item.Value;}return obj.Value;}
        internal void Apply(){foreach(var item in Values)item.Object.Value=item.Value;foreach(var item in Outputs)item.Object.FormOutputValue=item.Output;foreach(var item in Metadata){item.Batch.FormWidgets=item.Widgets;item.Batch.FormWidgetFields=item.Fields;}}
    }
    private static CopiedPdfValue? FormEntry(CopiedPdfValue dictionary,string name)
    {foreach(var entry in dictionary.Entries){if(entry.Name.Length!=name.Length)continue;bool same=true;for(int i=0;i<name.Length;i++)if(entry.Name[i]!=name[i]){same=false;break;}if(same)return entry.Value;}return null;}
    private static CopiedPdfValue FormResolve(CopiedPdfValue value,Action<long>? charge=null)
    {while(value.Kind==CopiedPdfKind.Reference){charge?.Invoke(1);value=value.Target!.Value;}return value;}
    private OwnedFormPart BindFormPart(CopiedPdfBatch batch,Page[] destination,int offset,Action<long> reserve,Action<long> charge,NativeOptionalDefinition[]? optionalDefinitions=null)
    {
        var snapshot=batch.FormSnapshot!;reserve(256L+80L*batch.FormWidgets.Length);var bindings=new OwnedFormWidget[batch.FormWidgets.Length];
        reserve(128L+4L*snapshot.Fields.Count);var counters=new int[snapshot.Fields.Count];
        int sequential=0;
        for(int i=0;i<bindings.Length;i++)
        {
            charge(1);int field;
            if(batch.FormWidgetFields.Length!=0)field=batch.FormWidgetFields[i];
            else {while(sequential<snapshot.Fields.Count&&counters[sequential]>=snapshot.Fields[sequential].Widgets.Count)sequential++;field=sequential;}
            var native=batch.FormWidgets[i];var info=snapshot.Fields[field].Widgets[counters[field]++];
            int index=native.Page+offset;
            var raw=FormEntry(native.Widget.Target!.Value,"OC");
            if(raw is not null&&FormResolve(raw,charge).Kind!=CopiedPdfKind.Null&&optionalDefinitions is not null)
            {
                NativeOptionalDefinition? found=null;foreach(var entry in optionalDefinitions){charge(1);if(ReferenceEquals(entry.Value,raw)||entry.Value.Kind==CopiedPdfKind.Reference&&raw.Kind==CopiedPdfKind.Reference&&ReferenceEquals(entry.Value.Target,raw.Target)){found=entry;break;}}
                if(found is null)throw new InvalidOperationException("An imported widget membership was not captured.");
                reserve(128L+2L*found.Id.Length);string id=string.Create(found.Id.Length,(Text:found.Id,Work:charge),static (output,state)=>{state.Work(output.Length);state.Text.AsSpan().CopyTo(output);});
                info=FormSnapshotProjection.Widget(info,info.PageIndex,null,reserve,charge,id,true);
            }
            bindings[i]=new(destination[index],native.Widget.Target!,field,info,batch.FormWidgetMergedFields.Length!=0&&batch.FormWidgetMergedFields[i]);
        }
        return new(batch,snapshot,bindings) { AnnotationOrder = BindFormAnnotationOrder(batch,destination,offset,reserve,charge) };
    }
    private FormLifecycle StageFormLifecycle(OwnedFormPart[] parts,Page[] destination,Action<long> reserve,Action<long> charge,string operation,Page? removed=null,Page? resized=null,PageScale? scale=null,
        Func<CopiedPdfObject,CopiedPdfValue>? candidateValue=null,Func<CopiedPdfObject,CopiedPdfValue>? candidateOutput=null,
        Func<CopiedPdfBatch,CopiedPdfObject[]>? candidateHierarchy=null)
    {
        long storage=0;
        void Hold(long amount){reserve(amount);storage=checked(storage+amount);}
        void Add<T>(List<T> list,T value){if(list.Count==list.Capacity){int capacity=Math.Max(4,list.Capacity*2);Hold(64L+32L*capacity);list.Capacity=capacity;}list.Add(value);}
        T[] Array<T>(int count,int size=16){Hold(128L+(long)count*size);charge(count);return new T[count];}
        CopiedPdfValue Ref(CopiedPdfObject value){Hold(128);return new(CopiedPdfKind.Reference,target:value);}
        CopiedPdfEntry Entry(string key,CopiedPdfValue value){Hold(64+key.Length);return new(Encoding.ASCII.GetBytes(key),value);}
        CopiedPdfValue Dict(List<CopiedPdfEntry> values){var entries=Array<CopiedPdfEntry>(values.Count,24);for(int i=0;i<entries.Length;i++){charge(1);entries[i]=values[i];}Hold(128);return new(CopiedPdfKind.Dictionary,entries:entries);}
        CopiedPdfValue Values(List<CopiedPdfValue> values){var array=Array<CopiedPdfValue>(values.Count);for(int i=0;i<array.Length;i++){charge(1);array[i]=values[i];}Hold(128);return new(CopiedPdfKind.Array,items:array);}
        Hold(2048);var result=new FormLifecycle();var roots=new List<FormTree>();var outputs=new List<(CopiedPdfObject,CopiedPdfValue)>();
        var replacements=new List<(CopiedPdfObject,CopiedPdfValue)>();
        var fields=new List<(PdfFormFieldInfo Field,FormTree Tree,OwnedFormPart Part,int FieldIndex)>();var nextParts=Array<OwnedFormPart>(parts.Length);
        int widgetCount=0,fieldCount=0;long text=0,optionCount=0,appearance=0,nodeCount=0;uint signatures=0;bool need=false;
        for(int partIndex=0;partIndex<parts.Length;partIndex++)
        {
            charge(1);var part=parts[partIndex];var nativeHierarchy=candidateHierarchy?.Invoke(part.Batch)??part.Batch.FormHierarchyObjects;text=checked(text+part.Batch.FormTextBytes);appearance=checked(appearance+part.Batch.FormAppearanceBytes);nodeCount=checked(nodeCount+part.Batch.FormNodes);optionCount=checked(optionCount+part.Batch.FormOptions);
            RequireCapacity(options.MaxFormTextBytes,text,"MaxFormTextBytes",operation);RequireCapacity(options.MaxFormAppearanceBytes,appearance,"MaxFormAppearanceBytes",operation);RequireCapacity(options.MaxFormNodes,nodeCount,"MaxFormNodes",operation);RequireCapacity(options.MaxFormOptions,optionCount,"MaxFormOptions",operation);
            var bindingList=new List<OwnedFormWidget>();
            foreach(var binding in part.Widgets)
            {
                charge(1);
                if(ReferenceEquals(binding.Page,removed))
                {
                    var field=part.Snapshot.Fields[binding.Field];
                    if(field.Widgets.Any(w=>{charge(1);return w.ExportValue is not null;}))
                        throw new PdfException("UnsupportedFeature",operation,featureId:"PDF-041");
                    continue;
                }
                int pageIndex=FindPage(binding.Page);PdfPageBox? rectangle=null;
                if(ReferenceEquals(binding.Page,resized)&&scale is { } step)
                {
                    if(!step.IsIdentity&&((binding.Info.Flags&(PdfFormWidgetFlags.NoZoom|PdfFormWidgetFlags.NoRotate))!=0||binding.Info.Rotation!=0))
                        throw new PdfException("UnsupportedFeature",operation,featureId:"PDF-041");
                    var old=binding.Info.Rectangle;Hold(128);
                    rectangle=new(step.X*old.Left+step.TranslateX,step.Y*old.Bottom+step.TranslateY,step.X*old.Right+step.TranslateX,step.Y*old.Top+step.TranslateY);
                    if(rectangle is null||!double.IsFinite(rectangle.Left)||!double.IsFinite(rectangle.Bottom)||!double.IsFinite(rectangle.Right)||!double.IsFinite(rectangle.Top)||Math.Abs(rectangle.Left)>1_000_000||Math.Abs(rectangle.Bottom)>1_000_000||Math.Abs(rectangle.Right)>1_000_000||Math.Abs(rectangle.Top)>1_000_000)
                        throw new PdfException("UnsupportedFeature",operation,featureId:"PDF-041");
                }
                var info=FormSnapshotProjection.Widget(binding.Info,pageIndex,rectangle,Hold,charge);Hold(64);Add(bindingList,new(binding.Page,binding.Native,binding.Field,info,binding.Merged));widgetCount++;RequireCapacity(options.MaxFormWidgets,widgetCount,"MaxFormWidgets",operation);
                var entries=new List<CopiedPdfEntry>();foreach(var entry in Output(binding.Native).Entries)
                {charge(1);if(!entry.Name.AsSpan().SequenceEqual("P"u8)&&!entry.Name.AsSpan().SequenceEqual("Rect"u8))Add(entries,entry);}
                Hold(256);var pageProxy=new CopiedPdfObject(-1,CopiedPdfStreamKind.None){SaveObject=3+pageIndex,AnnotationPageIdentity=binding.Page};Add(entries,Entry("P",Ref(pageProxy)));
                var b=info.Rectangle;var rect=Array<CopiedPdfValue>(4);Hold(512);rect[0]=new(CopiedPdfKind.Number,real:b.Left);rect[1]=new(CopiedPdfKind.Number,real:b.Bottom);rect[2]=new(CopiedPdfKind.Number,real:b.Right);rect[3]=new(CopiedPdfKind.Number,real:b.Top);Hold(128);Add(entries,Entry("Rect",new(CopiedPdfKind.Array,items:rect)));
                Add(outputs,(binding.Native,Dict(entries)));
            }
            var ownedBindings=Array<OwnedFormWidget>(bindingList.Count);for(int i=0;i<ownedBindings.Length;i++){charge(1);ownedBindings[i]=bindingList[i];}
            Hold(128);var nextPart=part with {Widgets=ownedBindings};nextParts[partIndex]=nextPart;
            if(removed is not null)foreach(var native in nativeHierarchy)
            {
                long beforeValue=storage;charge(1);var oldKids=FormEntry(native.Value,"Kids");if(oldKids is null)continue;var kids=new List<CopiedPdfValue>();bool changed=false;
                foreach(var child in oldKids.Items)
                {
                    charge(1);bool drop=false;foreach(var w in part.Widgets){charge(1);if(ReferenceEquals(w.Page,removed)&&ReferenceEquals(child.Target,w.Native)){drop=true;break;}}
                    if(drop)changed=true;else Add(kids,child);
                }
                if(!changed)continue;var entries=new List<CopiedPdfEntry>();foreach(var entry in native.Value.Entries){charge(1);if(!entry.Name.AsSpan().SequenceEqual("Kids"u8))Add(entries,entry);}
                if(kids.Count!=0)Add(entries,Entry("Kids",Values(kids)));Add(replacements,(native,Dict(entries)));result.PersistentStorage=checked(result.PersistentStorage+storage-beforeValue);
            }
            var map=Array<FormTree>(part.Snapshot.Hierarchy.Count);
            foreach(var node in part.Snapshot.Hierarchy)
            {
                charge(1);var siblings=node.ParentIndex is { } parent?map[parent].Children:roots;FormTree? existing=null;
                if(node.PartialName is not null)foreach(var sibling in siblings){charge(node.FullName.Length+sibling.Info.FullName.Length+1);if(sibling.Info.PartialName==node.PartialName){existing=sibling;break;}}
                if(existing is not null)
                {
                    if(existing.Info.IsTerminal||node.IsTerminal||!CompatibleAncestors(Value(existing.Native),Value(nativeHierarchy[node.Index])))
                        throw new InvalidOperationException("Imported form names or ancestor semantics collide. Supply a distinct form prefix.");
                    map[node.Index]=existing;continue;
                }
                RequireCapacity(options.MaxFormFields,++fieldCount,"MaxFormFields",operation);Hold(384);var added=new FormTree(nativeHierarchy[node.Index],node){Parent=node.ParentIndex is { } p?map[p]:null};Add(siblings,added);map[node.Index]=added;
            }
            for(int i=0;i<part.Snapshot.Fields.Count;i++)
            {
                charge(1);var field=part.Snapshot.Fields[i];
                foreach(var previous in fields){charge(previous.Field.FullName.Length+field.FullName.Length+1);if(previous.Field.FullName==field.FullName)throw new InvalidOperationException("Imported form field names collide. Supply a distinct form prefix.");}
                Add(fields,(field,map[field.HierarchyIndex],nextPart,i));

            }
            signatures|=part.Snapshot.SignatureFlags;need|=part.Snapshot.NeedAppearances;
        }
        var ordered=new List<FormTree>();var pending=new List<FormTree>();for(int i=roots.Count-1;i>=0;i--)Add(pending,roots[i]);
        while(pending.Count!=0){charge(1);var node=pending[^1];pending.RemoveAt(pending.Count-1);node.Index=ordered.Count;Add(ordered,node);for(int i=node.Children.Count-1;i>=0;i--)Add(pending,node.Children[i]);}
        fieldCount=ordered.Count;
        RequireCapacity(options.MaxFormFields,fieldCount,"MaxFormFields",operation);RequireCapacity(options.MaxFormWidgets,widgetCount,"MaxFormWidgets",operation);
        RequireCapacity(options.MaxFormTextBytes,text,"MaxFormTextBytes",operation);RequireCapacity(options.MaxFormOptions,optionCount,"MaxFormOptions",operation);RequireCapacity(options.MaxFormAppearanceBytes,appearance,"MaxFormAppearanceBytes",operation);
        var hierarchy=Array<PdfFormHierarchyNode>(ordered.Count);
        foreach(var node in ordered)
        {
            charge(1);int depth=1;for(var parent=node.Parent;parent is not null;parent=parent.Parent){charge(1);depth++;}RequireCapacity(options.MaxFormDepth,depth,"MaxFormDepth",operation);
            var children=Array<int>(node.Children.Count,4);for(int i=0;i<children.Length;i++){charge(1);children[i]=node.Children[i].Index;}
            Hold(256);hierarchy[node.Index]=new(node.Index,node.Parent?.Index,node.Info.PartialName,node.Info.FullName,node.Info.IsTerminal,children);
            var entries=new List<CopiedPdfEntry>();foreach(var entry in Value(node.Native).Entries)
            {
                charge(1);if(entry.Name.AsSpan().SequenceEqual("Kids"u8)||entry.Name.AsSpan().SequenceEqual("Parent"u8))continue;
                if(!node.Info.IsTerminal&&Inherited(entry.Name))continue;Add(entries,entry);
            }
            var kids=new List<CopiedPdfValue>();foreach(var child in node.Children)Add(kids,Ref(child.Native));
            foreach(var part in nextParts)foreach(var w in part.Widgets)
            {charge(1);if(ReferenceEquals(ParentTarget(w.Native),node.Native))Add(kids,Ref(w.Native));}
            if(kids.Count!=0)Add(entries,Entry("Kids",Values(kids)));
            if(node.Parent is { } owner)Add(entries,Entry("Parent",Ref(owner.Native)));
            bool mergedWidget=false;
            foreach(var part in nextParts)foreach(var widget in part.Widgets)
            {charge(1);if(widget.Merged&&ReferenceEquals(widget.Native,node.Native)){mergedWidget=true;break;}}
            if(!mergedWidget)Add(outputs,(node.Native,Dict(entries)));
        }
        var projected=Array<PdfFormFieldInfo>(fields.Count);
        for(int i=0;i<fields.Count;i++)
        {
            var row=fields[i];var infos=new List<PdfFormWidgetInfo>();foreach(var w in row.Part.Widgets){charge(1);if(w.Field==row.FieldIndex)Add(infos,w.Info);}
            var array=Array<PdfFormWidgetInfo>(infos.Count);for(int j=0;j<array.Length;j++){charge(1);array[j]=infos[j];}
            projected[i]=FormSnapshotProjection.Field(row.Field,row.Tree.Index,row.Field.FullName,array,Hold,charge);
        }
        if(parts.Length!=0)
        {
            var root=parts[0].Batch.FormRoot!.Target!;var entries=new List<CopiedPdfEntry>();var rootFields=new List<CopiedPdfValue>();foreach(var node in roots)Add(rootFields,Ref(node.Native));
            Add(entries,Entry("Fields",Values(rootFields)));Hold(256);Add(entries,Entry("NeedAppearances",new(CopiedPdfKind.Boolean,integer:need?1:0)));if(signatures!=0)Add(entries,Entry("SigFlags",new(CopiedPdfKind.Number,integer:signatures)));
            var fontEntries=new List<CopiedPdfEntry>();foreach(var part in parts)
            {
                charge(1);var dr=FormEntry(Value(part.Batch.FormRoot!.Target!),"DR");if(dr is null)continue;
                var fonts=FormEntry(FormResolve(dr,charge),"Font");if(fonts is null)continue;
                foreach(var entry in FormResolve(fonts,charge).Entries){charge(1);foreach(var other in fontEntries){charge(other.Name.Length+entry.Name.Length);if(other.Name.AsSpan().SequenceEqual(entry.Name))throw new InvalidOperationException("Form resource names collide.");}Add(fontEntries,entry);}
            }
            var resources=new List<CopiedPdfEntry>();Add(resources,Entry("Font",Dict(fontEntries)));Add(entries,Entry("DR",Dict(resources)));Add(outputs,(root,Dict(entries)));
        }
        var metadata=Array<(CopiedPdfBatch,(int,CopiedPdfValue)[],int[])>(nextParts.Length,32);
        for(int i=0;i<nextParts.Length;i++)
        {
            var part=nextParts[i];var widgets=Array<(int,CopiedPdfValue)>(part.Widgets.Length,24);var widgetFields=Array<int>(part.Widgets.Length,4);
            for(int j=0;j<widgets.Length;j++){charge(1);var w=part.Widgets[j];widgets[j]=(w.Info.PageIndex,Ref(w.Native));widgetFields[j]=w.Field;}
            metadata[i]=(part.Batch,widgets,widgetFields);
        }
        result.Metadata=metadata;
        result.Parts=nextParts;Hold(256);result.Snapshot=new(projected,hierarchy,need,signatures);
        var outputArray=Array<(CopiedPdfObject,CopiedPdfValue)>(outputs.Count,24);for(int i=0;i<outputArray.Length;i++){charge(1);outputArray[i]=outputs[i];}result.Outputs=outputArray;var nextValues=Array<(CopiedPdfObject,CopiedPdfValue)>(replacements.Count,24);for(int i=0;i<nextValues.Length;i++){charge(1);nextValues[i]=replacements[i];}result.Values=nextValues;charge(2L*(outputArray.Length+nextValues.Length)+metadata.Length);result.Storage=storage;return result;

        int FindPage(Page page){for(int i=0;i<destination.Length;i++){charge(1);if(ReferenceEquals(destination[i],page))return i;}throw new InvalidOperationException("A widget page is not present.");}
        CopiedPdfValue Value(CopiedPdfObject obj)=>candidateValue?.Invoke(obj)??obj.Value;
        CopiedPdfValue Output(CopiedPdfObject obj)=>candidateOutput?.Invoke(obj)??obj.FormOutputValue??Value(obj);
        CopiedPdfObject? ParentTarget(CopiedPdfObject widget)=>FormEntry(Output(widget),"Parent")?.Target;
        static bool Inherited(byte[] name)=>name.AsSpan().SequenceEqual("FT"u8)||name.AsSpan().SequenceEqual("Ff"u8)||name.AsSpan().SequenceEqual("V"u8)||name.AsSpan().SequenceEqual("DV"u8)||name.AsSpan().SequenceEqual("DA"u8)||name.AsSpan().SequenceEqual("Q"u8)||name.AsSpan().SequenceEqual("MaxLen"u8)||name.AsSpan().SequenceEqual("Opt"u8);
        bool CompatibleAncestors(CopiedPdfValue a,CopiedPdfValue b)
        {
            foreach(var entry in a.Entries)
            {
                charge(1);if(Inherited(entry.Name)||entry.Name.AsSpan().SequenceEqual("Kids"u8)||entry.Name.AsSpan().SequenceEqual("T"u8))continue;
                var matching=b.Entries.FirstOrDefault(e=>{charge(1);return e.Name.AsSpan().SequenceEqual(entry.Name);});if(matching.Value is null||!SameLeaf(entry.Value,matching.Value))return false;
            }
            foreach(var entry in b.Entries){charge(1);if(Inherited(entry.Name)||entry.Name.AsSpan().SequenceEqual("Kids"u8)||entry.Name.AsSpan().SequenceEqual("T"u8))continue;if(!a.Entries.Any(e=>{charge(1);return e.Name.AsSpan().SequenceEqual(entry.Name);}))return false;}return true;
        }
        bool SameLeaf(CopiedPdfValue a,CopiedPdfValue b){a=FormResolve(a,charge);b=FormResolve(b,charge);charge(a.Bytes.Length+b.Bytes.Length+1);return a.Kind==b.Kind&&a.Integer==b.Integer&&a.Real==b.Real&&a.Bytes.AsSpan().SequenceEqual(b.Bytes)&&a.Items.Length==0&&b.Items.Length==0&&a.Entries.Length==0&&b.Entries.Length==0;}
    }
    private void PublishFormLifecycle(FormLifecycle? plan)
    {plan?.Apply();formLifecycle=plan;liveStorage-=formLifecycleStorage;formLifecycleStorage=plan is null?0:plan.Storage-plan.PersistentStorage;}
}
