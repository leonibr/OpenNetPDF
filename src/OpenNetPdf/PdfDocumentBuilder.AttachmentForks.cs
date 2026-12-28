namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct NativeAttachmentFork(AttachmentDefinition Attachment, CopiedPdfValue Value);
    private sealed class NativeAttachmentForkPlan
    {
        internal CopiedAttachmentImport Batch = null!;
        internal NativeAttachmentFork[] Bindings = [];
        internal long TemporaryStorage;
    }

    private NativeAttachmentForkPlan? StageNativeAttachmentForks(PatternOperation op)
    {
        int count = 0;
        for (var item = attachments; item is not null; item = item.Next) { op.Charge(1); if (item.Native is not null) count++; }
        if (count == 0) return null;
        long temporary = 128 + ImportArrayStorage(count, 16);
        long batchStorage = 128 + ImportArrayStorage(count, IntPtr.Size);
        op.Reserve(temporary + batchStorage + 4096); // bounded direct-clone stack
        NativeAttachmentForkPlan? plan = null;
        try
        {
            plan = new() { Batch = new() { Nodes = new CopiedAttachmentNode[count], Storage = batchStorage },
                Bindings = new NativeAttachmentFork[count], TemporaryStorage = temporary };
            int index = 0;
            for (var item = attachments; item is not null; item = item.Next)
            {
                op.Charge(1); if (item.Native is null) continue;
                long storage = 320; op.Reserve(storage);
                var value = CloneAttachmentValue(NativeAttachmentRoot(item.Native, op.Charge), op, ref storage, omittedKey: "CI");
                var target = new CopiedPdfObject(index, CopiedPdfStreamKind.None) { Value = value };
                var reference = new CopiedPdfValue(CopiedPdfKind.Reference, target: target);
                plan.Batch.Nodes[index] = new() { Object = target, Storage = storage };
                plan.Batch.Storage += storage;
                plan.Bindings[index++] = new(item, reference);
            }
            op.Release(4096); return plan;
        }
        catch { if (plan is not null) { plan.Bindings = []; plan.Batch.Clear(); plan.Batch = null!; } throw; }
    }

    private void CommitNativeAttachmentForks(NativeAttachmentForkPlan? plan)
    {
        if (plan is null) return;
        foreach (var binding in plan.Bindings) binding.Attachment.Native = binding.Value;
        plan.Batch.Next = attachmentImports; attachmentImports = plan.Batch;
    }

    private static void ClearNativeAttachmentForks(NativeAttachmentForkPlan? plan, PatternOperation op)
    {
        if (plan is null) return;
        plan.Bindings = []; plan.Batch = null!;
        long bytes = plan.TemporaryStorage; plan.TemporaryStorage = 0; op.Release(bytes);
    }
}
