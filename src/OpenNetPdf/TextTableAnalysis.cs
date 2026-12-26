namespace OpenNetPdf;

internal static partial class TextTableAnalysis
{
    internal static PdfTableAnalysis Analyze(PdfTextLayout source, PdfTableAnalysisOptions? options, CancellationToken token)
    {
        var settings = Snapshot(options); Validate(settings);
        var budget = new Budget(settings, token); budget.Check();
        if (source.Stage is not (PdfTextLayoutStage.Lines or PdfTextLayoutStage.ReadingOrder)) throw Unsupported();
        var state = new State(source, settings, budget);
        var rows = new Buffer<Row>(budget, 8);
        for (var i = 0; i < source.Lines.Count; i++)
        {
            budget.Work(2); var row = state.PrepareRow(i);
            if (row is not null) rows.Add(row);
        }
        var ordered = rows.Snapshot();
        Sort(ordered, (a, b) =>
        {
            budget.Work(6);
            var order = source.CoordinateSpace == PdfTextLayoutCoordinateSpace.DisplaySpace
                ? a.Bounds.Bottom.CompareTo(b.Bounds.Bottom) : b.Bounds.Top.CompareTo(a.Bounds.Top);
            return order != 0 ? order : a.First.CompareTo(b.First);
        }, budget);
        for (var start = 0; start < ordered.Length;)
        {
            var end = start + 1;
            while (end < ordered.Length)
            {
                budget.Work(10);
                var distance = Math.Abs(Number(ordered[end].BaselineY - ordered[end - 1].BaselineY));
                if (Ratio(distance, Math.Max(ordered[end].Height, ordered[end - 1].Height)) > settings.RowGapRatio) break;
                end++;
            }
            state.PreparePlan(ordered, start, end); start = end;
        }
        var plans = state.Plans.Snapshot();
        Sort(plans, (a, b) => { budget.Work(1); return a.First.CompareTo(b.First); }, budget);
        var tables = budget.Allocate<PdfTableCandidate>(plans.Length, 8);
        for (var i = 0; i < plans.Length; i++)
        {
            budget.Work(2); plans[i].Index = i; tables[i] = state.Materialize(plans[i]);
        }
        var issues = budget.Allocate<PdfTableIssue>(state.Issues.Count, 8);
        for (var i = 0; i < issues.Length; i++)
        {
            budget.Work(2); var issue = state.Issues[i]; budget.Storage(88);
            issues[i] = new(issue.Kind, issue.Plan is { Index: >= 0 } plan ? plan.Index : null, issue.Fragments);
        }
        var unassignedCount = 0;
        for (var i = 0; i < state.Assigned.Length; i++) { budget.Work(1); if (!state.Assigned[i]) unassignedCount++; }
        var unassigned = budget.Allocate<int>(unassignedCount, 4);
        for (int i = 0, cursor = 0; i < state.Assigned.Length; i++)
        { budget.Work(1); if (!state.Assigned[i]) unassigned[cursor++] = i; }
        budget.Storage(176); budget.Check(); return new(source, tables, issues, unassigned);
    }

    private static PdfTableAnalysisOptions Snapshot(PdfTableAnalysisOptions? value)
        => new()
        {
            BaselineAngleToleranceDegrees = value?.BaselineAngleToleranceDegrees ?? 5,
            CellGapRatio = value?.CellGapRatio ?? 1,
            ColumnAlignmentRatio = value?.ColumnAlignmentRatio ?? 0.5,
            RowGapRatio = value?.RowGapRatio ?? 3,
            MinRows = value?.MinRows ?? 2, MinColumns = value?.MinColumns ?? 2,
            MaxTables = value?.MaxTables ?? 1_000, MaxRows = value?.MaxRows ?? 10_000,
            MaxColumns = value?.MaxColumns ?? 256, MaxCells = value?.MaxCells ?? 100_000,
            MaxIssues = value?.MaxIssues ?? 10_000, MaxWork = value?.MaxWork ?? 10_000_000,
            MaxAccountedStorageBytes = value?.MaxAccountedStorageBytes ?? 33_554_432,
            Deadline = value?.Deadline ?? TimeSpan.FromSeconds(30)
        };

    private static void Validate(PdfTableAnalysisOptions value)
    {
        if (!double.IsFinite(value.BaselineAngleToleranceDegrees) || value.BaselineAngleToleranceDegrees < 0
            || value.BaselineAngleToleranceDegrees > 45 || !double.IsFinite(value.CellGapRatio) || value.CellGapRatio < 0
            || !double.IsFinite(value.ColumnAlignmentRatio) || value.ColumnAlignmentRatio < 0
            || !double.IsFinite(value.RowGapRatio) || value.RowGapRatio < 0)
            throw new ArgumentException("Table ratios must be finite and nonnegative, and angle tolerance in [0,45].", "options");
        if (value.MaxTables <= 0 || value.MaxRows <= 0 || value.MaxColumns <= 0 || value.MaxCells <= 0
            || value.MaxIssues <= 0 || value.MaxWork <= 0 || value.MaxAccountedStorageBytes <= 0 || value.Deadline <= TimeSpan.Zero
            || value.MinRows < 2 || value.MinColumns < 2 || value.MinRows > value.MaxRows || value.MinColumns > value.MaxColumns)
            throw new ArgumentOutOfRangeException("options", "Table limits must be positive and minimum rows/columns valid within their caps.");
    }

    private sealed class Row
    {
        internal int Line, First;
        internal double Height, BaselineY;
        internal PdfPageBox Bounds = null!;
        internal Run[] Runs = [];
    }
    private sealed class Run
    {
        internal int[] Fragments = [];
        internal PdfPageBox Bounds = null!;
        internal int Column;
    }
    private readonly record struct Anchor(double X, double Height, int Original);
    private sealed class Plan
    {
        internal int First, Index = -1;
        internal Row[] Rows = [];
        internal Anchor[] Anchors = [];
    }
    private readonly record struct IssueSeed(PdfTableIssueKind Kind, Plan? Plan, int[] Fragments);

    private sealed partial class State
    {
        private readonly PdfTextLayout source;
        private readonly PdfTableAnalysisOptions settings;
        private readonly Budget budget;
        private readonly Action<long> work;
        private readonly Action checkpoint;
        private readonly bool[] seen;
        internal readonly bool[] Assigned;
        internal readonly Buffer<Plan> Plans;
        internal readonly Buffer<IssueSeed> Issues;
        private int totalRows, totalCells;
        internal State(PdfTextLayout source, PdfTableAnalysisOptions settings, Budget budget)
        {
            budget.Storage(320); this.source = source; this.settings = settings; this.budget = budget;
            work = budget.Work; checkpoint = budget.Check;
            seen = budget.Allocate<bool>(source.Fragments.Count, 1);
            Assigned = budget.Allocate<bool>(source.Fragments.Count, 1);
            Plans = new(budget, 8); Issues = new(budget, 24);
        }
        private void Issue(PdfTableIssueKind kind, Plan? plan, int[] fragments)
        {
            budget.Work(2);
            if (Issues.Count >= settings.MaxIssues) throw budget.Limit("MaxIssues");
            Issues.Add(new(kind, plan, fragments));
        }
        private void FragmentIssue(PdfTableIssueKind kind, int fragment)
        {
            var values = budget.Allocate<int>(1, 4); values[0] = fragment; Issue(kind, null, values);
        }
        internal Row? PrepareRow(int index)
        {
            budget.Storage(128); var line = source.Lines[index];
            if (line.Index != index) throw InvalidSource();
            var angle = line.BaselineAngleDegrees;
            if (angle.HasValue && !double.IsFinite(angle.Value)) throw InvalidSource();
            var orientation = angle.HasValue && Math.Min(Math.Abs(angle.Value), Math.Abs(180 - angle.Value))
                <= settings.BaselineAngleToleranceDegrees;
            var eligible = new Buffer<int>(budget, 4);
            double height = 0, baseline = 0; bool anchored = false; int first = int.MaxValue;
            for (var i = 0; i < line.FragmentIndices.Count; i++)
            {
                budget.Work(12); var id = line.FragmentIndices[i];
                if ((uint)id >= (uint)source.Fragments.Count || seen[id]) throw InvalidSource();
                seen[id] = true; var fragment = source.Fragments[id]; var box = fragment.Bounds;
                if (fragment.Index != id || fragment.SourceSpan.Utf16Start < 0 || fragment.SourceSpan.Utf16Length < 0
                    || (long)fragment.SourceSpan.Utf16Start + fragment.SourceSpan.Utf16Length > source.Source.Text.Length)
                    throw InvalidSource();
                if (box is not null && (!double.IsFinite(box.Left) || !double.IsFinite(box.Right)
                    || !double.IsFinite(box.Bottom) || !double.IsFinite(box.Top))) throw InvalidSource();
                if (box is null || box.Right <= box.Left || box.Top <= box.Bottom)
                {
                    if (fragment.SourceSpan.Utf16Length != 0) FragmentIssue(PdfTableIssueKind.MissingGeometry, id);
                    continue;
                }
                var metric = TextLayoutAnalysis.MeasureTableFragment(source, fragment, work, checkpoint);
                if (!metric.Trustworthy || metric.Height <= 0)
                {
                    if (fragment.SourceSpan.Utf16Length != 0) FragmentIssue(PdfTableIssueKind.MissingGeometry, id);
                    continue;
                }
                height = Math.Max(height, metric.Height);
                if (fragment.SourceSpan.Utf16Length == 0) continue;
                if (!orientation)
                { FragmentIssue(angle.HasValue ? PdfTableIssueKind.UnsupportedOrientation : PdfTableIssueKind.MissingGeometry, id); continue; }
                if (!anchored || id < first) { baseline = metric.Baseline.Y; first = id; anchored = true; }
                eligible.Add(id);
            }
            if (!anchored || line.Bounds is null || line.Bounds.Right <= line.Bounds.Left || line.Bounds.Top <= line.Bounds.Bottom) return null;
            var ids = eligible.Snapshot();
            Sort(ids, (a, b) =>
            {
                budget.Work(4); var order = source.Fragments[a].Bounds!.Left.CompareTo(source.Fragments[b].Bounds!.Left);
                return order != 0 ? order : a.CompareTo(b);
            }, budget);
            var runs = new Buffer<Run>(budget, 8);
            for (var start = 0; start < ids.Length;)
            {
                var extents = new Extents(); extents.Add(source.Fragments[ids[start]].Bounds!, budget);
                var end = start + 1; var right = source.Fragments[ids[start]].Bounds!.Right;
                while (end < ids.Length)
                {
                    budget.Work(6); var box = source.Fragments[ids[end]].Bounds!;
                    var gap = Number(box.Left - right);
                    if (gap > 0 && Ratio(gap, height) > settings.CellGapRatio) break;
                    extents.Add(box, budget); right = Math.Max(right, box.Right); end++;
                }
                var members = budget.Allocate<int>(end - start, 4);
                for (var i = start; i < end; i++) { budget.Work(1); members[i - start] = ids[i]; }
                budget.Storage(48); runs.Add(new() { Fragments = members, Bounds = extents.Box(budget)! }); start = end;
            }
            budget.Storage(80);
            return new() { Line = index, First = first, Height = height, BaselineY = baseline, Bounds = line.Bounds, Runs = runs.Snapshot() };
        }

        internal void PreparePlan(Row[] ordered, int start, int end)
        {
            int evidence = 0, first = int.MaxValue;
            for (var i = start; i < end; i++)
            { budget.Work(3); if (ordered[i].Runs.Length >= settings.MinColumns) evidence++; first = Math.Min(first, ordered[i].First); }
            if (end - start < settings.MinRows || evidence < settings.MinRows) return;
            var rows = budget.Allocate<Row>(end - start, 8);
            for (var i = start; i < end; i++) { budget.Work(1); rows[i - start] = ordered[i]; }
            budget.Storage(48); var plan = new Plan { First = first, Rows = rows };
            var anchors = new Buffer<Anchor>(budget, 24);
            for (var r = 0; r < rows.Length; r++)
            {
                budget.Work(1); var row = rows[r];
                for (var i = 0; i < row.Runs.Length; i++)
                {
                    budget.Work(4); var run = row.Runs[i]; int chosen = -1, qualifying = 0; double best = 0;
                    for (var a = 0; a < anchors.Count; a++)
                    {
                        budget.Work(10); var anchor = anchors[a];
                        var distance = Ratio(Math.Abs(Number(run.Bounds.Left - anchor.X)), Math.Max(row.Height, anchor.Height));
                        if (distance > settings.ColumnAlignmentRatio) continue;
                        qualifying++;
                        if (chosen < 0 || distance < best) { chosen = a; best = distance; }
                    }
                    if (qualifying > 1) Issue(PdfTableIssueKind.AmbiguousColumn, plan, run.Fragments);
                    if (chosen < 0)
                    {
                        if (anchors.Count >= settings.MaxColumns) throw budget.Limit("MaxColumns");
                        chosen = anchors.Count; anchors.Add(new(run.Bounds.Left, row.Height, chosen));
                    }
                    run.Column = chosen;
                }
            }
            if (anchors.Count < settings.MinColumns)
            {
                var collapsed = new Buffer<int>(budget, 4);
                for (var r = 0; r < rows.Length; r++)
                {
                    budget.Work(1);
                    for (var i = 0; i < rows[r].Runs.Length; i++)
                    {
                        budget.Work(1); var members = rows[r].Runs[i].Fragments;
                        for (var j = 0; j < members.Length; j++) { budget.Work(1); collapsed.Add(members[j]); }
                    }
                }
                var ids = collapsed.Snapshot();
                Sort(ids, (a, b) => { budget.Work(1); return a.CompareTo(b); }, budget);
                Issue(PdfTableIssueKind.IrregularRows, null, ids);
                // The abandoned plan keeps Index=-1. Any already recorded
                // ambiguity remains explicitly unbound; no grid is allocated.
                return;
            }
            if (Plans.Count >= settings.MaxTables) throw budget.Limit("MaxTables");
            if (end - start > settings.MaxRows - totalRows) throw budget.Limit("MaxRows");
            plan.Anchors = anchors.Snapshot();
            Sort(plan.Anchors, (a, b) => { budget.Work(3); var order = a.X.CompareTo(b.X); return order != 0 ? order : a.Original.CompareTo(b.Original); }, budget);
            var remap = budget.Allocate<int>(plan.Anchors.Length, 4);
            for (var i = 0; i < remap.Length; i++) { budget.Work(1); remap[plan.Anchors[i].Original] = i; }
            for (var r = 0; r < rows.Length; r++)
                for (var i = 0; i < rows[r].Runs.Length; i++) { budget.Work(2); rows[r].Runs[i].Column = remap[rows[r].Runs[i].Column]; }
            long cells = (long)rows.Length * plan.Anchors.Length;
            if (cells > settings.MaxCells - totalCells) throw budget.Limit("MaxCells");
            if (cells > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
            totalRows += rows.Length; totalCells += (int)cells; Plans.Add(plan);
        }
    }
}
