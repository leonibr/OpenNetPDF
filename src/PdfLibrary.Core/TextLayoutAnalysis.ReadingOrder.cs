namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    private readonly record struct ReadingData(PdfTextBlock[] Blocks, int[] Order, PdfTextLayoutIssue[] Issues);

    private static ReadingData AnalyzeReadingOrder(PdfPageText source, PdfTextLayoutFragment[] fragments,
        PdfTextLine[] lines, PdfTextLayoutIssue[] issues, double[] heights, Settings settings, LayoutBudget budget)
    {
        budget.Storage(320);
        var engine = new ReadingEngine(source, fragments, lines, heights, settings, budget);
        var result = engine.Run(issues);
        engine = null!; budget.Release(320);
        return result;
    }

    private struct ReadingLine
    {
        internal double Left, Right, Bottom, Top, Height, Angle;
        internal int SourceStart, FirstFragment, FirstGlyph, Block;
        internal bool Located, Axis, ColumnsEligible, Fallback, Ambiguous, Ordered;
    }

    private enum ReadingSort { Content, Rows, X, Y, Height }

    private sealed partial class ReadingEngine
    {
        private readonly PdfPageText source;
        private readonly PdfTextLayoutFragment[] fragments;
        private readonly PdfTextLine[] lines;
        private readonly Settings settings;
        private readonly LayoutBudget budget;
        private ReadingLine[] metrics;
        private int[] located, fallback, scratch;
        private PdfTextBlock[] blocks;
        private readonly int[] order;
        private int locatedCount, fallbackCount, blockCount, orderCount;
        private readonly bool rightToLeft;

        internal ReadingEngine(PdfPageText source, PdfTextLayoutFragment[] fragments,
            PdfTextLine[] lines, double[] heights, Settings settings, LayoutBudget budget)
        {
            this.source = source; this.fragments = fragments; this.lines = lines;
            this.settings = settings; this.budget = budget;
            metrics = budget.Allocate<ReadingLine>(lines.Length, System.Runtime.CompilerServices.Unsafe.SizeOf<ReadingLine>());
            located = budget.Allocate<int>(lines.Length, 4);
            fallback = budget.Allocate<int>(lines.Length, 4);
            scratch = budget.Allocate<int>(lines.Length, 4);
            order = budget.Allocate<int>(lines.Length, 4);
            blocks = budget.Allocate<PdfTextBlock>(Math.Min(lines.Length, settings.MaxBlocks), 8);
            rightToLeft = PageRightToLeft();
            MeasureLines(heights);
        }

        internal ReadingData Run(PdfTextLayoutIssue[] inherited)
        {
            ClassifyLines();
            if (settings.ReadingOrderMode == PdfTextReadingOrderMode.Columns) CutColumns();
            else if (locatedCount != 0)
            {
                Sort(located, 0, locatedCount, settings.ReadingOrderMode == PdfTextReadingOrderMode.ContentOrder
                    ? ReadingSort.Content : ReadingSort.Rows);
                AddBlock(located, 0, locatedCount);
            }
            Sort(fallback, 0, fallbackCount, ReadingSort.Content);
            for (int i = 0; i < fallbackCount; i++) { budget.Work(1); AddBlock(fallback, i, 1); }
            if (settings.ReadingOrderMode == PdfTextReadingOrderMode.ContentOrder)
            {
                for (int i = 0; i < lines.Length; i++) { budget.Work(1); scratch[i] = i; }
                Sort(scratch, 0, lines.Length, ReadingSort.Content);
                for (int i = 0; i < lines.Length; i++) EmitOrder(scratch[i]);
            }
            if (orderCount != lines.Length) throw InvalidSource();
            for (int i = 0; i < metrics.Length; i++)
            { budget.Work(2); if (metrics[i].Block < 0 || !metrics[i].Ordered) throw InvalidSource(); }
            var issues = MaterializeIssues(inherited);
            PdfTextBlock[] result;
            if (blocks.Length == blockCount) { result = blocks; blocks = []; }
            else
            {
                result = budget.Allocate<PdfTextBlock>(blockCount, 8);
                for (int i = 0; i < blockCount; i++) { budget.Work(1); result[i] = blocks[i]; }
                int capacity = blocks.Length; blocks = [];
                budget.Release(LayoutBudget.ArrayBytes(capacity, 8));
            }
            metrics = []; located = []; fallback = []; scratch = [];
            budget.Release(LayoutBudget.ArrayBytes(lines.Length, System.Runtime.CompilerServices.Unsafe.SizeOf<ReadingLine>())
                + 3 * LayoutBudget.ArrayBytes(lines.Length, 4));
            budget.Check(); return new(result, order, issues);
        }

        private bool PageRightToLeft()
        {
            if (settings.BaseDirection != PdfParagraphBaseDirection.FirstStrong)
                return settings.BaseDirection == PdfParagraphBaseDirection.RightToLeft;
            for (int at = 0; at < source.Text.Length;)
            {
                int scalar = ReadScalar(source.Text, ref at, budget);
                var bidi = ParagraphUnicode.BidiClass(scalar, budget.Work);
                if (bidi == ParagraphBidiClass.L) return false;
                if (bidi is ParagraphBidiClass.R or ParagraphBidiClass.AL) return true;
            }
            return false;
        }

        private void MeasureLines(double[] heights)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                budget.Work(12); var line = lines[i];
                var metric = new ReadingLine { Block = -1, SourceStart = int.MaxValue,
                    FirstFragment = int.MaxValue, FirstGlyph = int.MaxValue };
                for (int j = 0; j < line.SourceSpans.Count; j++)
                { budget.Work(1); metric.SourceStart = Math.Min(metric.SourceStart, line.SourceSpans[j].Utf16Start); }
                for (int j = 0; j < line.FragmentIndices.Count; j++)
                {
                    budget.Work(2); int fragmentId = line.FragmentIndices[j];
                    metric.FirstFragment = Math.Min(metric.FirstFragment, fragmentId);
                    var fragment = fragments[fragmentId];
                    for (int g = 0; g < fragment.GlyphIndices.Count; g++)
                    { budget.Work(1); metric.FirstGlyph = Math.Min(metric.FirstGlyph, fragment.GlyphIndices[g]); }
                }
                if (line.Bounds is { } box)
                {
                    metric.Left = box.Left; metric.Right = box.Right;
                    metric.Bottom = settings.CoordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace ? -box.Top : box.Bottom;
                    metric.Top = settings.CoordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace ? -box.Bottom : box.Top;
                    metric.Located = Derived(metric.Right - metric.Left) > 0 && Derived(metric.Top - metric.Bottom) > 0;
                }
                if (line.BaselineAngleDegrees is { } angle)
                {
                    budget.Work(2); metric.Angle = angle; metric.Height = heights[i];
                    metric.Axis = metric.Height > 0;
                }
                metrics[i] = metric;
            }
        }

        private void AddBlock(int[] indices, int start, int count)
        {
            if (count <= 0 || blockCount >= settings.MaxBlocks) throw budget.Limit("MaxBlocks");
            var members = budget.Allocate<int>(count, 4);
            PdfPageBox? bounds = null;
            bool hasBounds = false; double left = 0, bottom = 0, right = 0, top = 0;
            for (int i = 0; i < count; i++)
            {
                budget.Work(12); int id = indices[start + i];
                if ((uint)id >= (uint)metrics.Length || metrics[id].Block >= 0) throw InvalidSource();
                members[i] = id; metrics[id].Block = blockCount;
                if (settings.ReadingOrderMode != PdfTextReadingOrderMode.ContentOrder) EmitOrder(id);
                if (lines[id].Bounds is not { } box) continue;
                if (!hasBounds)
                { left = box.Left; bottom = box.Bottom; right = box.Right; top = box.Top; hasBounds = true; }
                else
                {
                    left = Math.Min(left, box.Left); bottom = Math.Min(bottom, box.Bottom);
                    right = Math.Max(right, box.Right); top = Math.Max(top, box.Top);
                }
            }
            if (hasBounds)
            {
                _ = Derived(right - left); _ = Derived(top - bottom);
                budget.Storage(56); bounds = new(left, bottom, right, top);
            }
            budget.Storage(96); blocks[blockCount] = new(blockCount, members, bounds); blockCount++;
        }

        private void EmitOrder(int id)
        {
            budget.Work(3);
            if ((uint)id >= (uint)metrics.Length || metrics[id].Ordered || orderCount >= order.Length) throw InvalidSource();
            metrics[id].Ordered = true; order[orderCount++] = id;
        }
    }
}
