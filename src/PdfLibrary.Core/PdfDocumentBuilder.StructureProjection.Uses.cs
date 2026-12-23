namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static CopiedPdfObject[] CaptureImportedStructureResourceUses(StructureImportData source,CopiedPdfBatch batch,
        int sourcePage,int occurrence,Dictionary<int,Dictionary<CopiedPdfObject,CopiedPdfObject>>? maps,Action<long> reserve,Action<long> work,string operation)
    {
        int count=0;foreach(var use in source.ResourceUses){work(1);if(use.PageIndex==sourcePage)count=checked(count+1);}
        reserve(ImportArrayStorage(count,IntPtr.Size));work(count);var result=new CopiedPdfObject[count];int at=0;
        foreach(var use in source.ResourceUses)
        {
            work(1);if(use.PageIndex!=sourcePage)continue;CopiedPdfObject? target=null;
            // Original identities precede occurrence clones in the copied batch.
            foreach(var obj in batch.Objects){work(1);if(obj.SourceObject==use.SourceObject&&obj.SourceGeneration==use.SourceGeneration){target=obj;break;}}
            if(target is null)throw StructureProjectionFailure(operation);
            if(occurrence!=0&&maps is not null&&maps.TryGetValue(occurrence,out var map)&&map.TryGetValue(target,out var clone))target=clone;
            result[at++]=target;
        }
        return result;
        static PdfException StructureProjectionFailure(string method)
        {var error=new PdfException("UnsupportedFeature",method,featureId:"PDF-055");error.Data["PdfLibrary.UnsupportedBoundary"]="I46-object-resource-component-cut";return error;}
    }
}
