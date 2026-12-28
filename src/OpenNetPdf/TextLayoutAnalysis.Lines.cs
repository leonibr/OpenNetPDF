namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    private struct LineSeed
    {
        internal int FragmentCount, WordCount, SpanCount, LastEnd, LastWord,
            FragmentCursor, WordCursor, SpanCursor;
    }

    private static PdfTextLine[] MaterializeLines(PdfTextLayoutFragment[] fragments,
        PdfTextWord[] words, int[] wordIds,
        FragmentMetric[] metrics, int[] lineIds, BaselineCandidate[] candidates,
        int count, Settings settings, LayoutBudget budget)
    {
        var seeds = budget.Allocate<LineSeed>(count, 32);
        for (var i = 0; i < count; i++) { budget.Work(1); seeds[i].LastWord = -1; }
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(12); var line = lineIds[i]; var span = fragments[i].SourceSpan;
            ref var seed = ref seeds[line]; seed.FragmentCount++;
            if (seed.SpanCount == 0 || span.Utf16Start > seed.LastEnd) seed.SpanCount++;
            seed.LastEnd = Math.Max(seed.LastEnd, span.Utf16Start + span.Utf16Length);
            var word = wordIds[i];
            if (word >= 0 && word != seed.LastWord)
            {
                if (word >= words.Length) throw InvalidSource();
                seed.WordCount++; seed.LastWord = word;
            }
        }
        var fragmentLists = budget.Allocate<int[]>(count, 8);
        var wordLists = budget.Allocate<int[]>(count, 8);
        var spanLists = budget.Allocate<PdfTextSourceSpan[]>(count, 8);
        for (var i = 0; i < count; i++)
        {
            budget.Work(3); seeds[i].LastWord = -1;
            fragmentLists[i] = budget.Allocate<int>(seeds[i].FragmentCount, 4);
            wordLists[i] = budget.Allocate<int>(seeds[i].WordCount, 4);
            spanLists[i] = budget.Allocate<PdfTextSourceSpan>(seeds[i].SpanCount, 8);
        }
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(12); var line = lineIds[i]; var span = fragments[i].SourceSpan;
            ref var seed = ref seeds[line];
            fragmentLists[line][seed.FragmentCursor++] = i;
            if (seed.SpanCursor == 0) spanLists[line][seed.SpanCursor++] = span;
            else
            {
                var previous = spanLists[line][seed.SpanCursor - 1];
                var end = previous.Utf16Start + previous.Utf16Length;
                if (span.Utf16Start <= end)
                    spanLists[line][seed.SpanCursor - 1] = new(previous.Utf16Start,
                        Math.Max(end, span.Utf16Start + span.Utf16Length) - previous.Utf16Start);
                else spanLists[line][seed.SpanCursor++] = span;
            }
            var word = wordIds[i];
            if (word >= 0 && word != seed.LastWord)
            {
                wordLists[line][seed.WordCursor++] = word; seed.LastWord = word;
            }
        }
        var lines = budget.Allocate<PdfTextLine>(count, 8);
        for (var i = 0; i < count; i++)
        {
            budget.Work(12);
            if (seeds[i].FragmentCursor != seeds[i].FragmentCount
                || seeds[i].WordCursor != seeds[i].WordCount || seeds[i].SpanCursor != seeds[i].SpanCount)
                throw InvalidSource();
            var candidate = candidates[i]; var metric = metrics[candidate.Anchor];
            double? angle = metric.Located && !metric.Mixed ? metric.Angle : null;
            var direction = settings.BaseDirection == PdfParagraphBaseDirection.FirstStrong
                ? candidate.FirstDirection == 2 ? PdfParagraphBaseDirection.RightToLeft : PdfParagraphBaseDirection.LeftToRight
                : settings.BaseDirection;
            var bounds = WordBounds(fragmentLists[i], fragments, budget);
            budget.Storage(176);
            lines[i] = new(i, fragmentLists[i], wordLists[i], spanLists[i], bounds, angle, direction);
        }
        fragmentLists = null!; wordLists = null!; spanLists = null!; seeds = null!;
        budget.Release(3 * LayoutBudget.ArrayBytes(count, 8) + LayoutBudget.ArrayBytes(count, 32));
        return lines;
    }

    private static void ReleaseBaselineScratch(ref FragmentMetric[] metrics, ref int[] lineIds,
        ref BaselineCandidate[] candidates, int capacity, LayoutBudget budget)
    {
        metrics = null!; lineIds = null!; candidates = null!;
        budget.Release(LayoutBudget.ArrayBytes(capacity, 56)
            + LayoutBudget.ArrayBytes(capacity, 4) + LayoutBudget.ArrayBytes(capacity, 16));
    }

    private static PdfTextLayoutIssue[] BindLineIssues(PdfTextLayoutIssue[] issues,
        int[] lineIds, LayoutBudget budget)
    {
        var needsBinding = false;
        for (var i = 0; i < issues.Length; i++)
        {
            budget.Work(2);
            if (IssueLine(issues[i], lineIds, budget) != issues[i].LineIndex) needsBinding = true;
        }
        if (!needsBinding) return issues;
        // Existing diagnostic objects/arrays remain charged during replacement.
        // Share unaffected immutable diagnostics, copy only changed associations.
        var result = budget.Allocate<PdfTextLayoutIssue>(issues.Length, 8);
        for (var i = 0; i < issues.Length; i++)
        {
            budget.Work(4); var issue = issues[i]; var line = IssueLine(issue, lineIds, budget);
            if (line == issue.LineIndex) { result[i] = issue; continue; }
            var indices = budget.Allocate<int>(issue.FragmentIndices.Count, 4);
            for (var j = 0; j < indices.Length; j++) { budget.Work(1); indices[j] = issue.FragmentIndices[j]; }
            budget.Storage(96);
            result[i] = new(issue.Kind, indices, line, issue.BlockIndex);
        }
        return result;
    }

    private static int? IssueLine(PdfTextLayoutIssue issue, int[] lineIds, LayoutBudget budget)
    {
        int? found = null;
        for (var i = 0; i < issue.FragmentIndices.Count; i++)
        {
            budget.Work(3); var index = issue.FragmentIndices[i];
            if ((uint)index >= (uint)lineIds.Length) throw InvalidSource();
            var line = lineIds[index];
            if (found.HasValue && found.Value != line) return null;
            found = line;
        }
        return found;
    }
}
