namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private (OutputIntentDefinition? First, OutputIntentDefinition? Last, long Storage) StageOutputIntents(
        CopiedPdfBatch batch, Action<long> reserve, Action<long> releaseRetention, Action<long> charge, string operation)
    {
        if (batch.OutputIntents.Length == 0) return default;
        if (outputIntents is not null)
        {
            if (!SameOutputIntentList(batch.OutputIntents, charge))
                throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-016");
            DropComparedOutputIntentProjection(batch, releaseRetention, charge);
            return default;
        }
        RequireCapacity(options.MaxOutputIntents, batch.OutputIntents.Length, "MaxOutputIntents", operation);
        RequireCapacity(options.MaxOutputIntentTextBytes, batch.OutputIntentTextBytes, "MaxOutputIntentTextBytes", operation);
        RequireCapacity(options.MaxOutputIntentTextBytes, batch.OutputIntentDecodedTextBytes, "MaxOutputIntentTextBytes", operation);
        OutputIntentDefinition? first = null, last = null; long storage = 0;
        foreach (var item in batch.OutputIntents)
        {
            charge(1); reserve(256); storage += 256;
            var node = new OutputIntentDefinition { Subtype = item.Subtype, Identifier = item.Identifier,
                Condition = item.Condition, Registry = item.Registry, Info = item.Info, Native = item.Native,
                CopiedProjection = item, CopiedBatch = batch, OwnedStorage = 256 };
            if (last is null) first = node; else last.Next = node; last = node;
        }
        return (first, last, storage);
    }

    private static void DropComparedOutputIntentProjection(CopiedPdfBatch batch, Action<long> release, Action<long> charge)
    {
        long storage = ImportArrayStorage(batch.OutputIntents.Length, IntPtr.Size);
        foreach (var item in batch.OutputIntents)
        {
            charge(1); storage = checked(storage + item.OwnedStorage);
            item.Identifier = null!; item.Condition = item.Registry = item.Info = null;
            item.ProfileBytes = []; item.Profile = null; item.Native = null!; item.OwnedStorage = 0;
        }
        batch.OutputIntents = []; batch.OutputIntentTextBytes = batch.OutputIntentDecodedTextBytes = batch.OutputIntentSnapshotBytes = 0;
        release(storage);
    }

    private void ReleaseOutputIntents()
    {
        for (var node = outputIntents; node is not null;)
        { var next = node.Next; DropOutputIntentCandidate(node); node = next; }
        outputIntents = lastOutputIntent = null; outputIntentCount = 0;
        outputIntentTextBytes = outputIntentDecodedTextBytes = 0;
    }
}
