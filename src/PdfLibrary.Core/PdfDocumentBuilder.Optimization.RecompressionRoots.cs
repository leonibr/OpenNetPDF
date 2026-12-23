namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void RefreshOptimizationRecompressedClosure(OptimizationPlan plan)
    {
        if(plan.Recompressed==0&&plan.LossyCopiedImages.Count==0)return;
        // Replacing Length/Filter/DecodeParms can retire their indirect helper
        // objects too. Preserve already allocated numbers and mark these slots
        // free; later stream/Form/group numbers must not shift after preparation.
        plan.Reserve(256);var numbers=new Dictionary<CopiedPdfObject,int>(ReferenceEqualityComparer.Instance);
        int baseline=savedCopiedObjects;
        try
        {
            for(var batch=copiedBatches;batch is not null;batch=batch.Next)
            foreach(var obj in batch.Objects)
            {plan.Work(1);if(!obj.SaveReachable)continue;plan.Reserve(128);numbers.Add(obj,obj.SaveObject);}
            PreparePatternSaveInventory(plan.Work,plan.Operation);
            int omitted=checked(baseline-savedCopiedObjects);if(omitted<0)throw new InvalidOperationException("Recompression enlarged an admitted resource closure.");
            foreach(var pair in numbers)
            {
                plan.Work(1);if(pair.Key.SaveReachable)pair.Key.SaveObject=pair.Value;
                else if(pair.Key.ContentEditImage is null&&pair.Key.FormFont is null)
                {if(pair.Value<=0||pair.Value>=plan.Aliases.Length)throw new InvalidOperationException("A retired stream helper lacks a numbered slot.");plan.Aliases[pair.Value]=-1;}
            }
            plan.Unreachable=checked(plan.Unreachable+omitted);plan.NumberedUnreachable=checked(plan.NumberedUnreachable+omitted);
            savedCopiedObjects=baseline;
            PrepayProjectionLookups(plan);
        }
        finally{numbers.Clear();}
    }
}
