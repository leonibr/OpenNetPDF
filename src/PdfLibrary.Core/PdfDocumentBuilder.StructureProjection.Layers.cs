namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct StructureProjectionLayer(PdfStructureElementInfo Root,int Count);

    // Positions are caller selection ordinals, never source object numbers or
    // ParentTree keys. K order is inherited from the tree, not these ordinals.
    private static StructureProjectionLayer[] StageStructureProjectionLayers(StructureImportContext c,
        PdfStructure source,List<int>?[] positions,bool project=true)
    {
        var result=c.Array<StructureProjectionLayer>(source.RootElements.Count,16);
        for(int rootIndex=0;rootIndex<result.Length;rootIndex++)
        {
            c.Work();var root=source.RootElements[rootIndex];int count=0;bool hasPage=false;
            c.Reserve(64);var pending=new List<PdfStructureElementInfo>();c.Add(pending,root);
            while(pending.Count!=0)
            {
                c.Work();var node=pending[^1];pending.RemoveAt(pending.Count-1);
                if(node.PageIndex is { } stored)Page(stored);
                foreach(var item in node.Children)
                {
                    c.Work();
                    if(item is PdfStructureElementInfo child)c.Add(pending,child);
                    else if(item is PdfStructureMarkedContentInfo marked&&
                        (marked.Scope==PdfStructureStreamScope.Page&&marked.StreamIndex is null||
                         marked.Scope is PdfStructureStreamScope.FormXObject or PdfStructureStreamScope.AnnotationAppearance&&marked.StreamIndex is not null))Page(marked.PageIndex);
                    else if(item is PdfStructureObjectReferenceInfo obj)Page(obj.PageIndex);
                    else throw c.Unsupported("I46-structure-component-cut");
                }
            }
            result[rootIndex]=new(root,hasPage?count:1);
            void Page(int index)
            {
                c.Work();if((uint)index>=(uint)positions.Length)throw new InvalidOperationException("Invalid detached structure page.");
                hasPage=true;count=Math.Max(count,positions[index]?.Count??0);
            }
        }
        ExpandStructureHeaderLayers(c,result,project);return result;
    }

    private static void ExpandStructureHeaderLayers(StructureImportContext c,StructureProjectionLayer[] layers,bool project)
    {
        c.Reserve(192);var nodes=new List<PdfStructureElementInfo>();var owners=new List<int>();
        for(int root=0;root<layers.Length;root++){
            c.Reserve(96);var pending=new List<PdfStructureElementInfo>();c.Add(pending,layers[root].Root);
            while(pending.Count!=0){c.Work();var node=pending[^1];pending.RemoveAt(pending.Count-1);c.Add(nodes,node);c.Add(owners,root);
                foreach(var item in node.Children){c.Work();if(item is PdfStructureElementInfo child)c.Add(pending,child);}}
        }
        var rootByIndex=c.Array<int>(nodes.Count,sizeof(int));var byIndex=c.Array<PdfStructureElementInfo>(nodes.Count,IntPtr.Size);
        for(int i=0;i<nodes.Count;i++){c.Work();int index=nodes[i].Index;if((uint)index>=(uint)nodes.Count||byIndex[index] is not null)throw new InvalidOperationException("Invalid detached attribute index.");byIndex[index]=nodes[i];rootByIndex[index]=owners[i];}
        c.Reserve(192);var edges=new List<(int Source,int Target)>();
        foreach(var node in nodes){
            c.Work();if(node.HeaderElementIndices is not { } headers)continue;
            bool current=false;foreach(var resolution in node.AttributeResolutions){c.Work();if(resolution.Property!=PdfStructureAttributeProperty.Headers)continue;
                foreach(var origin in resolution.Origins){c.Work();current|=origin.RevisionIsCurrent==true;}}
            if(!current)continue;
            foreach(int? target in headers){c.Node();if(target is not { } index||(uint)index>=(uint)rootByIndex.Length)throw new InvalidOperationException("Invalid current header binding.");c.Add(edges,(rootByIndex[node.Index],rootByIndex[index]));}
        }
        // Monotone counts reach their fixed point after at most one maximum
        // propagation per graph distance; every visit is charged and bounded.
        bool changed;
        do{changed=false;foreach(var edge in edges){c.Work();int needed=layers[edge.Source].Count;if(needed<=layers[edge.Target].Count)continue;
            if(!project)throw c.Unsupported("I46-structure-component-cut");layers[edge.Target]=layers[edge.Target] with{Count=needed};changed=true;}}
        while(changed);
    }
}
