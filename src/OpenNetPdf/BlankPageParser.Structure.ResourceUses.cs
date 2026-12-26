namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Called at the existing resolved Do/gs execution transition. Resource
    // admission alone is not evidence that its stream executed on this page.
    private void ObserveSourceStructureResourceUse(Reference target,TextProgram program)
    {
        if(sourceStructure is not { Completed:false } data||!program.StructureExecution||structureWitnessPage is not { } page)return;
        data.Context.Node();data.Context.Add(data.ResourceUses,new(target.Object,target.Generation,page));
    }
}
