namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // retain must fund/adopt the destination floor while the source acquisition
    // is still alive. The caller disposes source data afterwards; that disposal
    // never invalidates the detached snapshot or these copied value facts.
    private StructureImportData CaptureSourceStructureImport(SourceStructureData data,Action<long> retain)
    {
        if(!data.Completed||data.Snapshot is not { } snapshot)throw new InvalidOperationException("Structure acquisition is not complete.");
        var c=data.Context;var original=CaptureSourceStructurePageFacts(data);
        var pages=c.Array<StructureImportPageFacts>(original.Length,32);
        for(int i=0;i<pages.Length;i++)
        {c.Node();pages[i]=new(original[i].OriginalParentTreeKey,original[i].InverseArrayLength);}
        var objects=c.Array<StructureImportObject>(data.Objects.Count,24);
        for(int i=0;i<objects.Length;i++){c.Node();var target=data.Objects[i];objects[i]=new(target.Reference.Object,target.Reference.Generation,target.Kind);}
        var streams=c.Array<StructureImportStream>(data.Streams.Count,64);
        for(int i=0;i<streams.Length;i++)
        {
            c.Node();var stream=data.Streams[i];if(stream.Domain.ParentArrayLength is not { } length)throw StructureMalformed(c.Origin);
            var appearance=stream.Appearance;
            streams[i]=new(stream.Domain.Reference.Object,stream.Domain.Reference.Generation,stream.Page,length,
                appearance?.Annotation,appearance?.Kind,appearance?.State is { } state?StructureBytes(c,state):null);
        }
        var uses=c.Array<StructureImportResourceUse>(data.ResourceUses.Count,24);
        for(int i=0;i<uses.Length;i++){c.Work();uses[i]=data.ResourceUses[i];}
        c.Reserve(192);var result=new StructureImportData(snapshot,pages,c.Limits,c.Storage,objects,streams,uses);
        budget.Check(c.Origin);retain(result.Storage);return result;
    }
}
