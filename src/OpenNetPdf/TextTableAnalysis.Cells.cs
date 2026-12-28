namespace OpenNetPdf;

internal static partial class TextTableAnalysis
{
    private sealed partial class State
    {
        internal PdfTableCandidate Materialize(Plan plan)
        {
            int columns = plan.Anchors.Length, count = checked(plan.Rows.Length * columns);
            var counts = budget.Allocate<int>(count, 4);
            var runCounts = budget.Allocate<int>(count, 4);
            var cursors = budget.Allocate<int>(count, 4);
            for (var r = 0; r < plan.Rows.Length; r++)
            {
                budget.Work(1);
                for (var i = 0; i < plan.Rows[r].Runs.Length; i++)
                {
                    budget.Work(6); var run = plan.Rows[r].Runs[i]; var cell = r * columns + run.Column;
                    if (run.Fragments.Length > Array.MaxLength - counts[cell]) throw budget.Limit("MaxAccountedStorageBytes");
                    counts[cell] += run.Fragments.Length; runCounts[cell]++;
                    if (run.Column + 1 < columns && run.Bounds.Right > plan.Anchors[run.Column + 1].X)
                        Issue(PdfTableIssueKind.PossibleSpanningCell, plan, run.Fragments);
                }
            }
            var members = budget.Allocate<int[]>(count, 8);
            for (var i = 0; i < count; i++) { budget.Work(1); members[i] = budget.Allocate<int>(counts[i], 4); }
            for (var r = 0; r < plan.Rows.Length; r++)
            {
                budget.Work(1);
                for (var i = 0; i < plan.Rows[r].Runs.Length; i++)
                {
                    budget.Work(3); var run = plan.Rows[r].Runs[i]; var cell = r * columns + run.Column;
                    for (var j = 0; j < run.Fragments.Length; j++)
                    { budget.Work(2); members[cell][cursors[cell]++] = run.Fragments[j]; }
                }
            }
            var cells = budget.Allocate<PdfTableCell>(count, 8); var extents = new Extents();
            for (var i = 0; i < count; i++)
            {
                budget.Work(4); var fragments = members[i];
                Sort(fragments, (a, b) => { budget.Work(1); return a.CompareTo(b); }, budget);
                for (var f = 0; f < fragments.Length; f++)
                {
                    budget.Work(3); var id = fragments[f];
                    if (Assigned[id]) throw InvalidSource();
                    Assigned[id] = true;
                }
                if (fragments.Length == 0) Issue(PdfTableIssueKind.MissingCell, plan, fragments);
                if (runCounts[i] > 1) Issue(PdfTableIssueKind.IrregularRows, plan, fragments);
                cells[i] = Cell(i / columns, i % columns, fragments);
                if (cells[i].Bounds is not null) extents.Add(cells[i].Bounds!, budget);
            }
            // Deliberately bounded pair traversal, including cells in different
            // rows. MaxWork aborts dense/adversarial layouts without publication.
            for (var i = 0; i < cells.Length; i++)
            {
                budget.Work(1); var first = cells[i].Bounds; if (first is null) continue;
                for (var j = i + 1; j < cells.Length; j++)
                {
                    budget.Work(12); var second = cells[j].Bounds; if (second is null) continue;
                    if (Math.Max(first.Left, second.Left) < Math.Min(first.Right, second.Right)
                        && Math.Max(first.Bottom, second.Bottom) < Math.Min(first.Top, second.Top))
                        Issue(PdfTableIssueKind.OverlappingCells, plan, PairMembers(cells[i].FragmentIndices, cells[j].FragmentIndices));
                }
            }
            var lines = budget.Allocate<int>(plan.Rows.Length, 4);
            for (var i = 0; i < lines.Length; i++) { budget.Work(1); lines[i] = plan.Rows[i].Line; }
            var anchors = budget.Allocate<double>(columns, 8);
            for (var i = 0; i < anchors.Length; i++) { budget.Work(1); anchors[i] = plan.Anchors[i].X; }
            budget.Storage(192); budget.Check();
            return new(plan.Index, plan.Rows.Length, columns, lines, anchors, cells, extents.Box(budget) ?? throw InvalidSource());
        }

        private int[] PairMembers(IReadOnlyList<int> first, IReadOnlyList<int> second)
        {
            var total = (long)first.Count + second.Count;
            if (total > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            var members = budget.Allocate<int>((int)total, 4); int a = 0, b = 0;
            for (var i = 0; i < members.Length; i++)
            {
                budget.Work(4);
                members[i] = b == second.Count || a < first.Count && first[a] < second[b] ? first[a++] : second[b++];
            }
            return members;
        }

        private PdfTableCell Cell(int row, int column, int[] fragments)
        {
            // Per-cell closure/delegate bookkeeping and wrappers; every actual
            // association and character traversal is additionally charged below.
            budget.Storage(384); var extents = new Extents();
            var scratch = budget.Allocate<PdfTextSourceSpan>(fragments.Length, 8);
            var glyphs = new Buffer<int>(budget, 4);
            for (var i = 0; i < fragments.Length; i++)
            {
                budget.Work(8); var fragment = source.Fragments[fragments[i]]; var span = fragment.SourceSpan;
                if (span.Utf16Start < 0 || span.Utf16Length <= 0
                    || (long)span.Utf16Start + span.Utf16Length > source.Source.Text.Length) throw InvalidSource();
                scratch[i] = span; extents.Add(fragment.Bounds ?? throw InvalidSource(), budget);
                for (var j = 0; j < fragment.GlyphIndices.Count; j++)
                {
                    budget.Work(4); var index = fragment.GlyphIndices[j];
                    if ((uint)index >= (uint)source.Source.Glyphs.Count) throw InvalidSource();
                    glyphs.Add(index);
                }
            }
            Sort(scratch, (a, b) =>
            {
                budget.Work(3); var order = a.Utf16Start.CompareTo(b.Utf16Start);
                return order != 0 ? order : b.Utf16Length.CompareTo(a.Utf16Length);
            }, budget);
            var spanCount = 0;
            for (var i = 0; i < scratch.Length; i++)
            {
                budget.Work(8); var span = scratch[i];
                if (spanCount == 0) { scratch[spanCount++] = span; continue; }
                var previous = scratch[spanCount - 1]; var end = previous.Utf16Start + previous.Utf16Length;
                if (span.Utf16Start <= end) scratch[spanCount - 1] = new(previous.Utf16Start,
                    Math.Max(end, span.Utf16Start + span.Utf16Length) - previous.Utf16Start);
                else scratch[spanCount++] = span;
            }
            var spans = budget.Allocate<PdfTextSourceSpan>(spanCount, 8);
            long characterCount = 0;
            for (var i = 0; i < spans.Length; i++)
            { budget.Work(3); spans[i] = scratch[i]; characterCount += spans[i].Utf16Length; }
            var glyphScratch = glyphs.Snapshot();
            Sort(glyphScratch, (a, b) => { budget.Work(1); return a.CompareTo(b); }, budget);
            var glyphCount = 0;
            for (var i = 0; i < glyphScratch.Length; i++)
            {
                budget.Work(3);
                if (glyphCount == 0 || glyphScratch[i] != glyphScratch[glyphCount - 1]) glyphScratch[glyphCount++] = glyphScratch[i];
            }
            var indices = budget.Allocate<int>(glyphCount, 4);
            for (var i = 0; i < indices.Length; i++) { budget.Work(1); indices[i] = glyphScratch[i]; }
            if (characterCount > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            var text = string.Empty;
            if (characterCount != 0)
            {
                budget.Storage(32 + 2 * characterCount);
                text = string.Create((int)characterCount,
                    (Source: source.Source.Text, Spans: spans, Budget: budget), static (destination, state) =>
                {
                    var cursor = 0;
                    for (var i = 0; i < state.Spans.Length; i++)
                    {
                        state.Budget.Work(2); var span = state.Spans[i];
                        for (var offset = 0; offset < span.Utf16Length;)
                        {
                            var length = Math.Min(512, span.Utf16Length - offset); state.Budget.Work(length + 2);
                            state.Source.AsSpan(span.Utf16Start + offset, length).CopyTo(destination.Slice(cursor, length));
                            cursor += length; offset += length;
                        }
                    }
                });
            }
            return new(row, column, text, fragments, spans, indices, extents.Box(budget));
        }
    }
}
