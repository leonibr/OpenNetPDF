namespace PdfLibrary;

internal readonly record struct StructureImportPageFacts(int? OriginalParentTreeKey,int? InverseArrayLength)
{
    internal int NextMcid=>InverseArrayLength??0;
}

// A completed immutable semantic snapshot and owned value facts only. No COS
// object, source reader, stream, parser callback or source lifetime is retained.
internal readonly record struct StructureImportObject(long SourceObject,int SourceGeneration,PdfStructureObjectKind Kind);
internal readonly record struct StructureImportStream(long SourceObject,int SourceGeneration,int PageIndex,int InverseArrayLength,
    int? AnnotationIndex=null,PdfStructureAppearanceKind? AppearanceKind=null,byte[]? AppearanceStateName=null);
internal readonly record struct StructureImportResourceUse(long SourceObject,int SourceGeneration,int PageIndex);

internal sealed class StructureImportData
{
    internal readonly PdfStructure Snapshot;
    internal readonly IReadOnlyList<StructureImportPageFacts> Pages;
    internal readonly StructureResourceLimits Limits;
    internal readonly long Storage;
    internal readonly StructureImportObject[] Objects;
    internal readonly StructureImportStream[] Streams;
    internal readonly StructureImportResourceUse[] ResourceUses;
    internal StructureImportData(PdfStructure snapshot,StructureImportPageFacts[] pages,StructureResourceLimits limits,long storage,StructureImportObject[]? objects=null,StructureImportStream[]? streams=null,StructureImportResourceUse[]? resourceUses=null)
    {Snapshot=snapshot;Pages=System.Array.AsReadOnly(pages);Limits=limits;Storage=storage;Objects=objects??[];Streams=streams??[];ResourceUses=resourceUses??[];}
}
