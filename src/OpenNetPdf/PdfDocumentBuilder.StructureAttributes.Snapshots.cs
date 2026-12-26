namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureAttributeSnapshotCopy(StructureImportContext c)
    {
        private readonly Dictionary<PdfStructureAttributeObjectInfo,PdfStructureAttributeObjectInfo> objects=new(ReferenceEqualityComparer.Instance);
        internal PdfStructureAttributeClassInfo[]? Classes;
        internal PdfStructureAttributeClassInfo[]? CopyClasses(PdfStructureAttributeClassInfo[]? source)
        {
            c.Reserve(256);if(source is null)return null;
            var result=c.Array<PdfStructureAttributeClassInfo>(source.Length,IntPtr.Size);
            for(int i=0;i<result.Length;i++){
                c.Node();var entry=source[i];var values=c.Array<PdfStructureAttributeObjectInfo>(entry.AttributeObjects.Count,IntPtr.Size);
                for(int j=0;j<values.Length;j++){c.Node();values[j]=Object(entry.AttributeObjects[j]);}
                c.Reserve(128);result[i]=new(entry.ClassName,entry.IsArray,values);
            }
            return Classes=result;
        }
        internal PdfStructureAttributeAttachmentsInfo? Copy(PdfStructureAttributeAttachmentsInfo? source)
        {
            if(source is null)return null;var result=c.Array<PdfStructureAttributeBindingInfo>(source.Entries.Count,IntPtr.Size);
            for(int i=0;i<result.Length;i++){c.Node();var value=source.Entries[i];c.Reserve(80);result[i]=new(Object(value.AttributeObject),value.Revision);}
            c.Reserve(96);return new(source.IsArray,result);
        }
        internal PdfStructureAttributeClassAttachmentsInfo? Copy(PdfStructureAttributeClassAttachmentsInfo? source)
        {
            if(source is null)return null;var result=c.Array<PdfStructureAttributeClassBindingInfo>(source.Entries.Count,IntPtr.Size);
            for(int i=0;i<result.Length;i++){
                c.Node();var value=source.Entries[i];PdfStructureAttributeClassInfo? found=null;
                foreach(var definition in Classes??[]){c.Work(definition.ClassName.Length+value.ClassName.Length+1L);if(definition.ClassName==value.ClassName){found=definition;break;}}
                if(found is null)throw new InvalidOperationException("A retained structure class is unbound.");
                c.Reserve(80);result[i]=new(found,value.Revision);
            }
            c.Reserve(96);return new(source.IsArray,result);
        }
        private PdfStructureAttributeObjectInfo Object(PdfStructureAttributeObjectInfo source)
        {
            c.Node();if(objects.TryGetValue(source,out var prior))return prior;
            int index=objects.Count;c.Reserve(512);PdfStructureAttributeObjectInfo result;
            if(source is PdfStructureLayoutAttributesInfo){
                var values=c.Array<object?>(StructureAttributeResolution.PropertyCount,IntPtr.Size);
                for(int slot=0;slot<values.Length;slot++){c.Node();c.Reserve(64);values[slot]=StructureAttributeResolution.Stored(source,(PdfStructureAttributeProperty)slot);}
                result=StructureAttributeResolution.Layout(values,index);
            }else if(source is PdfStructureListAttributesInfo list)result=new PdfStructureListAttributesInfo(index,list.ListNumberingName,list.RecognizedListNumbering);
            else if(source is PdfStructureTableAttributesInfo table){
                IReadOnlyList<byte>[]? headers=null;
                if(table.Headers is { } sourceHeaders){headers=c.Array<IReadOnlyList<byte>>(sourceHeaders.Count,IntPtr.Size);for(int i=0;i<headers.Length;i++){c.Node();headers[i]=sourceHeaders[i];}}
                result=new PdfStructureTableAttributesInfo(index,table.RowSpan,table.ColSpan,headers,table.Scope,table.Summary);
            }else throw new InvalidOperationException("Unknown retained attribute owner.");
            c.Reserve(160);objects.Add(source,result);return result;
        }
    }

    private sealed record OwnedStructureAttributeViews(PdfStructureAttributeClassInfo[]? Classes,
        PdfStructureAttributeAttachmentsInfo?[] Direct,PdfStructureAttributeClassAttachmentsInfo?[] AttachedClasses,
        StructureAttributeResolvedInfo[] Effective,IReadOnlyList<int?>?[] Headers);

    private OwnedStructureAttributeViews CreateOwnedStructureAttributeViews(StructureImportContext c,
        AuthoredStructureNode[] nodes,Dictionary<AuthoredStructureNode,int> index,PdfStructureAttributeClassInfo[]? classes,
        Func<AuthoredStructureNode,long?>? revision=null)
    {
        c.Reserve(256);var copy=new StructureAttributeSnapshotCopy(c);var classMap=copy.CopyClasses(classes);
        var direct=c.Array<PdfStructureAttributeAttachmentsInfo?>(nodes.Length,IntPtr.Size);
        var attachedClasses=c.Array<PdfStructureAttributeClassAttachmentsInfo?>(nodes.Length,IntPtr.Size);
        var input=c.Array<StructureAttributeNodeInput>(nodes.Length,IntPtr.Size);
        c.Reserve(256);var ids=new SortedDictionary<byte[],int>(new StructureImportByteComparer(c));
        for(int i=0;i<nodes.Length;i++){
            c.Node();var node=nodes[i];direct[i]=copy.Copy(node.Attributes);attachedClasses[i]=copy.Copy(node.AttributeClasses);
            c.Reserve(128);input[i]=new(node.Parent is null?-1:index[node.Parent],node.Depth,node.Metadata.ResolvedRole,
                revision is null?node.Revision:revision(node),direct[i],attachedClasses[i]);
            if(node.Metadata.ElementId is { } id){c.Reserve(128);if(!ids.TryAdd(id,i))throw c.Unsupported("I46-structure-id-collision");}
        }
        var effective=StructureAttributeResolution.Resolve(input,c.Reserve,c.Work,n=>c.Node(n),c.Depth,
            boundary=>c.Unsupported(boundary),name=>new PdfException("ResourceLimitExceeded",c.Operation,featureId:"PDF-080",limitName:name));
        var headers=c.Array<IReadOnlyList<int?>?>(nodes.Length,IntPtr.Size);
        for(int i=0;i<nodes.Length;i++){
            c.Node();if(effective[i].Table.Headers is not { } source)continue;
            bool current=false;foreach(var origin in effective[i].Resolutions[(int)PdfStructureAttributeProperty.Headers].Origins){c.Node();current|=origin.RevisionIsCurrent==true;}
            var targets=c.Array<int?>(source.Count,8);
            for(int h=0;h<targets.Length;h++){
                c.Node();var key=c.Array<byte>(source[h].Count,1);for(int b=0;b<key.Length;b++){c.Work();key[b]=source[h][b];}
                bool found=ids.TryGetValue(key,out int target)&&nodes[target].Metadata.ResolvedRole=="TH";
                if(!found&&current)throw new PdfException("MalformedInput",c.Operation,featureId:"PDF-055");
                targets[h]=found?target:null;
            }
            c.Reserve(64);headers[i]=System.Array.AsReadOnly(targets);
        }
        c.Reserve(128);return new(classMap,direct,attachedClasses,effective,headers);
    }
}
