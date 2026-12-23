namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int structureImageObjectBase;
    private int StructureTargetObjectNumber(object target,Action<long> work)
    {
        if(target is CopiedPdfObject native)return native.SaveObject;
        if(target is GroupRecording group)return group.Object;
        if(target is PdfImage image)
        {
            int number=structureImageObjectBase;
            for(var use=usedImages;use is not null;use=use.Next)
            {work(1);if(use.Id<=0)continue;if(ReferenceEquals(use.Image,image))return number;number=checked(number+use.Image.ObjectCount);}
        }
        for(var page=navigationLinks;page is not null;page=page.Next)
        foreach(var link in page.Links){work(1);if(ReferenceEquals(link.StructureIdentity??link,target))return link.Object;}
        return 0;
    }
    private int AppendStructureObjectParent(Span<char> buffer,int length,object target)
    {
        if(savedStructurePlan?.StreamKeys is { } streams && streams.TryGetValue(target,out int stream))
        {length=Append(buffer,length," /StructParents ");return AppendNumber(buffer,length,savedStructurePlan.Pages[stream].Key);}
        if(savedStructurePlan?.ObjectKeys is not { } keys||!keys.TryGetValue(target,out int index))return length;
        length=Append(buffer,length," /StructParent ");return AppendNumber(buffer,length,savedStructurePlan.Objects[index].Key);
    }
    private CopiedPdfValue StructureObjectOutput(CopiedPdfObject obj)
    {
        if(savedStructurePlan?.StreamKeys is { } streams && streams.TryGetValue(obj,out int stream))
            return savedStructurePlan.Pages[stream].Output??throw new InvalidOperationException("A stream save binding has no dictionary.");
        if(savedStructurePlan?.ObjectKeys is { } keys && keys.TryGetValue(obj,out int index))
            return savedStructurePlan.Objects[index].Output??throw new InvalidOperationException("A whole-object save binding has no dictionary.");
        return obj.FormOutputValue??obj.Value;
    }
}
