namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class ImportCopier
    {
        private CopiedPdfObject[] formObjects=[];
        private CopiedPdfValue? formRoot;
        private (int Page,CopiedPdfValue Widget)[] formWidgets=[];
        private PdfForm? formSnapshot;
        private int[] formWidgetFields=[];
        private bool[] formWidgetMergedFields=[];
        private CopiedPdfObject[] formHierarchyObjects=[];
        private long formTextBytes,formAppearanceBytes;
        private int formNodes,formOptions;
        private bool formInertOptionalContent;
        private readonly List<CopiedPdfObject> formRoleObjects=[];

        internal async ValueTask CaptureForm(FormContext c,Dictionary form,PdfForm snapshot,SourceNavigationContext pages)
        {
            bool preserveMergedFieldWidgets=owner.redactionOperation is IPdfImageRedactionOperation { ImageRemovalRequestCount:>0 };
            var selection=owner.importSelection!;
            c.Reserve(128L+pages.Pages.Count);var selected=new bool[pages.Pages.Count];
            foreach(int page in selection){charge(1);selected[page]=true;}
            foreach(var node in c.Nodes)if(node.RemoveMergedPrimaryAction)
            {
                charge(1);if(node.Widgets.Count!=1)throw owner.MergedWidgetFieldUnsupported(c.Origin);int occurrences=0;
                foreach(int page in selection){charge(1);if(page==node.Widgets[0].Page)occurrences++;}
                if(occurrences!=1||!selected[node.Widgets[0].Page])throw owner.MergedWidgetFieldUnsupported(c.Origin);
            }
            c.Reserve(128L+snapshot.Fields.Count);var included=new bool[snapshot.Fields.Count];
            for(int i=0;i<included.Length;i++)
            {
                bool yes=false,no=false;foreach(var w in snapshot.Fields[i].Widgets){charge(1);if(selected[w.PageIndex])yes=true;else no=true;}
                if(yes&&no)throw owner.FormUnsupported(c.Origin);included[i]=yes||snapshot.Fields[i].Widgets.Count==0;
                if(!included[i])continue;var field=snapshot.Fields[i];
                if(field is PdfCheckBoxFieldInfo or PdfRadioFieldInfo)foreach(var widget in field.Widgets)
                {
                    int repeats=0;foreach(int page in selection){charge(1);if(page==widget.PageIndex)repeats++;}
                    if(repeats<=1)continue;
                    bool ordinal=field.Widgets.Any(w=>{charge(1);return w.ExportValue is not null;});
                    bool ambiguous=field is PdfRadioFieldInfo radio&&(radio.Flags&PdfFormFieldFlags.RadiosInUnison)==0&&(widget.OnStateName==radio.Value||widget.OnStateName==radio.DefaultValue);
                    if(ordinal||ambiguous)throw owner.FormUnsupported(c.Origin);
                    c.Options(checked(2*(repeats-1)));
                }
            }
            c.Reserve(256L+5L*c.Nodes.Count);var keep=new bool[c.Nodes.Count];var indexes=new int[c.Nodes.Count];
            for(int i=0;i<c.Nodes.Count;i++)
            {
                charge(1);var n=c.Nodes[i];if(!n.Terminal||n.RemoveSanitizationHiddenTextField||n.RemoveSanitizationHiddenChoiceField||n.RemoveSanitizationHiddenButtonField)continue;int f=FieldIndex(n.Full);if(!included[f])continue;
                for(FormNode? next=n;next is not null;next=next.Parent is { } parent?c.Nodes[parent]:null){charge(1);keep[next.Index]=true;}
            }
            if(limits.FormFieldNamePrefix.Length!=0)
                foreach(var node in c.Nodes){charge(1);if(node.RemoveMergedPrimaryAction)throw owner.MergedWidgetFieldUnsupported(c.Origin);}
            int size=1;foreach(bool yes in keep){charge(1);if(yes)size++;}
            int selectedWidgetOccurrenceCount=0;
            for(int i=0;i<c.Nodes.Count;i++)if(keep[i])foreach(var w in c.Nodes[i].Widgets)foreach(int page in selection){charge(1);if(w.Page==page)selectedWidgetOccurrenceCount++;}
            if(selectedWidgetOccurrenceCount>c.Limits.MaxFormWidgets)throw owner.budget.Limit("MaxFormWidgets",c.Origin);
            bool prefix=limits.FormFieldNamePrefix.Length!=0;
            if(prefix)foreach(var node in c.Nodes){charge(1);if(keep[node.Index]&&node.Depth>=c.Limits.MaxFormDepth)throw owner.budget.Limit("MaxFormDepth",c.Origin);}
            if(prefix){size++;if(size-1>c.Limits.MaxFormFields)throw owner.budget.Limit("MaxFormFields",c.Origin);}
            if((long)size+selectedWidgetOccurrenceCount>limits.MaxClosureObjects-count)throw owner.budget.Limit("MaxClosureObjects",c.Origin);
            c.Reserve(256L+32L*c.Nodes.Count+64L*selectedWidgetOccurrenceCount);
            var owned=new List<CopiedPdfObject>();var map=new System.Collections.Generic.Dictionary<Reference,CopiedPdfObject>();
            CopiedPdfObject Make(){c.Node();retain(320);var target=new CopiedPdfObject(-1,CopiedPdfStreamKind.None);c.Add(owned,target);return target;}
            var root=Make();CopiedPdfObject? prefixObject=prefix?Make():null;
            for(int i=0;i<c.Nodes.Count;i++)if(keep[i])map.Add(c.Nodes[i].Reference,Make());
            var widgetRows=new List<(FormWidget Source,int Occurrence,int Field,CopiedPdfObject Native,FormNode Owner)>();
            for(int i=0;i<c.Nodes.Count;i++)if(keep[i])foreach(var w in c.Nodes[i].Widgets)
                for(int occurrence=0;occurrence<selection.Length;occurrence++){charge(1);if(selection[occurrence]==w.Page)c.Add(widgetRows,(w,occurrence,FieldIndex(c.Nodes[i].Full),(preserveMergedFieldWidgets||c.Nodes[i].RemoveMergedPrimaryAction)&&w.Reference==c.Nodes[i].Reference?map[w.Reference]:Make(),c.Nodes[i]));}
            retain(256L+33L*widgetRows.Count);formWidgets=new (int,CopiedPdfValue)[widgetRows.Count];formWidgetFields=new int[widgetRows.Count];formWidgetMergedFields=new bool[widgetRows.Count];
            c.Reserve(128L+16L*snapshot.Fields.Count);var projectedWidgets=new List<PdfFormWidgetInfo>[snapshot.Fields.Count];
            for(int i=0;i<projectedWidgets.Length;i++){c.Reserve(64);projectedWidgets[i]=[];}
            retain(512);var roles=new System.Collections.Generic.Dictionary<(Reference,int),CopiedPdfObject>();
            for(int i=0;i<c.Nodes.Count;i++)
            {
                if(!keep[i])continue;charge(1);var n=c.Nodes[i];var target=map[n.Reference];
                bool mergedWidget=(preserveMergedFieldWidgets||n.RemoveMergedPrimaryAction)&&n.Widgets.Any(widget=>{charge(1);return widget.Reference==n.Reference;});
                var body=await Body(n.Dictionary,null,mergedWidget?null:true,n.RemoveMergedPrimaryAction,
                    removeSanitizationXmpMetadata:n.RemoveSanitizationXmpMetadata).ConfigureAwait(false);var entries=new List<CopiedPdfEntry>(body.Entries);retain(128L+32L*body.Entries.Length);
                if(owner.sanitizationWidgetedTextFieldAfRetainedIdentity is { } associatedTextField
                    && (associatedTextField.Owners ?? [associatedTextField.Field]).Contains(
                        new PdfRedactionSourceIdentity(n.Reference.Object, n.Reference.Generation)))
                {
                    entries.RemoveAll(e=>{charge(1);return owner.Matches(e.Name,"AF");});
                }
                if(n.Terminal&&!mergedWidget)
                {
                    var kind=snapshot.Fields[FieldIndex(n.Full)];
                    foreach(string key in new[]{"FT","Ff","V","DV","DA","Q","MaxLen","Opt"})
                    {
                        if((key is "DA" or "Q")&&kind is not (PdfTextFieldInfo or PdfComboBoxFieldInfo or PdfListBoxFieldInfo))continue;
                        if(key=="MaxLen"&&kind is not PdfTextFieldInfo)continue;
                        if(key=="Opt"&&kind is not (PdfCheckBoxFieldInfo or PdfRadioFieldInfo))continue;
                        entries.RemoveAll(e=>{charge(1);return owner.Matches(e.Name,key);});
                        var effective=await owner.FormEffective(c,n,form,key,key is "DA" or "Q").ConfigureAwait(false);
                        if(effective is null)continue;
                        // Materialized terminal inheritance makes canonical ancestor merging lossless.
                        c.Reserve(512);var one=new SortedDictionary<byte[],Value>(n.Dictionary.Items.Comparer){{System.Text.Encoding.ASCII.GetBytes(key),effective}};
                        var materialized=await Body(new Dictionary(one),null,true).ConfigureAwait(false);entries.Add(materialized.Entries[0]);
                    }
                }
                var kids=new List<CopiedPdfValue>();foreach(int child in n.Children){charge(1);if(keep[child])c.Add(kids,Ref(map[c.Nodes[child].Reference]));}
                foreach(var row in widgetRows){charge(1);if(ReferenceEquals(row.Owner,n)&&(!(preserveMergedFieldWidgets||row.Owner.RemoveMergedPrimaryAction)||row.Source.Reference!=n.Reference))c.Add(kids,Ref(row.Native));}
                if(kids.Count!=0)entries.Add(new(Bytes("Kids"u8.ToArray()),new(CopiedPdfKind.Array,items:c.Array(kids))));
                target.Value=new(CopiedPdfKind.Dictionary,entries:c.Array(entries));
                var output=new List<CopiedPdfEntry>(target.Value.Entries);retain(128L+32L*(output.Count+1));
                if(n.Parent is { } parent)output.Add(new(Bytes("Parent"u8.ToArray()),Ref(map[c.Nodes[parent].Reference])));
                else if(prefixObject is not null)output.Add(new(Bytes("Parent"u8.ToArray()),Ref(prefixObject)));
                target.FormOutputValue=new(CopiedPdfKind.Dictionary,entries:c.Array(output));
            }
            for(int i=0;i<widgetRows.Count;i++)
            {
                var row=widgetRows[i];formWidgetMergedFields[i]=(preserveMergedFieldWidgets||row.Owner.RemoveMergedPrimaryAction)&&row.Owner.Reference==row.Source.Reference;
                if(formWidgetMergedFields[i])
                {
                    var output=new List<CopiedPdfEntry>(row.Native.FormOutputValue!.Entries);retain(192L+32L*output.Count);
                    var page=new CopiedPdfObject(-1,CopiedPdfStreamKind.None){SaveObject=3+row.Occurrence};output.Add(new(Bytes("P"u8.ToArray()),Ref(page)));
                    row.Native.FormOutputValue=new(CopiedPdfKind.Dictionary,entries:c.Array(output));
                }
                else
                {
                    bool removeWidgetAf = owner.sanitizationWidgetedTextFieldAfRetainedIdentity is { } associatedTextField
                        && (associatedTextField.Owners ?? [associatedTextField.Field]).Contains(
                            new PdfRedactionSourceIdentity(row.Source.Reference.Object, row.Source.Reference.Generation));
                    row.Native.Value=await Body(row.Source.Dictionary,pages.Pages[row.Source.Page].Resources,false,
                        removeWidgetMetadata:owner.sanitizationWidgetXmpMetadataOwners?.ContainsKey(row.Source.Reference)==true,
                        removeAssociatedFileOwner:removeWidgetAf).ConfigureAwait(false);
                    var output=new List<CopiedPdfEntry>(row.Native.Value.Entries);retain(384L+32L*(output.Count+2));
                    output.Add(new(Bytes("Parent"u8.ToArray()),Ref(map[row.Owner.Reference])));
                    var page=new CopiedPdfObject(-1,CopiedPdfStreamKind.None){SaveObject=3+row.Occurrence};output.Add(new(Bytes("P"u8.ToArray()),Ref(page)));
                    row.Native.FormOutputValue=new(CopiedPdfKind.Dictionary,entries:c.Array(output));
                }
                formWidgets[i]=(row.Occurrence,Ref(row.Native));formWidgetFields[i]=row.Field;
                c.Add(projectedWidgets[row.Field],FormSnapshotProjection.Widget(row.Source.Info!,row.Occurrence,null,c.Reserve,charge));
            }
            await CaptureFormAnnotationOrder(c,pages,widgetRows).ConfigureAwait(false);
            var roots=new List<CopiedPdfValue>();foreach(var n in c.Nodes){charge(1);if(keep[n.Index]&&n.Parent is null)c.Add(roots,Ref(map[n.Reference]));}
            var rootFields=new CopiedPdfValue(CopiedPdfKind.Array,items:c.Array(roots));
            string prefixName=limits.FormFieldNamePrefix;
            if(prefixObject is not null)
            {
                retain(256);prefixObject.Value=new(CopiedPdfKind.Dictionary,entries:[new(Bytes("T"u8.ToArray()),PrefixText(prefixName)),new(Bytes("Kids"u8.ToArray()),rootFields)]);
                rootFields=new(CopiedPdfKind.Array,items:[Ref(prefixObject)]);
            }
            var rootBody=await Body(form,null,null).ConfigureAwait(false);var rootEntries=new List<CopiedPdfEntry>(rootBody.Entries);retain(256L+32L*rootEntries.Count);
            rootEntries.Add(new(Bytes("Fields"u8.ToArray()),rootFields));root.Value=new(CopiedPdfKind.Dictionary,entries:c.Array(rootEntries));formRoot=Ref(root);
            var hierarchy=new List<PdfFormHierarchyNode>();
            if(prefix){c.Reserve(256);c.Add(hierarchy,new(0,null,prefixName,prefixName,false,[]));}
            for(int i=0;i<c.Nodes.Count;i++)if(keep[i]){indexes[i]=hierarchy.Count;c.Add(hierarchy,null!);}
            for(int i=0;i<c.Nodes.Count;i++)if(keep[i])
            {
                var n=c.Nodes[i];var children=new List<int>();foreach(int child in n.Children){charge(1);if(keep[child])c.Add(children,indexes[child]);}
                c.Text(2L*n.Full.Length+2L*prefixName.Length+1);c.Reserve(256L+2L*n.Full.Length+2L*prefixName.Length);string full=prefix?prefixName+(n.Full.Length==0?"":"."+n.Full):n.Full;
                hierarchy[indexes[i]]=new(indexes[i],n.Parent is { } parent?indexes[parent]:prefix?0:null,n.Partial,full,n.Terminal,c.Array(children));
            }
            if(prefix){var children=new List<int>();foreach(var n in c.Nodes)if(keep[n.Index]&&n.Parent is null)c.Add(children,indexes[n.Index]);c.Reserve(256);hierarchy[0]=new(0,null,prefixName,prefixName,false,c.Array(children));}
            var fields=new List<PdfFormFieldInfo>();c.Reserve(128L+4L*snapshot.Fields.Count);var fieldIndexes=new int[snapshot.Fields.Count];
            for(int i=0;i<included.Length;i++)if(included[i])
            {
                var f=snapshot.Fields[i];fieldIndexes[i]=fields.Count;int at=indexes[f.HierarchyIndex];
                byte[]? appearance=null;foreach(var entry in map[c.Nodes[f.HierarchyIndex].Reference].Value.Entries)if(owner.Matches(entry.Name,"DA")&&entry.Value.Kind==CopiedPdfKind.String)appearance=entry.Value.Bytes;
                c.Add(fields,FormSnapshotProjection.Field(f,at,hierarchy[at].FullName,c.Array(projectedWidgets[i]),c.Reserve,charge,appearance));
            }
            for(int i=0;i<formWidgetFields.Length;i++){charge(1);formWidgetFields[i]=fieldIndexes[formWidgetFields[i]];}
            retain(128L+8L*hierarchy.Count);formHierarchyObjects=new CopiedPdfObject[hierarchy.Count];if(prefixObject is not null)formHierarchyObjects[0]=prefixObject;
            foreach(var n in c.Nodes){charge(1);if(keep[n.Index])formHierarchyObjects[indexes[n.Index]]=map[n.Reference];}
            formSnapshot=new(c.Array(fields),c.Array(hierarchy),snapshot.NeedAppearances,snapshot.SignatureFlags);formObjects=c.Array(owned);formTextBytes=c.TextBytes;formAppearanceBytes=c.AppearanceBytes;formNodes=c.NodeCount;formOptions=c.OptionCount;formInertOptionalContent=widgetRows.Any(row=>{charge(1);return row.Source.InertOptionalContent;});retain(c.Storage);

            int FieldIndex(string full){for(int i=0;i<snapshot.Fields.Count;i++){charge(full.Length+snapshot.Fields[i].FullName.Length+1);if(snapshot.Fields[i].FullName==full)return i;}throw new InvalidOperationException();}
            CopiedPdfValue PrefixText(string text)
            {c.Text(2L+2L*text.Length);retain(128L+2L*text.Length);var bytes=new byte[2+2*text.Length];bytes[0]=254;bytes[1]=255;for(int i=0;i<text.Length;i++){charge(1);bytes[2+2*i]=(byte)(text[i]>>8);bytes[3+2*i]=(byte)text[i];}return new(CopiedPdfKind.String,bytes:bytes);}
            CopiedPdfValue Ref(CopiedPdfObject value){retain(128);return new(CopiedPdfKind.Reference,target:value);}
            async ValueTask<CopiedPdfValue> Body(Dictionary dictionary,Dictionary? inherited,bool? fieldRole,bool removeMergedPrimaryAction=false,bool removeSanitizationXmpMetadata=false,bool removeWidgetMetadata=false,bool removeAssociatedFileOwner=false)
            {
                retain(128L+32L*dictionary.Items.Count);var entries=new List<CopiedPdfEntry>();
                foreach(var pair in dictionary.Items)
                {
                    charge(1);if(owner.Matches(pair.Key,"P")||owner.Matches(pair.Key,"Parent")||owner.Matches(pair.Key,"Fields")||owner.Matches(pair.Key,"Kids"))continue;
                    if(removeSanitizationXmpMetadata&&owner.Matches(pair.Key,"Metadata"))continue;
                    if(removeWidgetMetadata&&owner.Matches(pair.Key,"Metadata"))continue;
                    if(removeAssociatedFileOwner&&owner.Matches(pair.Key,"AF"))continue;
                    if(removeMergedPrimaryAction&&owner.Matches(pair.Key,"A"))continue;
                    if(fieldRole is not null&&owner.sanitizationActionsSelected&&owner.Matches(pair.Key,"AA"))continue;
                    if(fieldRole is not null&&owner.sanitizationActionsSelected&&owner.Matches(pair.Key,"A"))continue;
                    bool fieldKey=false;foreach(string key in new[]{"FT","T","TU","TM","Ff","V","DV","DA","Q","MaxLen","Opt","TI","I","RV","DS"})if(owner.Matches(pair.Key,key)){fieldKey=true;break;}
                    if(fieldRole is bool field && field!=fieldKey)continue;
                    CopiedPdfValue value;
                    if(owner.Matches(pair.Key,"DA")&&pair.Value is Text da)value=FormDa(da.Bytes);
                    else if(owner.Matches(pair.Key,"AP"))value=await CloneNavigationAppearanceMap(pair.Value,inherited, c.Asynchronous).ConfigureAwait(false);
                    else if(owner.Matches(pair.Key,"OC"))value=Clone(pair.Value,0,owner.sourceOptionalContent is {Active:true}?CopiedPdfStreamKind.OptionalMetadata:CopiedPdfStreamKind.None);
                    else if(owner.Matches(pair.Key,"DR"))value=await Resource(pair.Value,0).ConfigureAwait(false);
                    else if(owner.Matches(pair.Key,"MK") && await c.Resolve(pair.Value).ConfigureAwait(false) is Dictionary mk)
                    {
                        retain(128L+32L*mk.Items.Count);var visual=new CopiedPdfEntry[mk.Items.Count];int at=0;
                        foreach(var p in mk.Items){charge(1);visual[at++]=new(Bytes(p.Key),owner.Matches(p.Key,"I")||owner.Matches(p.Key,"RI")||owner.Matches(p.Key,"IX")?await CloneNavigationAppearanceEntry(p.Value,inherited,c.Asynchronous).ConfigureAwait(false):Clone(p.Value,0,CopiedPdfStreamKind.None));}
                        value=new(CopiedPdfKind.Dictionary,entries:visual);
                    }
                    else if((owner.Matches(pair.Key,"V")||owner.Matches(pair.Key,"DV")||owner.Matches(pair.Key,"RV")) && pair.Value is Reference textRef)
                    {
                        var header=c.Asynchronous?await owner.ReadImportObjectAsync(textRef).ConfigureAwait(false):owner.ReadImportObject(textRef);
                        if(header.Stream)
                        {
                            var text=c.Asynchronous?await owner.ReadImageCodecPayloadAsync(textRef,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormTextBytes,useImageLimit:false,limitName:"MaxFormTextBytes").ConfigureAwait(false):owner.ReadImageCodecPayload(textRef,c.Origin,terminal:false,maximumBytes:c.Limits.MaxFormTextBytes,useImageLimit:false,limitName:"MaxFormTextBytes");
                            try
                            {
                                retain(128L+text.Length);payload(text.Length);charge(text.Length);var copy=new byte[text.Length];
                                for(int i=0;i<copy.Length;i+=1024){int n=Math.Min(1024,copy.Length-i);owner.budget.Check(c.Origin);charge(n);text.AsSpan(i,n).CopyTo(copy.AsSpan(i,n));}
                                value=new(CopiedPdfKind.String,bytes:copy);
                            }
                            finally{owner.budget.ReleaseStorage(ImageCodecArrayStorage(text.Length));}
                        }
                        else value=Clone(header.Value,0,CopiedPdfStreamKind.None);
                    }
                    else value=Clone(pair.Value,0,CopiedPdfStreamKind.None);
                    entries.Add(new(Bytes(pair.Key),value));
                }
                retain(64L+16L*entries.Count);return new(CopiedPdfKind.Dictionary,entries:entries.ToArray());
            }
            byte[] FontKey(byte[] original)
            {
                string prefix=limits.FormResourcePrefix;retain(128L+prefix.Length+2L*original.Length);c.Text(prefix.Length+2L*original.Length);
                var bytes=new byte[prefix.Length+2*original.Length];for(int i=0;i<prefix.Length;i++)bytes[i]=(byte)prefix[i];
                ReadOnlySpan<byte> hex="0123456789ABCDEF"u8;for(int i=0;i<original.Length;i++){charge(1);bytes[prefix.Length+2*i]=hex[original[i]>>4];bytes[prefix.Length+2*i+1]=hex[original[i]&15];}return bytes;
            }
            CopiedPdfValue FormDa(byte[] original)
            {
                c.Reserve(256L+8L*original.Length+4L*limits.FormResourcePrefix.Length*original.Length);var result=new List<byte>();
                for(int i=0;i<original.Length;)
                {
                    charge(1);byte b=original[i++];result.Add(b);
                    if(b=='%'){while(i<original.Length&&original[i] is not (10 or 13)){charge(1);result.Add(original[i++]);}continue;}
                    if(b!='/')continue;var name=new List<byte>();
                    while(i<original.Length&&original[i]>32&&original[i]!=(byte)'/'&&original[i]!=(byte)'%'&&original[i]!=(byte)'['&&original[i]!=(byte)']')
                    {charge(1);byte ch=original[i++];if(ch=='#'&&i+1<original.Length){ch=(byte)((Hex(original[i])<<4)|Hex(original[i+1]));i+=2;}name.Add(ch);}
                    result.AddRange(FontKey(name.ToArray()));
                }
                c.Text(result.Count);c.Appearance(result.Count);retain(128L+result.Count);return new(CopiedPdfKind.String,bytes:result.ToArray());
                static int Hex(byte b)=>b is >=(byte)'0' and <=(byte)'9'?b-'0':b is >=(byte)'A' and <=(byte)'F'?b-'A'+10:b-'a'+10;
            }
            async ValueTask<CopiedPdfValue> Resource(Value raw,int role)
            {
                charge(1);if(raw is Null)return Clone(raw,0,CopiedPdfStreamKind.None);
                var dictionary=await owner.FormNonstreamDictionary(c,raw).ConfigureAwait(false);
                if(role==2 && !owner.FormStandardFont(c,dictionary))return Clone(raw,0,CopiedPdfStreamKind.None);
                CopiedPdfObject? target=null;
                if(raw is Reference reference)
                {
                    identity(reference.Object,reference.Generation,0);
                    if(roles.TryGetValue((reference,role),out var existing))return Ref(existing);
                    if(owned.Count+formRoleObjects.Count>=limits.MaxClosureObjects-count)throw owner.budget.Limit("MaxClosureObjects",c.Origin);
                    retain(640);target=new(-1,CopiedPdfStreamKind.None);roles.Add((reference,role),target);
                    if(formRoleObjects.Count==formRoleObjects.Capacity){int capacity=Math.Max(4,formRoleObjects.Count*2);retain(64L+8L*capacity);formRoleObjects.Capacity=capacity;}
                    formRoleObjects.Add(target);
                }
                retain(128L+32L*dictionary.Items.Count);var values=new CopiedPdfEntry[dictionary.Items.Count];int at=0;
                foreach(var pair in dictionary.Items)
                {
                    charge(1);var value=role switch
                    {
                        0 when owner.Matches(pair.Key,"Font")=>await Resource(pair.Value,1).ConfigureAwait(false),
                        0=>Clone(pair.Value,0,CopiedPdfStreamKind.None),
                        1=>await Resource(pair.Value,2).ConfigureAwait(false),
                        _=>Clone(pair.Value,0,CopiedPdfStreamKind.None)
                    };
                    values[at++]=new(role==1?FontKey(pair.Key):Bytes(pair.Key),value);
                }
                var body=new CopiedPdfValue(CopiedPdfKind.Dictionary,entries:values);
                if(target is null)return body;target.Value=body;return Ref(target);
            }
        }

        private void TransferForm(CopiedPdfBatch batch)
        {
            if(formRoot is null)return;
            int formCount=checked(formObjects.Length+formRoleObjects.Count);
            if(formCount>limits.MaxClosureObjects-batch.Objects.Length)throw owner.budget.Limit("MaxClosureObjects");
            retain(64L+8L*(batch.Objects.Length+formCount));var all=new CopiedPdfObject[batch.Objects.Length+formCount];
            for(int i=0;i<batch.Objects.Length;i++){charge(1);all[i]=batch.Objects[i];}
            for(int i=0;i<formObjects.Length;i++){charge(1);formObjects[i].Index=batch.Objects.Length+i;all[batch.Objects.Length+i]=formObjects[i];}
            for(int i=0;i<formRoleObjects.Count;i++){charge(1);formRoleObjects[i].Index=batch.Objects.Length+formObjects.Length+i;all[batch.Objects.Length+formObjects.Length+i]=formRoleObjects[i];}
            batch.Objects=all;batch.FormRoot=formRoot;batch.FormWidgets=formWidgets;batch.FormSnapshot=formSnapshot;batch.FormWidgetFields=formWidgetFields;batch.FormWidgetMergedFields=formWidgetMergedFields;batch.FormHierarchyObjects=formHierarchyObjects;batch.FormTextBytes=formTextBytes;batch.FormAppearanceBytes=formAppearanceBytes;batch.FormNodes=formNodes;batch.FormOptions=formOptions;batch.FormInertOptionalContent=formInertOptionalContent;
            batch.FormAnnotationOrder=formAnnotationOrder;
            formRoot=null;formWidgets=[];formWidgetFields=[];formWidgetMergedFields=[];formHierarchyObjects=[];formObjects=[];formRoleObjects.Clear();formSnapshot=null;formAnnotationOrder=[];
        }
    }
}
