namespace PdfLibrary;

internal sealed partial class PdfSignatureSigningContext
{
    private PdfSignatureInventory? sourceInventory;
    private PdfSignatureInfo[] priorSignatures = [];
    private bool priorVerificationCompleted;
    internal IReadOnlyList<PdfSignatureInfo> PriorSignatures => priorSignatures;

    private void AdmitPriorSignatures(PdfSignatureInventory inventory)
    {
        int capacity = Math.Min(request.PriorSignatures, inventory.Signatures.Count);
        Reserve(128L + 8L * capacity); Work(2L * capacity);
        var current = new List<PdfSignatureInfo>(capacity);
        foreach (var item in inventory.Signatures)
        {
            Work(1); if (item.Coverage == PdfSignatureCoverage.UnsignedPlaceholder) continue;
            RequireApproval(item);
            if (item.RevisionIndex != 0) continue;
            foreach (var existing in current)
                if (SameDefinition(existing.Definition, item.Definition)) throw PriorFailure("AmbiguousPriorSignature");
            if (current.Count == request.PriorSignatures) throw budget.Limit("MaxSigningPriorSignatures");
            current.Add(item);
        }
        foreach (var item in inventory.Signatures)
        {
            Work(1); if (item.Coverage == PdfSignatureCoverage.UnsignedPlaceholder) continue;
            bool found = false;
            foreach (var selected in current) if (SamePrior(selected, item)) { found = true; break; }
            if (!found) throw PriorFailure("PriorFieldRemovedOrRebound");
        }
        foreach (var selected in current)
        {
            // Restoration of an old object after a removal/reset is not an
            // uninterrupted approval-field binding in this selected policy.
            for (int revision = 0; revision <= selected.CoveredRevision!.Value; revision++)
            {
                bool referenced = false;
                foreach (var observed in inventory.Signatures)
                {
                    Work(1);
                    if (observed.RevisionIndex == revision && observed.Coverage != PdfSignatureCoverage.UnsignedPlaceholder
                        && SamePrior(selected, observed)) { referenced = true; break; }
                }
                if (!referenced) throw PriorFailure("PriorFieldRemovedOrRebound");
            }
        }
        Reserve(64L + 8L * current.Count); Work(current.Count); priorSignatures = current.ToArray();
    }

    private void RequireApproval(PdfSignatureInfo item)
    {
        Work(1);
        if (item.Role != "FieldValue" || item.HasReferences || item.TransformMethods.Count != 0)
            throw PriorFailure("PriorModificationPolicy");
        if (item.FieldDefinition is null) throw PriorFailure("AmbiguousPriorSignature");
        if (item.Coverage != PdfSignatureCoverage.WholeRevisionExceptContents || item.CoveredRevision is null
            || item.CoveredRevision != item.Definition.RevisionIndex || !item.ContentsIsDirectHex)
            throw PriorFailure("PriorCoverageUnsupported");
    }

    internal async ValueTask VerifyPriorsAsync(IPdfSignatureIntegrityConsumer verifier)
    {
        Check(); if (sourceInventory is null || parser is null || append is not null) throw new InvalidOperationException();
        if (priorSignatures.Length != 0)
            using (var context = parser.CreateSignatureIntegrityContext(sourceInventory, asynchronous))
            {
                var pending = verifier.InspectAsync(context, budget.Token);
                if (!asynchronous && !pending.IsCompleted) throw new InvalidOperationException("Synchronous prior verification suspended.");
                await pending.ConfigureAwait(false);
            }
        Check(); priorVerificationCompleted = true;
    }
    internal PdfSignatureInventory SourceInventory => sourceInventory ?? throw new InvalidOperationException();

    private void ValidateFinalSignatures(PdfSignatureInventory inventory, PdfSignatureAppendFacts facts, string intendedField)
    {
        Reserve(64L + priorSignatures.Length); Work(2L * priorSignatures.Length);
        var seen = new bool[priorSignatures.Length]; int added = 0;
        try
        {
            foreach (var item in inventory.Signatures)
            {
                Work(1); if (item.Coverage == PdfSignatureCoverage.UnsignedPlaceholder) continue;
                if (item.ContentsTokenOffset == facts.GapStart)
                {
                    added++;
                    if (item.RevisionIndex != 0 || !SameText(item.FieldPath, intendedField) || !item.CurrentWholeCoverage
                        || item.Role != "FieldValue" || item.HasReferences || item.TransformMethods.Count != 0
                        || item.Coverage != PdfSignatureCoverage.WholeRevisionExceptContents
                        || item.ContentsTokenLength != facts.GapEnd - facts.GapStart)
                        throw PriorFailure("FinalCandidateCoverage");
                    continue;
                }
                RequireApproval(item); int selected = -1;
                for (int i = 0; i < priorSignatures.Length; i++)
                    if (SamePrior(priorSignatures[i], item)) { selected = i; break; }
                if (selected < 0) throw PriorFailure("FinalPriorSignatureChanged");
                var original = priorSignatures[selected];
                if (item.CoveredRevision != original.CoveredRevision + 1 || item.CurrentWholeCoverage
                    || item.Definition.RevisionIndex != original.Definition.RevisionIndex + 1
                    || item.FieldDefinition!.RevisionIndex != original.FieldDefinition!.RevisionIndex + 1)
                    throw PriorFailure("FinalPriorSignatureChanged");
                if (item.RevisionIndex == 0)
                {
                    if (seen[selected]) throw PriorFailure("AmbiguousPriorSignature");
                    seen[selected] = true;
                }
            }
            if (added != 1) throw PriorFailure("FinalCandidateCoverage");
            foreach (bool present in seen) { Work(1); if (!present) throw PriorFailure("FinalPriorSignatureChanged"); }
        }
        finally { System.Array.Clear(seen); }
    }

    private bool SamePrior(PdfSignatureInfo left, PdfSignatureInfo right)
    {
        Work(1);
        if (!SameDefinition(left.Definition, right.Definition) || left.FieldDefinition is null || right.FieldDefinition is null
            || !SameDefinition(left.FieldDefinition, right.FieldDefinition) || !SameText(left.FieldPath, right.FieldPath)
            || left.CoveredEnd != right.CoveredEnd || left.ContentsTokenOffset != right.ContentsTokenOffset
            || left.ContentsTokenLength != right.ContentsTokenLength || left.ByteRanges.Count != right.ByteRanges.Count) return false;
        for (int i = 0; i < left.ByteRanges.Count; i++)
        { Work(1); if (left.ByteRanges[i] != right.ByteRanges[i]) return false; }
        return true;
    }
    private bool SameDefinition(PdfSignatureDefinition left, PdfSignatureDefinition right)
    {
        Work(8);
        return left.ObjectNumber == right.ObjectNumber && left.Generation == right.Generation
            && left.PhysicalOffset == right.PhysicalOffset && left.ObjectStreamMember == right.ObjectStreamMember
            && SameText(left.DirectSlot, right.DirectSlot);
    }
    private bool SameText(string? left, string? right)
    {
        Work(1); if (left is null || right is null) return left is null && right is null;
        if (left.Length != right.Length) return false;
        for (int at = 0; at < left.Length;)
        {
            int count = Math.Min(1024, left.Length - at); Work(count);
            if (!left.AsSpan(at, count).SequenceEqual(right.AsSpan(at, count))) return false;
            at += count;
        }
        return true;
    }
    private PdfException PriorFailure(string reason) => PdfSignatureSigningBridge.Failure(Operation, reason);
}
