namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    private readonly record struct ReadingFrame(int Start, int Count, int Depth);
    private struct ReadingCut
    {
        internal bool Present, Tied;
        internal ReadingSort Axis;
        internal double Start, End, Score;
    }

    private sealed partial class ReadingEngine
    {
        private void CutColumns()
        {
            if (locatedCount == 0) return;
            int capacity = Math.Min(locatedCount, settings.MaxLayoutDepth);
            var stack = budget.Allocate<ReadingFrame>(capacity, 12);
            int pending = 1; stack[0] = new(0, locatedCount, 1);
            while (pending != 0)
            {
                budget.Work(4); var frame = stack[--pending];
                var cut = FindCut(frame.Start, frame.Count);
                if (!cut.Present)
                {
                    Sort(located, frame.Start, frame.Count, ReadingSort.Rows);
                    AddBlock(located, frame.Start, frame.Count); continue;
                }
                if (frame.Depth >= settings.MaxLayoutDepth) throw budget.Limit("MaxLayoutDepth");
                if (cut.Tied)
                    for (int i = frame.Start; i < frame.Start + frame.Count; i++)
                    { budget.Work(1); metrics[located[i]].Ambiguous = true; }
                Sort(located, frame.Start, frame.Count, cut.Axis);
                int lowerCount = 0;
                while (lowerCount < frame.Count)
                {
                    budget.Work(2); var box = metrics[located[frame.Start + lowerCount]];
                    double value = cut.Axis == ReadingSort.X ? box.Left : box.Bottom;
                    if (value >= cut.End) break;
                    lowerCount++;
                }
                if (lowerCount <= 0 || lowerCount >= frame.Count) throw InvalidSource();
                var lower = new ReadingFrame(frame.Start, lowerCount, frame.Depth + 1);
                var upper = new ReadingFrame(frame.Start + lowerCount, frame.Count - lowerCount, frame.Depth + 1);
                if (pending > stack.Length - 2) throw InvalidSource();
                bool lowerFirst = cut.Axis == ReadingSort.X && !rightToLeft;
                // DFS: Y is always top first; X follows the resolved page direction.
                stack[pending++] = lowerFirst ? upper : lower;
                stack[pending++] = lowerFirst ? lower : upper;
            }
            stack = []; budget.Release(LayoutBudget.ArrayBytes(capacity, 12));
        }

        private ReadingCut FindCut(int start, int count)
        {
            if (count < 2) return default;
            for (int i = 0; i < count; i++) { budget.Work(1); scratch[i] = located[start + i]; }
            Sort(scratch, 0, count, ReadingSort.Height);
            double median = metrics[scratch[count / 2]].Height;
            if ((count & 1) == 0)
            {
                double lower = metrics[scratch[count / 2 - 1]].Height;
                budget.Work(3); median = Derived(lower + Derived(median - lower) / 2);
            }
            if (median <= 0) throw InvalidSource();
            var cut = new ReadingCut();
            FindAxisCut(start, count, ReadingSort.X, median, ref cut);
            FindAxisCut(start, count, ReadingSort.Y, median, ref cut);
            return cut;
        }

        private void FindAxisCut(int start, int count, ReadingSort axis, double median, ref ReadingCut best)
        {
            Sort(located, start, count, axis);
            var first = metrics[located[start]];
            double unionEnd = axis == ReadingSort.X ? first.Right : first.Top;
            for (int i = start + 1; i < start + count; i++)
            {
                budget.Work(8); var box = metrics[located[i]];
                double low = axis == ReadingSort.X ? box.Left : box.Bottom;
                double high = axis == ReadingSort.X ? box.Right : box.Top;
                if (low > unionEnd)
                {
                    double score = NumericRatio(Derived(low - unionEnd), median);
                    if (score >= settings.BlockGap) ConsiderCut(axis, unionEnd, low, score, ref best);
                }
                unionEnd = Math.Max(unionEnd, high);
            }
        }

        private void ConsiderCut(ReadingSort axis, double start, double end, double score, ref ReadingCut best)
        {
            budget.Work(8);
            if (!best.Present || score > best.Score)
            { best = new() { Present = true, Axis = axis, Start = start, End = end, Score = score }; return; }
            if (score != best.Score) return;
            best.Tied = true;
            bool preferred = axis == ReadingSort.X && best.Axis != ReadingSort.X
                || axis == best.Axis && start < best.Start;
            if (preferred) { best.Axis = axis; best.Start = start; best.End = end; }
        }
    }
}
