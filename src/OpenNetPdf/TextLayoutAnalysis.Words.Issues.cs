namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    private static PdfTextLayoutIssue[] MaterializeWordIssues(PdfTextLayoutIssue[] inherited,
        WordIssueSeed[] seeds, Settings settings, LayoutBudget budget)
    {
        var count = inherited.Length;
        for (var i = 0; i < seeds.Length; i++)
        {
            for (var bit = 1; bit <= (int)WordIssueFlags.Indivisible; bit <<= 1)
            {
                budget.Work(2);
                if ((seeds[i].Flags & (WordIssueFlags)bit) != 0) AddIssueCount(ref count, settings, budget);
            }
        }
        if (count == inherited.Length) return inherited;
        // The inherited outer array remains live in FragmentData until final
        // publication. Charge the complete old/new overlap rather than refund it.
        var result = budget.Allocate<PdfTextLayoutIssue>(count, 8);
        var next = 0;
        for (var i = 0; i < inherited.Length; i++) { budget.Work(1); result[next++] = inherited[i]; }
        for (var i = 0; i < seeds.Length; i++)
        {
            for (var bit = 1; bit <= (int)WordIssueFlags.Indivisible; bit <<= 1)
            {
                budget.Work(2); var flag = (WordIssueFlags)bit;
                if ((seeds[i].Flags & flag) == 0) continue;
                var kind = flag switch
                {
                    WordIssueFlags.Mixed => PdfTextLayoutIssueKind.MixedOrientation,
                    WordIssueFlags.Overlap => PdfTextLayoutIssueKind.OverlappingCandidates,
                    WordIssueFlags.Gap => PdfTextLayoutIssueKind.InferredWordBoundary,
                    WordIssueFlags.Cjk => PdfTextLayoutIssueKind.CjkTokenization,
                    WordIssueFlags.Bidi => PdfTextLayoutIssueKind.BidiAmbiguity,
                    WordIssueFlags.Indivisible => PdfTextLayoutIssueKind.IndivisibleMapping,
                    _ => throw InvalidSource()
                };
                var partner = flag == WordIssueFlags.Gap ? seeds[i].GapPartner
                    : flag == WordIssueFlags.Bidi ? seeds[i].BidiPartner : i;
                var indices = budget.Allocate<int>(partner == i ? 1 : 2, 4);
                budget.Work(3);
                if (partner == i) indices[0] = i;
                else { indices[0] = Math.Min(partner, i); indices[1] = Math.Max(partner, i); }
                budget.Storage(96); result[next++] = new(kind, indices);
            }
        }
        if (next != count) throw InvalidSource();
        return result;
    }
}
