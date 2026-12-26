namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfStructureAttributeClassInfo[]? StageStructureAttributeClassMerge(StructureImportContext c,
        IReadOnlyList<PdfStructureAttributeClassInfo>? incoming,PdfStructureAttributeClassInfo[]? existing)
    {
        if(incoming is null)return existing;
        c.Reserve(192);var merged=new SortedDictionary<string,PdfStructureAttributeClassInfo>(new StructureImportStringComparer(c));
        foreach(var definition in existing??[]){c.Node();c.Reserve(128);merged.Add(definition.ClassName,definition);}
        foreach(var definition in incoming){
            c.Node();
            if(merged.TryGetValue(definition.ClassName,out var prior)){
                if(!SameStructureAttributeClass(prior,definition,c.Reserve,c.Work))throw c.Unsupported("I46-structure-class-map-merge");
                continue;
            }
            StructureImportText(c,definition.ClassName);c.Node(definition.AttributeObjects.Count+1);c.Reserve(128L+8L*definition.AttributeObjects.Count);
            foreach(var attribute in definition.AttributeObjects)RetainStructureAttributeObject(c,attribute);
            c.Reserve(128);merged.Add(definition.ClassName,definition);
        }
        var result=c.Array<PdfStructureAttributeClassInfo>(merged.Count,IntPtr.Size);int at=0;
        foreach(var definition in merged.Values){c.Work();result[at++]=definition;}return result;
    }
    private static void RetainStructureAttributeAttachments(StructureImportContext c,PdfStructureAttributeAttachmentsInfo? direct,
        PdfStructureAttributeClassAttachmentsInfo? classes,long? revision)
    {
        if(revision is not null){c.Node();c.Reserve(16);}
        if(direct is not null){
            c.Node(direct.Entries.Count+1);c.Reserve(128L+8L*direct.Entries.Count);
            foreach(var entry in direct.Entries){c.Work();c.Reserve(80);if(entry.Revision is not null)c.Node();RetainStructureAttributeObject(c,entry.AttributeObject);}
        }
        if(classes is not null){
            c.Node(classes.Entries.Count+1);c.Reserve(128L+8L*classes.Entries.Count);
            foreach(var entry in classes.Entries){c.Work();c.Reserve(80);if(entry.Revision is not null)c.Node();StructureImportText(c,entry.ClassName);}
        }
    }
    private static PdfStructureAttributeClassAttachmentsInfo? RebindStructureAttributeClasses(StructureImportContext c,
        PdfStructureAttributeClassAttachmentsInfo? source,PdfStructureAttributeClassInfo[]? definitions)
    {
        if(source is null)return null;var entries=c.Array<PdfStructureAttributeClassBindingInfo>(source.Entries.Count,IntPtr.Size);
        for(int i=0;i<entries.Length;i++){
            c.Node();var binding=source.Entries[i];PdfStructureAttributeClassInfo? found=null;
            foreach(var definition in definitions??[]){c.Work(1L+definition.ClassName.Length+binding.ClassName.Length);if(definition.ClassName==binding.ClassName){found=definition;break;}}
            if(found is null)throw new InvalidOperationException("An imported attribute class is unbound.");
            c.Reserve(80);entries[i]=new(found,binding.Revision);
        }
        c.Reserve(96);return new(source.IsArray,entries);
    }

    private void ValidateStructureAttributeImportCandidate(StructureImportContext c,AuthoredStructureState state,StructureImportPlan plan)
    {
        if(c.Elements>System.Array.MaxLength)throw new PdfException("ResourceLimitExceeded",c.Operation,featureId:"PDF-080",limitName:"MaxAccountedStorageBytes");
        var nodes=c.Array<AuthoredStructureNode>((int)c.Elements,IntPtr.Size);int at=0;
        c.Reserve(256L+64L*nodes.Length);var index=new Dictionary<AuthoredStructureNode,int>(nodes.Length,ReferenceEqualityComparer.Instance);
        for(var node=state.FirstElement;node is not null;node=node.NextElement){c.Work();if(at>=nodes.Length||!index.TryAdd(node,at))throw new InvalidOperationException("Invalid candidate attribute order.");nodes[at++]=node;}
        for(var node=plan.FirstElement;node is not null;node=node.NextElement){c.Work();if(at>=nodes.Length||!index.TryAdd(node,at))throw new InvalidOperationException("Invalid candidate attribute order.");nodes[at++]=node;}
        if(at!=nodes.Length)throw new InvalidOperationException("Invalid candidate attribute count.");
        long durableNodes=c.Nodes;
        _=CreateOwnedStructureAttributeViews(c,nodes,index,plan.ClassMap);
        // Frozen preflight views are operation scratch, not new live graph
        // entries. Storage overlap/work remain funded until outer cleanup.
        c.Nodes=durableNodes;
    }
    private static void RetainStructureAttributeObject(StructureImportContext c,PdfStructureAttributeObjectInfo attribute)
    {
        c.Node();
        if(c.RetainedAttributes is null){c.Reserve(256);c.RetainedAttributes=new(ReferenceEqualityComparer.Instance);}
        if(c.RetainedAttributes.Contains(attribute))return;c.Reserve(640);c.RetainedAttributes.Add(attribute);
        c.Node();c.Text(attribute.Owner switch{PdfStructureAttributeOwner.Layout=>6,PdfStructureAttributeOwner.List=>4,_=>5});
        Span<char> key=stackalloc char[32];
        for(int slot=0;slot<StructureAttributeResolution.PropertyCount;slot++){
            c.Work();var property=(PdfStructureAttributeProperty)slot;if(StructureAttributeResolution.Owner(property)!=attribute.Owner)continue;
            c.Reserve(64);object? value=StructureAttributeResolution.Stored(attribute,property);if(value is null)continue;
            c.Node(2);if(!Enum.TryFormat(property,key,out int length))throw new InvalidOperationException("Invalid retained attribute key.");c.Text(length);Value(value);
        }
        void Value(object value){
            c.Work();switch(value){
                case string text:StructureImportText(c,text);break;
                case PdfStructureAttributeRgb:c.Node(3);break;
                case PdfStructureAttributeRectangle:c.Node(4);break;
                case PdfStructureAttributeEdges<double> edges:Edges(edges,16);break;
                case PdfStructureAttributeEdges<PdfStructureAttributeRgb> edges:Edges(edges,32);break;
                case PdfStructureAttributeEdges<PdfStructureAttributeBorderStyle> edges:Edges(edges,8);break;
                case PdfStructureAttributeNumericSequence sequence:
                    c.Reserve(96);if(sequence.Values is { } numbers){c.Node(numbers.Count);c.Reserve(96L+8L*numbers.Count);c.Work(numbers.Count);}break;
                case PdfStructureAttributeDimension or PdfStructureAttributeLineHeight or PdfStructureAttributeOrientation:c.Reserve(80);break;
                case IReadOnlyList<IReadOnlyList<byte>> headers:
                    c.Node(headers.Count);c.Reserve(128L+8L*headers.Count);
                    foreach(var bytes in headers){c.Node();c.Text(bytes.Count);c.Reserve(128L+bytes.Count);c.Work(bytes.Count);}break;
            }
        }
        void Edges<T>(PdfStructureAttributeEdges<T> edges,int size)where T:struct{
            c.Reserve(128);if(edges.Edges is not { } values)return;c.Node(values.Count);c.Reserve(96L+(long)size*values.Count);
            foreach(var value in values){c.Work();if(value is PdfStructureAttributeRgb)c.Node(3);}
        }
    }
}
