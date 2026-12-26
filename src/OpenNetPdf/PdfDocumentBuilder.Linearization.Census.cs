namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void CompleteLinearizationCensus(LinearizationLayout layout,
        ref PdfOptimizationReport? optimization,ref PdfLossyImageOptimizationReport? lossy)
    {
        if (optimizationPlan is not { } plan) return;
        if (saveLinearizationBaseline is not { } baseline)
            throw new InvalidOperationException("A selected optimization requires its original linearized layout census.");
        long extras=layout.HintPayloadLength;
        foreach(var node in layout.Numbers)
        {
            plan.Work(1);
            if(node.Original>=layout.Capture.OriginalSlots) extras=checked(extras+EncryptionCensusStreamLength(0));
        }
        long before=checked((optimization?.BaselineEncodedStreamBytes??lossy!.BaselineEncodedStreamBytes)+baseline.ExtraEncodedStreamBytes);
        long after=checked((optimization?.OutputEncodedStreamBytes??lossy!.OutputEncodedStreamBytes)+extras);
        plan.Reserve(1024);plan.Work(64);
        if(optimization is not null)
            optimization=new(optimization,baseline.IndirectObjects,checked(layout.Numbers.LongLength+2),before,after);
        if(lossy is not null) lossy=new(lossy,before,after);
        saveLossyReport=lossy;
    }
}
