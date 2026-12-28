namespace OpenNetPdf;

internal static partial class TextLayoutAnalysis
{
    private sealed partial class ReadingEngine
    {
        private void ClassifyLines()
        {
            for (int i = 0; i < lines.Length; i++) { budget.Work(1); scratch[i] = i; }
            Sort(scratch, 0, lines.Length, ReadingSort.Content);
            int anchor = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                budget.Work(8); int id = scratch[i]; ref var value = ref metrics[id];
                if (!value.Located) { value.Fallback = value.Ambiguous = true; continue; }
                if (!value.Axis)
                {
                    value.Ambiguous = true;
                    if (settings.ReadingOrderMode == PdfTextReadingOrderMode.Columns) value.Fallback = true;
                    continue;
                }
                if (anchor < 0) anchor = id;
                double difference = Math.Abs(value.Angle - metrics[anchor].Angle);
                difference = Math.Min(difference, 180 - difference);
                if (difference > settings.Angle)
                {
                    value.Ambiguous = true; metrics[anchor].Ambiguous = true;
                    if (settings.ReadingOrderMode == PdfTextReadingOrderMode.Columns) value.Fallback = true;
                }
                value.ColumnsEligible = !value.Fallback;
            }
            DiagnoseOverlaps();
            for (int i = 0; i < lines.Length; i++)
            {
                budget.Work(2);
                if (metrics[i].Fallback) fallback[fallbackCount++] = i;
                else located[locatedCount++] = i;
            }
        }

        private void DiagnoseOverlaps()
        {
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            { budget.Work(1); if (metrics[i].Located) scratch[count++] = i; }
            Sort(scratch, 0, count, ReadingSort.Rows);
            int active = 0;
            // Sweep top to bottom. Only still-overlapping Y intervals remain
            // active; do not allocate a pairwise page adjacency matrix.
            for (int i = 0; i < count; i++)
            {
                int current = scratch[i], retained = 0;
                var value = metrics[current];
                for (int j = 0; j < active; j++)
                {
                    budget.Work(12); int previous = located[j]; var prior = metrics[previous];
                    if (prior.Bottom >= value.Top) continue;
                    located[retained++] = previous;
                    double left = Math.Max(prior.Left, value.Left), right = Math.Min(prior.Right, value.Right);
                    double bottom = Math.Max(prior.Bottom, value.Bottom), top = Math.Min(prior.Top, value.Top);
                    if (right <= left || top <= bottom) continue;
                    metrics[current].Ambiguous = metrics[previous].Ambiguous = true;
                    if (settings.ReadingOrderMode != PdfTextReadingOrderMode.Columns
                        || !metrics[current].ColumnsEligible || !metrics[previous].ColumnsEligible) continue;
                    double width = Derived(right - left), height = Derived(top - bottom);
                    if (StrongCoverage(width, height, value) || StrongCoverage(width, height, prior))
                        metrics[current].Fallback = metrics[previous].Fallback = true;
                }
                active = retained; located[active++] = current;
            }
        }

        private bool StrongCoverage(double width, double height, ReadingLine box)
        {
            budget.Work(8);
            double x = NumericRatio(width, Derived(box.Right - box.Left));
            double y = NumericRatio(height, Derived(box.Top - box.Bottom));
            double coverage = Derived(x * y);
            if (x != 0 && y != 0 && coverage == 0) throw Unsupported();
            return coverage >= 0.5;
        }
    }
}
