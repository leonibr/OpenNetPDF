namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class StructureImportCloneFrame(PdfStructureElementInfo source,AuthoredStructureNode target)
    {
        internal readonly PdfStructureElementInfo Source=source;
        internal readonly AuthoredStructureNode Target=target;
        internal int Next;
    }
    private static void StructureImportComponent(StructureImportContext c,StructureImportPlan plan,AuthoredStructureState state,
        PdfStructureElementInfo root,List<int>?[] positions,Page[] stagedPages,int occurrence,SortedSet<byte[]> ids,Func<PdfStructureObjectReferenceInfo,int,object>? resolveObject,
        Func<PdfStructureMarkedContentInfo,int,object>? resolveStream,StructureImportStream[] streams)
        =>StructureProjectImportComponent(c,plan,state,root,positions,stagedPages,occurrence,ids,resolveObject,resolveStream,streams,project:false);
}
