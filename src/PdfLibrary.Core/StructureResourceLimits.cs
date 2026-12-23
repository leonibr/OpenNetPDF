namespace PdfLibrary;

internal sealed record StructureResourceLimits(int MaxStructureElements=65536,int MaxStructureNodes=524288,
    int MaxStructureDepth=64,int MaxStructureContentItems=262144,long MaxStructureTextBytes=4194304,
    int MaxStructureParentTreeEntries=262144)
{
    internal static StructureResourceLimits From(PdfOpenOptions o) => new(o.MaxStructureElements,o.MaxStructureNodes,o.MaxStructureDepth,o.MaxStructureContentItems,o.MaxStructureTextBytes,o.MaxStructureParentTreeEntries);
    internal static StructureResourceLimits From(PdfBuildOptions o) => new(o.MaxStructureElements,o.MaxStructureNodes,o.MaxStructureDepth,o.MaxStructureContentItems,o.MaxStructureTextBytes,o.MaxStructureParentTreeEntries);
    internal void Validate()
    {
        if(MaxStructureElements<=0||MaxStructureNodes<=0||MaxStructureDepth<=0||MaxStructureContentItems<=0
            ||MaxStructureTextBytes<=0||MaxStructureParentTreeEntries<=0)throw new ArgumentOutOfRangeException(nameof(StructureResourceLimits));
    }
    internal StructureResourceLimits Min(StructureResourceLimits other)=>new(Math.Min(MaxStructureElements,other.MaxStructureElements),
        Math.Min(MaxStructureNodes,other.MaxStructureNodes),Math.Min(MaxStructureDepth,other.MaxStructureDepth),
        Math.Min(MaxStructureContentItems,other.MaxStructureContentItems),Math.Min(MaxStructureTextBytes,other.MaxStructureTextBytes),
        Math.Min(MaxStructureParentTreeEntries,other.MaxStructureParentTreeEntries));
}
