using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private FontUse[] authoredFormFontUses=[];
    private long authoredFormStorage;
    private bool formFontsRequireResourceSave;
    private sealed class AuthoredFormNode(string partial,string full,AuthoredFormNode? parent,CopiedPdfObject native)
    {
        internal readonly string Partial=partial,Full=full;
        internal readonly AuthoredFormNode? Parent=parent;
        internal readonly CopiedPdfObject Native=native;
        internal readonly List<AuthoredFormNode> Children=[];
        internal AuthoredField? Field;
        internal int Index;
    }
    private sealed class AuthoredField
    {
        internal List<CopiedPdfEntry> Entries=[];
        internal PdfFormWidgetInfo[] Widgets=[];
        internal CopiedPdfObject[] NativeWidgets=[];
        internal Func<int,string,PdfFormFieldInfo> Snapshot=null!;
    }
    private sealed class FormAuthoringCandidate(PdfDocumentBuilder owner,PatternOperation operation)
    {
        internal readonly PatternOperation Operation=operation;
        internal readonly List<AuthoredFormNode> Roots=[],Nodes=[];
        internal readonly List<AuthoredFormNode> Terminals=[];
        internal readonly List<CopiedPdfObject> Objects=[];
        internal readonly List<FontUse> FontUses=[],NewFontUses=[];
        internal readonly List<CopiedPdfValue> FontReferences=[];
        internal readonly List<(int Page,CopiedPdfValue Widget)> Widgets=[];
        internal long Storage,TextBytes,AppearanceBytes,PersistentFontStorage;
        internal int NodeCount,WidgetCount,OptionCount;
        internal uint SignatureFlags;
        internal void Option(int count=1){Operation.Charge(count);RequireCapacity(owner.options.MaxFormOptions,checked(OptionCount+(long)count),"MaxFormOptions",Operation.Name);OptionCount+=count;}
        internal void Reserve(long amount){Operation.Reserve(amount);Storage=checked(Storage+amount);}
        internal void Node(int count=1){Operation.Charge(count);RequireCapacity(owner.options.MaxFormNodes,checked(NodeCount+(long)count),"MaxFormNodes",Operation.Name);NodeCount+=count;}
        internal void TextBytesAdd(long amount){Operation.Charge(amount);RequireCapacity(owner.options.MaxFormTextBytes,checked(TextBytes+amount),"MaxFormTextBytes",Operation.Name);TextBytes+=amount;}
        internal T[] Array<T>(int count,int size=16)
        {if(count<0||count>System.Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",Operation.Name);Reserve(ImportArrayStorage(count,size));Operation.Charge(count);var result=new T[count];if((object)result is byte[] bytes)Operation.OwnPlaintext(bytes);return result;}
        internal T[] Snapshot<T>(List<T> list,int size=16)
        {var result=Array<T>(list.Count,size);for(int i=0;i<result.Length;i++){Operation.Charge(1);result[i]=list[i];}return result;}
        internal void Add<T>(List<T> list,T value)
        {if(list.Count==list.Capacity){int capacity=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*list.Capacity));if(capacity<=list.Count)throw ContentLimit("MaxAccountedStorageBytes",Operation.Name);Reserve(ImportArrayStorage(capacity,16));list.Capacity=capacity;}list.Add(value);}
        internal string Text(string value)
        {
            ArgumentNullException.ThrowIfNull(value,"form");long bytes=0;
            for(int i=0;i<value.Length;i++)
            {
                Operation.Charge(1);char ch=value[i];
                if(char.IsHighSurrogate(ch)){if(++i>=value.Length||!char.IsLowSurrogate(value[i]))throw new ArgumentException("Invalid Unicode form text.","form");Operation.Charge(1);bytes+=4;}
                else if(char.IsLowSurrogate(ch))throw new ArgumentException("Invalid Unicode form text.","form");else bytes+=ch<128?1:ch<2048?2:3;
            }
            TextBytesAdd(bytes);Reserve(128L+2L*value.Length);
            return string.Create(value.Length,(value,Operation),static (output,state)=>
            {for(int i=0;i<output.Length;i+=1024){int count=Math.Min(1024,output.Length-i);state.Operation.Charge(count);state.value.AsSpan(i,count).CopyTo(output.Slice(i,count));}});
        }
        internal string? Optional(string? value)=>value is null?null:Text(value);
        internal byte[] Ascii(string value)
        {TextBytesAdd(value.Length);var bytes=Array<byte>(value.Length,1);for(int i=0;i<bytes.Length;i++){Operation.Charge(1);if(value[i]>127)throw new InvalidOperationException();bytes[i]=(byte)value[i];}return bytes;}
        internal CopiedPdfValue Name(string name){Node();Reserve(128);return new(CopiedPdfKind.Name,bytes:Ascii(name));}
        internal CopiedPdfValue Number(long number){Node();Reserve(128);return new(CopiedPdfKind.Number,integer:number);}
        internal CopiedPdfValue Real(double number){Node();Reserve(128);return new(CopiedPdfKind.Number,real:number);}
        internal CopiedPdfValue Boolean(bool value){Node();Reserve(128);return new(CopiedPdfKind.Boolean,integer:value?1:0);}
        internal CopiedPdfValue Ref(CopiedPdfObject target){Node();Reserve(128);return new(CopiedPdfKind.Reference,target:target);}
        internal CopiedPdfValue TextValue(string value)
        {
            long length=checked(2L+2L*value.Length);TextBytesAdd(length);if(length>System.Array.MaxLength)throw ContentLimit("MaxFormTextBytes",Operation.Name);
            var bytes=Array<byte>((int)length,1);bytes[0]=254;bytes[1]=255;
            for(int i=0;i<value.Length;i++){Operation.Charge(1);bytes[2+2*i]=(byte)(value[i]>>8);bytes[3+2*i]=(byte)value[i];}
            Node();Reserve(128);return new(CopiedPdfKind.String,bytes:bytes);
        }
        internal CopiedPdfValue ArrayValue(CopiedPdfValue[] items){Node(items.Length+1);Reserve(128);return new(CopiedPdfKind.Array,items:items);}
        internal CopiedPdfValue Dictionary(List<CopiedPdfEntry> entries){Node(entries.Count+1);Reserve(128);return new(CopiedPdfKind.Dictionary,entries:Snapshot(entries));}
        internal void Entry(List<CopiedPdfEntry> entries,string name,CopiedPdfValue value)=>Add(entries,new(Ascii(name),value));
        internal CopiedPdfObject Object(CopiedPdfValue? value=null)
        {RequireCapacity(owner.options.MaxIndirectObjects,Objects.Count+1L,"MaxIndirectObjects",Operation.Name);Node();Reserve(256);var result=new CopiedPdfObject(Objects.Count,CopiedPdfStreamKind.None){Value=value!};Add(Objects,result);return result;}
    }

    public void SetForm(PdfFormDefinition? form,CancellationToken cancellationToken=default)
    {
        using var operation=PatternOperation.Begin(this,nameof(SetForm),cancellationToken, AuthorizationAccess.General);
        if (form is not null) RequireFormSetStructureCompatibility(operation);
        CopiedPdfBatch? old=null,beforeOld=null;
        for(var current=copiedBatches;current is not null;current=current.Next)
        {operation.Charge(1);if(current.FormRoot is not null&&current.AuthoredForm){old=current;break;}beforeOld=current;}
        bool retainOld=FormFlattenReachesBatch(old,operation,cancellationToken);
        if(form is null)
        {
            var structureRemoval=StageAssociatedFormRemoval(operation);
            using var structureRevisions=structureRemoval?.StageRevisions(operation);
            var annotationSlots = StageFormAnnotationSlots(operation, [], cancellationToken);
            var plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
                annotationsFor:page=>{foreach(var binding in annotationSlots){operation.Charge(1);if(ReferenceEquals(binding.Page,page))return binding.Slots;}return [];},formRootFor:_=>null);
            ChargeFormRemoval(operation);operation.Commit();structureRemoval?.Apply(this,operation,structureRevisions);if(structureRemoval is not null)InvalidateStructureAuthoringClaim();ClearFormRoots();PublishFormLifecycle(null);PublishAnnotationSlots(annotationSlots);ReplaceAuthoredForm(old,beforeOld,null,retainOld);liveStorage-=authoredFormStorage;authoredFormStorage=0;authoredFormFontUses=[];plaintext?.Apply();return;
        }
        operation.Reserve(2048);var c=new FormAuthoringCandidate(this,operation);c.Storage=2048;
        var definitions=form.Fields;ArgumentNullException.ThrowIfNull(definitions,nameof(form));
        if(definitions.Count>options.MaxFormFields)throw ContentLimit("MaxFormFields",nameof(SetForm));
        var inputs=c.Array<PdfFormFieldDefinition>(definitions.Count);
        for(int i=0;i<inputs.Length;i++)
        {operation.Charge(1);inputs[i]=definitions[i]??throw new ArgumentException("Null form field definition.",nameof(form));}
        for(int i=0;i<inputs.Length;i++)
        {
            // Fund each variant's preparation frame and snapshot closure before entry.
            c.Reserve(1024);operation.Charge(1);
            switch(inputs[i])
            {
                case PdfTextFieldDefinition text:BuildAuthoredTextField(c,text);break;
                case PdfCheckBoxFieldDefinition or PdfRadioFieldDefinition or PdfPushButtonFieldDefinition:BuildAuthoredButtonField(c,inputs[i]);break;
                case PdfComboBoxFieldDefinition or PdfListBoxFieldDefinition:BuildAuthoredChoiceField(c,inputs[i]);break;
                case PdfUnsignedSignatureFieldDefinition signature:BuildAuthoredUnsignedSignatureField(c,signature);break;
                default:throw new ArgumentException("Unknown form field definition.",nameof(form));
            }
        }
        var root=c.Object();var fontEntries=new List<CopiedPdfEntry>();
        for(int i=0;i<c.FontUses.Count;i++)c.Entry(fontEntries,FormFontKey(i),c.FontReferences[i]);
        var drEntries=new List<CopiedPdfEntry>();c.Entry(drEntries,"Font",c.Dictionary(fontEntries));
        var rootEntries=new List<CopiedPdfEntry>();
        var rootFields=c.Array<CopiedPdfValue>(c.Roots.Count);
        for(int i=0;i<rootFields.Length;i++)rootFields[i]=c.Ref(c.Roots[i].Native);
        c.Entry(rootEntries,"Fields",c.ArrayValue(rootFields));c.Entry(rootEntries,"NeedAppearances",c.Boolean(c.Widgets.Count!=0));
        c.Entry(rootEntries,"DR",c.Dictionary(drEntries));if(c.SignatureFlags!=0)c.Entry(rootEntries,"SigFlags",c.Number(c.SignatureFlags));root.Value=c.Dictionary(rootEntries);
        var ordered=c.Array<AuthoredFormNode>(c.Nodes.Count);int next=0;
        var stack=new List<AuthoredFormNode>();for(int i=c.Roots.Count-1;i>=0;i--)c.Add(stack,c.Roots[i]);
        while(stack.Count!=0)
        {operation.Charge(1);var n=stack[^1];stack.RemoveAt(stack.Count-1);n.Index=next;ordered[next++]=n;for(int i=n.Children.Count-1;i>=0;i--)c.Add(stack,n.Children[i]);}
        var hierarchy=c.Array<PdfFormHierarchyNode>(ordered.Length);
        foreach(var n in ordered)
        {
            operation.Charge(1);var entries=new List<CopiedPdfEntry>();c.Entry(entries,"T",c.TextValue(n.Partial));
            var children=c.Array<CopiedPdfValue>(n.Field is { } f?f.NativeWidgets.Length:n.Children.Count);
            if(n.Field is { } terminal)
            {
                for(int i=0;i<children.Length;i++)children[i]=c.Ref(terminal.NativeWidgets[i]);
                foreach(var entry in terminal.Entries)c.Add(entries,entry);
            }
            else for(int i=0;i<children.Length;i++)children[i]=c.Ref(n.Children[i].Native);
            if(children.Length!=0)c.Entry(entries,"Kids",c.ArrayValue(children));
            n.Native.Value=c.Dictionary(entries);
            var output=new List<CopiedPdfEntry>();foreach(var entry in n.Native.Value.Entries)c.Add(output,entry);
            if(n.Parent is { } parent)c.Entry(output,"Parent",c.Ref(parent.Native));n.Native.FormOutputValue=c.Dictionary(output);
            var indexes=c.Array<int>(n.Children.Count,4);for(int i=0;i<indexes.Length;i++)indexes[i]=n.Children[i].Index;
            c.Reserve(192);hierarchy[n.Index]=new(n.Index,n.Parent?.Index,n.Partial,n.Full,n.Field is not null,indexes);
        }
        var fields=c.Array<PdfFormFieldInfo>(c.Terminals.Count);
        for(int i=0;i<fields.Length;i++)
        {var n=c.Terminals[i];var f=n.Field!;c.Reserve(384);fields[i]=f.Snapshot(n.Index,n.Full);}
        c.Reserve(256);var snapshot=new PdfForm(fields,hierarchy,c.Widgets.Count!=0,c.SignatureFlags);
        c.Reserve(256);var batch=new CopiedPdfBatch(c.Snapshot(c.Objects),[])
        {AuthoredForm=true,FormRoot=c.Ref(root),FormWidgets=c.Snapshot(c.Widgets,24),FormSnapshot=snapshot,FormTextBytes=c.TextBytes,FormAppearanceBytes=c.AppearanceBytes,FormNodes=c.NodeCount,FormOptions=c.OptionCount};
        batch.FormHierarchyObjects=c.Array<CopiedPdfObject>(ordered.Length);for(int i=0;i<ordered.Length;i++){operation.Charge(1);batch.FormHierarchyObjects[i]=ordered[i].Native;}
        batch.FormWidgetFields=c.Array<int>(c.Widgets.Count,4);for(int f=0,at=0;f<fields.Length;f++)for(int w=0;w<fields[f].Widgets.Count;w++){operation.Charge(1);batch.FormWidgetFields[at++]=f;}
        var destination=c.Array<Page>(pageCount);for(int i=0;i<pageCount;i++){operation.Charge(1);destination[i]=pages[i];}
        c.Reserve(256);var part=BindFormPart(batch,destination,0,c.Reserve,operation.Charge);
        var lifecycle=StageFormLifecycle([part],destination,c.Reserve,operation.Charge,operation.Name);
        var associatedReplacement=StageAssociatedFormReplacement(operation,lifecycle.Parts);
        var annotationBindings = StageFormAnnotationSlots(operation, lifecycle.Parts, cancellationToken);
        ChargeFormRemoval(operation);
        var uses=c.Snapshot(c.FontUses);var newUses=c.Snapshot(c.NewFontUses);
        long objects=checked(copiedObjectCount-(retainOld?0:(old?.Objects.Length??0))+batch.Objects.Length);
        long fontObjects=0;foreach(var use in newUses){operation.Charge(1);fontObjects+=FontObjectCount(use.Font);}
        RequireCapacity(options.MaxFonts,(long)usedFontCount+newUses.Length+copiedFontCount,"MaxFonts",operation.Name);
        RequireCapacity(options.MaxIndirectObjects,2L+pageCount+(documentInfo is null?0:1)+contentPageCount+usedFontObjectCount+fontObjects+usedImageObjectCount+objects-c.FontUses.Count+ScaleObjectCount,"MaxIndirectObjects",operation.Name);
        int nextFontCount=checked(usedFontCount+newUses.Length),nextFontObjectCount=checked(usedFontObjectCount+(int)fontObjects);
        for(int i=0;i<newUses.Length;i++){operation.Charge(1);newUses[i].Id=usedFontCount+i+1;newUses[i].Next=i+1<newUses.Length?newUses[i+1]:null;}
        var plaintextReplacement=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            annotationsFor:page=>{foreach(var binding in annotationBindings){operation.Charge(1);if(ReferenceEquals(binding.Page,page))return binding.Slots;}return [];},
            formRootFor:_=>null,extraRoots:(visit,_)=>visit(batch.FormRoot!));
        operation.Commit();
        associatedReplacement?.Apply(operation);
        if(newUses.Length!=0){if(lastUsedFont is null)usedFonts=newUses[0];else lastUsedFont.Next=newUses[0];lastUsedFont=newUses[^1];usedFontCount=nextFontCount;usedFontObjectCount=nextFontObjectCount;}
        ClearFormRoots();PublishFormLifecycle(lifecycle);PublishAnnotationSlots(annotationBindings);ReplaceAuthoredForm(old,beforeOld,batch,retainOld);liveStorage-=authoredFormStorage;authoredFormStorage=c.Storage-c.PersistentFontStorage-lifecycle.Storage;formFontsRequireResourceSave|=c.PersistentFontStorage!=0;authoredFormFontUses=uses;
        plaintextReplacement?.Apply();
        if (authoredStructure is not null) InvalidateStructureAuthoringClaim();
    }

    private void ChargeFormRemoval(PatternOperation operation)
    {for(var batch=copiedBatches;batch is not null;batch=batch.Next)operation.Charge(1L+batch.FormHierarchyObjects.Length+batch.FormWidgets.Length);}
    private void ClearFormRoots()
    {for(var batch=copiedBatches;batch is not null;batch=batch.Next){if(batch.FormRoot?.Target is { } root)root.FormOutputValue=null;foreach(var field in batch.FormHierarchyObjects)field.FormOutputValue=null;foreach(var widget in batch.FormWidgets)widget.Widget.Target!.FormOutputValue=null;batch.FormRoot=null;batch.FormSnapshot=null;batch.FormWidgets=[];batch.FormWidgetFields=[];batch.FormHierarchyObjects=[];}}
    private void ReplaceAuthoredForm(CopiedPdfBatch? previous,CopiedPdfBatch? before,CopiedPdfBatch? replacement,bool retainPrevious=false)
    {
        if(previous is not null&&!retainPrevious)
        {if(before is null)copiedBatches=previous.Next;else before.Next=previous.Next;if(ReferenceEquals(lastCopiedBatch,previous))lastCopiedBatch=before;copiedObjectCount-=previous.Objects.Length;previous.Next=null;}
        if(replacement is not null)
        {if(lastCopiedBatch is null)copiedBatches=replacement;else lastCopiedBatch.Next=replacement;lastCopiedBatch=replacement;copiedObjectCount+=replacement.Objects.Length;}
    }
    private static string FormFontKey(int index)=>"FF"+(index+1).ToString(CultureInfo.InvariantCulture);
}
