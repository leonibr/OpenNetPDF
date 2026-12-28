namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Freeze syntax separately from actual PDF strings. Counting and both output
    // paths retain string boundaries without reparsing lexical fragments. No
    // output identity is written into a live node or snapshot-local attribute Index.
    private void StageStructureAttributeSave(StructureSavePlan plan,AuthoredStructureState state,Func<int> number,
        Action<long> reserve,Action<long> release,Action<long> work,Action<long> node,Action check,string operation)
    {
        long scratch=0;Scratch(512);
        var numbers=new Dictionary<PdfStructureAttributeObjectInfo,int>(ReferenceEqualityComparer.Instance);
        var objects=new List<PdfStructureAttributeObjectInfo>();
        try
        {
            if(state.ClassMap is { } classes)
            {
                foreach(var definition in classes)
                {
                    Work(1);if(!definition.IsArray&&definition.AttributeObjects.Count!=1)throw Invalid();
                    foreach(var attribute in definition.AttributeObjects){Work(1);Register(attribute);}
                }
            }
            foreach(var element in plan.Elements)
            {
                Work(1);if(element.Revision is <0)throw Invalid();
                if(element.Attributes is { } attributes)
                {
                    if(!attributes.IsArray&&(attributes.Entries.Count!=1||attributes.Entries[0].Revision is not null))throw Invalid();
                    foreach(var binding in attributes.Entries){Work(1);if(binding.Revision is <0)throw Invalid();Register(binding.AttributeObject);}
                }
                if(element.AttributeClasses is { } bindings)
                {
                    if(!bindings.IsArray&&(bindings.Entries.Count!=1||bindings.Entries[0].Revision is not null))throw Invalid();
                    foreach(var binding in bindings.Entries)
                    {
                        Work(1);if(binding.Revision is <0)throw Invalid();bool found=false;
                        foreach(var definition in state.ClassMap??[])
                        {Work(1);if(ReferenceEquals(definition,binding.Class))found=true;}
                        if(!found)throw Invalid();
                    }
                }
            }
            reserve(ImportArrayStorage(objects.Count,IntPtr.Size));Work(objects.Count);plan.AttributeObjects=new StructureSaveAttributeObject[objects.Count];
            for(int i=0;i<objects.Count;i++)
            {
                Work(1);var attribute=objects[i];reserve(96);
                var body=Freeze((emit,text,bytes,reference,temporary)=>EmitStructureStandardAttributeObject(attribute,emit,text,bytes,Work,temporary,node));
                try{plan.AttributeObjects[i]=new(numbers[attribute],body);}
                catch{ClearStructureAttributeFragments(body);throw;}
            }
            if(state.ClassMap is { } map)
                plan.ClassMapMetadata=Freeze((emit,text,bytes,reference,temporary)=>EmitStructureAttributeClassMap(map,NumberFor,emit,reference,Work,node));
            for(int i=0;i<plan.Elements.Length;i++)
            {
                Work(1);var element=plan.Elements[i];
                if(element.Revision is null&&element.Attributes is null&&element.AttributeClasses is null)continue;
                var metadata=Freeze((emit,text,bytes,reference,temporary)=>EmitStructureAttributeMetadata(element.Revision,element.Attributes,element.AttributeClasses,NumberFor,emit,reference,Work,temporary,node));
                try{reserve(128);plan.Elements[i]=element with{Attributes=null,AttributeClasses=null,AttributeMetadata=metadata};}
                catch{ClearStructureAttributeFragments(metadata);throw;}
            }
            check();
        }
        finally{numbers.Clear();objects.Clear();release(scratch);}

        void Register(PdfStructureAttributeObjectInfo attribute)
        {
            Work(1);if(attribute.Index is null)throw Invalid();if(numbers.ContainsKey(attribute))return;
            if(objects.Count==objects.Capacity)
            {
                int capacity=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*objects.Capacity));
                if(capacity<=objects.Count)throw ContentLimit("MaxAccountedStorageBytes",operation);
                Scratch(ImportArrayStorage(capacity,IntPtr.Size));Work(capacity);objects.Capacity=capacity;
            }
            Scratch(128);numbers.Add(attribute,number());objects.Add(attribute);
        }
        int NumberFor(PdfStructureAttributeObjectInfo attribute)
        {Work(1);return numbers.TryGetValue(attribute,out int value)?value:throw Invalid();}
        StructureSaveFragment[] Freeze(Action<TextFragment,Action<string,bool>,Action<IReadOnlyList<byte>>,Action<int>,Action<long>> write)
        {
            const int capacity=2048;long temporary=0;Temporary(256+ImportArrayStorage(capacity,sizeof(char)));Work(2L*capacity);
            var buffer=new char[capacity];var chunks=new List<StructureSaveFragment>();int used=0;
            StructureSaveFragment[]? result=null;bool transferred=false;
            try
            {
                write(Emit,Text,Bytes,Reference,Temporary);Flush();
                reserve(ImportArrayStorage(chunks.Count,System.Runtime.CompilerServices.Unsafe.SizeOf<StructureSaveFragment>()));
                Work(2L*chunks.Count); // Allocation/copy and eventual recipe-reference retirement.
                result=new StructureSaveFragment[chunks.Count];
                for(int i=0;i<result.Length;i++){Work(1);result[i]=chunks[i];}
                transferred=true;return result;
            }
            finally
            {
                if(!transferred)
                {
                    foreach(var fragment in chunks)if(fragment.Kind==StructureSaveFragmentKind.ByteString&&fragment.Bytes is { } bytes)System.Array.Clear(bytes);
                    if(result is not null)System.Array.Clear(result);
                }
                System.Array.Clear(buffer);chunks.Clear();release(temporary);
            }
            void Emit(ReadOnlySpan<char> text)
            {
                while(!text.IsEmpty)
                {
                    int count=Math.Min(Math.Min(text.Length,capacity-used),1024);Work(count);
                    text[..count].CopyTo(buffer.AsSpan(used));used+=count;text=text[count..];if(used==capacity)Flush();
                }
            }
            void Flush()
            {
                if(used==0)return;
                Grow();reserve(checked(64L+2L*used));Work(used);
                chunks.Add(new(StructureSaveFragmentKind.Syntax,new string(buffer,0,used)));used=0;
            }
            void Grow()
            {
                if(chunks.Count<chunks.Capacity)return;
                int size=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*chunks.Capacity));
                if(size<=chunks.Count)throw ContentLimit("MaxAccountedStorageBytes",operation);
                Temporary(ImportArrayStorage(size,System.Runtime.CompilerServices.Unsafe.SizeOf<StructureSaveFragment>()));
                Work(size);chunks.Capacity=size;
            }
            void Text(string text,bool ascii)
            {
                Flush();Grow();Work(1);
                // Immutable caller metadata stays rooted by the owning save plan;
                // encoding/BOM is applied only at the actual typed output boundary.
                chunks.Add(new(StructureSaveFragmentKind.TextString,text,ascii));
            }
            void Reference(int number)
            {
                if(number<=0)throw Invalid();
                Flush();Grow();Work(1);
                chunks.Add(new(StructureSaveFragmentKind.Reference,ReferenceId:number));
            }
            void Bytes(IReadOnlyList<byte> bytes)
            {
                Flush();Grow();int count=bytes.Count;
                if(count<0||count>System.Array.MaxLength)throw ContentLimit("MaxAccountedStorageBytes",operation);
                reserve(ImportArrayStorage(count,1));Work(2L*count+1); // Prepay allocation and private-copy erasure.
                var copy=new byte[count];bool owned=false;
                try
                {
                    for(int at=0;at<count;at++){Work(1);copy[at]=bytes[at];}
                    chunks.Add(new(StructureSaveFragmentKind.ByteString,Bytes:copy));owned=true;
                }
                finally{if(!owned)System.Array.Clear(copy);}
            }
            void Temporary(long bytes){reserve(bytes);temporary=checked(temporary+bytes);}
        }
        void Work(long amount){do{check();long count=Math.Min(amount,1024);work(count);amount-=count;}while(amount!=0);}
        void Scratch(long bytes){reserve(bytes);scratch=checked(scratch+bytes);}
        static InvalidOperationException Invalid()=>new("The retained structure attributes cannot be serialized.");
    }

    private static void ClearStructureAttributeFragments(StructureSaveFragment[]? fragments)
    {
        if(fragments is null)return;
        foreach(var fragment in fragments)
            if(fragment.Kind==StructureSaveFragmentKind.ByteString&&fragment.Bytes is { } bytes)System.Array.Clear(bytes);
        System.Array.Clear(fragments);
    }

    private void EmitStructureAttributeFragments(StructureSaveFragment[]? fragments,TextFragment emit,Action<long> work,bool record=false)
    {
        if(fragments is null)return;
        foreach(var fragment in fragments)
        {
            work(1);
            switch(fragment.Kind)
            {
                case StructureSaveFragmentKind.Syntax:emit(fragment.Text!);break;
                case StructureSaveFragmentKind.TextString:EmitNavigationText(fragment.Text!,fragment.Ascii,emit,work);break;
                case StructureSaveFragmentKind.ByteString:EmitStructureBytes(fragment.Bytes!,emit,work);break;
                case StructureSaveFragmentKind.Reference:EmitStructureReference(fragment.ReferenceId,emit,work,record);break;
                default:throw new InvalidOperationException("Unknown structure save fragment.");
            }
        }
    }

    private async ValueTask WriteStructureAttributeFragmentsAsync(StructureSaveFragment[]? fragments,BlankAsyncWriter writer)
    {
        if(fragments is null)return;
        foreach(var fragment in fragments)
        {
            writer.ChargeGeometry(1);
            if(fragment.Kind==StructureSaveFragmentKind.TextString)
            {await WriteNavigationTextAsync(fragment.Text!,fragment.Ascii,writer).ConfigureAwait(false);continue;}
            if(fragment.Kind==StructureSaveFragmentKind.ByteString)
            {await WriteStructureBytesAsync(fragment.Bytes!,writer).ConfigureAwait(false);continue;}
            if(fragment.Kind==StructureSaveFragmentKind.Reference)
            {await WriteLinearizationReferenceAsync(writer,fragment.ReferenceId).ConfigureAwait(false);continue;}
            if(fragment.Kind!=StructureSaveFragmentKind.Syntax)throw new InvalidOperationException("Unknown structure save fragment.");
            string syntax=fragment.Text!;
            for(int offset=0;offset<syntax.Length;)
            {
                int count=Math.Min(writer.Bytes!.Length,syntax.Length-offset);
                int prepared=PrepareAsyncWrite(writer,syntax.AsSpan(offset,count));
                await WritePreparedAsync(writer,prepared).ConfigureAwait(false);offset+=count;
            }
        }
    }
}
