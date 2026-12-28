namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    private sealed partial class ReadingEngine
    {
        private void Sort(int[] values, int start, int count, ReadingSort key)
        {
            for (int root = count / 2 - 1; root >= 0; root--) Sift(values, start, root, count, key);
            for (int end = count - 1; end > 0; end--)
            {
                budget.Work(3); (values[start], values[start + end]) = (values[start + end], values[start]);
                Sift(values, start, 0, end, key);
            }
        }

        private void Sift(int[] values, int start, int root, int count, ReadingSort key)
        {
            while (root < count / 2)
            {
                budget.Work(4); int child = root * 2 + 1;
                if (child + 1 < count && Compare(values[start + child], values[start + child + 1], key) < 0) child++;
                if (Compare(values[start + root], values[start + child], key) >= 0) return;
                budget.Work(3);
                (values[start + root], values[start + child]) = (values[start + child], values[start + root]);
                root = child;
            }
        }

        private int Compare(int first, int second, ReadingSort key)
        {
            budget.Work(12); var a = metrics[first]; var b = metrics[second]; int comparison;
            if (key == ReadingSort.Rows)
            {
                comparison = b.Top.CompareTo(a.Top); if (comparison != 0) return comparison;
                comparison = rightToLeft ? b.Right.CompareTo(a.Right) : a.Left.CompareTo(b.Left);
                if (comparison != 0) return comparison;
            }
            else if (key is ReadingSort.X or ReadingSort.Y)
            {
                comparison = key == ReadingSort.X ? a.Left.CompareTo(b.Left) : a.Bottom.CompareTo(b.Bottom);
                if (comparison != 0) return comparison;
                comparison = key == ReadingSort.X ? a.Right.CompareTo(b.Right) : a.Top.CompareTo(b.Top);
                if (comparison != 0) return comparison;
            }
            else if (key == ReadingSort.Height)
            { comparison = a.Height.CompareTo(b.Height); if (comparison != 0) return comparison; }
            comparison = a.SourceStart.CompareTo(b.SourceStart); if (comparison != 0) return comparison;
            comparison = a.FirstFragment.CompareTo(b.FirstFragment); if (comparison != 0) return comparison;
            comparison = a.FirstGlyph.CompareTo(b.FirstGlyph); if (comparison != 0) return comparison;
            return first.CompareTo(second);
        }

        private PdfTextLayoutIssue[] MaterializeIssues(PdfTextLayoutIssue[] inherited)
        {
            int total = inherited.Length;
            for (int i = 0; i < metrics.Length; i++)
            { budget.Work(1); if (metrics[i].Ambiguous) AddIssueCount(ref total, settings, budget); }
            var fragmentBlocks = budget.Allocate<int>(fragments.Length, 4);
            for (int i = 0; i < fragmentBlocks.Length; i++) { budget.Work(1); fragmentBlocks[i] = -1; }
            for (int i = 0; i < lines.Length; i++)
            for (int j = 0; j < lines[i].FragmentIndices.Count; j++)
            {
                budget.Work(3); int fragment = lines[i].FragmentIndices[j];
                if ((uint)fragment >= (uint)fragmentBlocks.Length || fragmentBlocks[fragment] >= 0) throw InvalidSource();
                fragmentBlocks[fragment] = metrics[i].Block;
            }
            var result = budget.Allocate<PdfTextLayoutIssue>(total, 8);
            for (int i = 0; i < inherited.Length; i++)
            {
                budget.Work(3); var issue = inherited[i]; int? block = IssueBlock(issue, fragmentBlocks);
                if (block == issue.BlockIndex) { result[i] = issue; continue; }
                var indices = budget.Allocate<int>(issue.FragmentIndices.Count, 4);
                for (int j = 0; j < indices.Length; j++) { budget.Work(1); indices[j] = issue.FragmentIndices[j]; }
                budget.Storage(96); result[i] = new(issue.Kind, indices, issue.LineIndex, block);
            }
            int next = inherited.Length;
            for (int i = 0; i < metrics.Length; i++)
            {
                budget.Work(1); if (!metrics[i].Ambiguous) continue;
                var indices = budget.Allocate<int>(lines[i].FragmentIndices.Count, 4);
                for (int j = 0; j < indices.Length; j++) { budget.Work(1); indices[j] = lines[i].FragmentIndices[j]; }
                budget.Storage(96); result[next++] = new(PdfTextLayoutIssueKind.ReadingOrderAmbiguity, indices, i, metrics[i].Block);
            }
            if (next != total) throw InvalidSource();
            fragmentBlocks = []; budget.Release(LayoutBudget.ArrayBytes(fragments.Length, 4));
            return result;
        }

        private int? IssueBlock(PdfTextLayoutIssue issue, int[] fragmentBlocks)
        {
            int? block = null;
            for (int i = 0; i < issue.FragmentIndices.Count; i++)
            {
                budget.Work(3); int index = issue.FragmentIndices[i];
                if ((uint)index >= (uint)fragmentBlocks.Length || fragmentBlocks[index] < 0) throw InvalidSource();
                int found = fragmentBlocks[index]; if (block.HasValue && block.Value != found) return null;
                block = found;
            }
            return block;
        }
    }
}
