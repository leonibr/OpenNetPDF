namespace PdfLibrary;

// No source bytes or source-sized copy is retained. Records also serve as exact physical descriptors.
internal sealed class RecoveryInterpretation(PdfRecoveryOptions options)
{
    internal PdfRecoveryOptions Options { get; } = options;
    internal PdfRecoveryRecord[] Records { get; private set; } = [];
    internal long Xref { get; init; } = -1;
    internal long DeclaredXref { get; init; }
    internal long OperandOffset { get; init; }
    internal int OperandLength { get; init; }
    internal bool Frozen { get; private set; }
    internal PdfRecoveryReport? Report { get; private set; }
    internal long Storage => 1024 + 256L * Records.Length + ((64L + 8L * Records.Length + 7) & ~7L);

    internal void Add(PdfRecoveryCase repairCase, long offset, int length, long? number, int? generation,
        long? declared, long? interpreted, ReaderBudget budget)
    {
        if (Frozen)
        {
            foreach (var existing in Records)
            {
                budget.Work(1, offset);
                if (existing.Case == repairCase && existing.SourceOffset == offset && existing.SourceLength == length
                    && existing.ObjectNumber == number && existing.Generation == generation
                    && existing.DeclaredValue == declared && existing.InterpretedValue == interpreted) return;
            }
            throw Failure(budget, PdfRecoveryFailureReason.UnapprovedDamage, offset);
        }
        if (Records.Length >= Options.MaxRepairs) throw budget.Limit("MaxRepairs", offset);
        if (Records.Length >= System.Array.MaxLength) throw budget.Limit("MaxRepairs", offset);
        if (Records.Length >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", offset);
        var size = (64L + 8L * (Records.Length + 1) + 7) & ~7L;
        budget.Storage(256 + size, offset);
        var next = new PdfRecoveryRecord[Records.Length + 1];
        for (var i = 0; i < Records.Length; i++) { budget.Work(1, offset); next[i] = Records[i]; }
        next[^1] = new(repairCase, offset, length, number, generation, declared, interpreted);
        budget.ReleaseStorage((64L + 8L * Records.Length + 7) & ~7L);
        Records = next;
    }

    internal void Freeze(ReaderBudget budget, RecoveryScan scan)
    {
        budget.Storage(512);
        Frozen = true;
        Report = new(Options.Case, Records, scan.Scanned, scan.Candidates);
    }

    internal void RefreshCounts(ReaderBudget budget, RecoveryScan scan)
    {
        budget.Storage(512);
        Report = new(Options.Case, Records, scan.Scanned, scan.Candidates);
        budget.ReleaseStorage(512);
    }

    internal static PdfException Failure(ReaderBudget budget, PdfRecoveryFailureReason reason, long? offset = null)
        => new(reason == PdfRecoveryFailureReason.SignaturePolicy ? "SignatureImpactRequiresPolicy"
            : reason == PdfRecoveryFailureReason.UnsupportedSourceVariant ? "UnsupportedFeature" : "MalformedInput",
            budget.OperationName, featureId: "PDF-005", sourceOffset: offset, recoveryFailureReason: reason);
}

internal sealed class RecoveryScan(PdfRecoveryOptions options)
{
    internal long Scanned;
    internal int Candidates;
    internal void Byte(ReaderBudget budget, long offset)
    {
        if (Scanned >= options.MaxScanBytes) throw budget.Limit("MaxScanBytes", offset);
        Scanned++;
    }
    internal void Candidate(ReaderBudget budget, long offset)
    {
        if (Candidates >= options.MaxCandidates) throw budget.Limit("MaxCandidates", offset);
        Candidates++; budget.Work(1, offset);
    }
}

internal sealed class RecoverySeamException(long offset) : Exception
{
    internal long Offset { get; } = offset;
}
