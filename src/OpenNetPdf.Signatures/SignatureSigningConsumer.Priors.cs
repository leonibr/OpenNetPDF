namespace OpenNetPdf;

internal sealed partial class SignatureSigningConsumer
{
    internal PdfPriorApprovalSignatureInfo[] PriorFacts = [];

    private async ValueTask VerifyPriorSignatures(PdfSignatureSigningContext operation, SignatureBudget b)
    {
        if (operation.PriorSignatures.Count == 0) return;
        var verifier = new SignatureIntegrityConsumer(verificationSettings!, b);
        await operation.VerifyPriorsAsync(verifier).ConfigureAwait(false);
        var inventory = operation.SourceInventory;
        for (int i = 0; i < inventory.Signatures.Count; i++)
        {
            b.Work(1);
            if (inventory.Signatures[i].Coverage == PdfSignatureCoverage.UnsignedPlaceholder) continue;
            var result = verifier.Results![i];
            if (result.CmsIntegrity != PdfCmsIntegrityStatus.AllSignersVerified)
            {
                var failure = PdfSignatureSigningBridge.Failure(operation.Operation, "PriorSignatureIntegrity");
                failure.Data["PdfLibrary.PriorSignatureIntegrity"] = result.CmsIntegrity.ToString();
                throw failure;
            }
        }
    }

    private void BuildPriorFacts(PdfSignatureSigningContext operation, PdfSignatureInventory inventory,
        PdfSignatureVerificationInfo[] results, SignatureBudget b)
    {
        int count = operation.PriorSignatures.Count;
        if (count == 0) return;
        b.Reserve(64L + 8L * count); b.Work(count);
        var facts = new PdfPriorApprovalSignatureInfo[count];
        for (int i = 0; i < count; i++)
        {
            var original = operation.PriorSignatures[i]; int finalIndex = -1;
            for (int j = 0; j < inventory.Signatures.Count; j++)
            {
                b.Work(8); var final = inventory.Signatures[j];
                if (final.RevisionIndex == 0 && SamePhysicalDefinition(original.Definition, final.Definition)) { finalIndex = j; break; }
            }
            if (finalIndex < 0) throw PdfSignatureSigningBridge.Failure(operation.Operation, "FinalPriorSignatureChanged");
            var selected = results[finalIndex];
            b.Reserve(320L + 8L * selected.Signers.Count); b.Work(selected.Signers.Count);
            var signers = new PdfCmsSignerIntegrity[selected.Signers.Count];
            for (int j = 0; j < signers.Length; j++) signers[j] = selected.Signers[j];
            facts[i] = new(original, inventory.Signatures[finalIndex], signers);
        }
        PriorFacts = facts;
    }

    private static bool SamePhysicalDefinition(PdfSignatureDefinition left, PdfSignatureDefinition right)
        => left.ObjectNumber == right.ObjectNumber && left.Generation == right.Generation
            && left.PhysicalOffset == right.PhysicalOffset && left.ObjectStreamMember == right.ObjectStreamMember
            && left.DirectSlot == right.DirectSlot;
}
