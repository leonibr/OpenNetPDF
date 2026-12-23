namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    private struct FragmentSeed
    {
        internal int Start, Length, Count, Cursor;
        internal bool Indivisible, Degenerate;
        internal FragmentSeed(int start, int length, bool indivisible)
        {
            Start = start; Length = length; Count = Cursor = 0;
            Indivisible = indivisible; Degenerate = false;
        }
    }

    private readonly record struct FragmentData(PdfTextLayoutFragment[] Fragments, PdfTextLayoutIssue[] Issues);

    private static FragmentData AnalyzeFragments(PdfPageText source, Settings settings,
        Coordinates coordinates, LayoutBudget budget)
    {
        var text = source.Text; var glyphs = source.Glyphs;
        if (text is null || glyphs is null) throw InvalidSource();
        if (text.Length > settings.MaxTextCodeUnits) throw budget.Limit("MaxTextCodeUnits");
        if (glyphs.Count > settings.MaxGlyphs) throw budget.Limit("MaxGlyphs");
        if (text.Length >= Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
        var size = text.Length + 1;
        BuildCuts(source, budget, out var cuts, out var mapping, out var zeroCount);
        var positiveCount = 0;
        for (var i = 1; i < cuts.Length; i++)
        {
            budget.Work(1);
            if (cuts[i]) positiveCount++;
        }
        var total = (long)positiveCount + zeroCount;
        if (total > settings.MaxFragments || total > Array.MaxLength)
            throw budget.Limit("MaxFragments");
        var count = (int)total;
        var zeros = budget.Allocate<int>(zeroCount, 4);
        for (int i = 0, j = 0; i < glyphs.Count; i++)
        {
            budget.Work(2);
            if (glyphs[i].Utf16Length == 0) zeros[j++] = i;
        }
        SortZeroGlyphs(zeros, source, budget);
        var seeds = budget.Allocate<FragmentSeed>(count, 24);
        var glyphFragments = budget.Allocate<int>(glyphs.Count, 4);
        var next = 0; var zero = 0; var start = 0;
        while (start < text.Length)
        {
            var end = start + 1; var indivisible = false;
            while (true)
            {
                budget.Work(3);
                if (cuts[end]) break;
                if (mapping[end] != 0) indivisible = true;
                end++;
            }
            seeds[next] = new(start, end - start, indivisible);
            for (var p = start; p < end; p++) { budget.Work(1); mapping[p] = next; }
            next++;
            // The positive interval at this start precedes its zero-length
            // mappings. Interior zero mappings still precede the next interval.
            while (zero < zeros.Length)
            {
                budget.Work(3);
                var glyphIndex = zeros[zero]; var position = glyphs[glyphIndex].Utf16Start;
                if (position >= end) break;
                seeds[next] = new(position, 0, false); glyphFragments[glyphIndex] = next;
                zero++; next++;
            }
            start = end;
        }
        while (zero < zeros.Length)
        {
            budget.Work(4);
            var glyphIndex = zeros[zero++];
            seeds[next] = new(glyphs[glyphIndex].Utf16Start, 0, false);
            glyphFragments[glyphIndex] = next++;
        }
        if (next != count) throw InvalidSource();
        for (var i = 0; i < glyphs.Count; i++)
        {
            budget.Work(4); var glyph = glyphs[i];
            if (glyph.Utf16Length != 0) glyphFragments[i] = mapping[glyph.Utf16Start];
            seeds[glyphFragments[i]].Count++;
        }
        cuts = null!; mapping = null!; zeros = null!;
        budget.Release(LayoutBudget.ArrayBytes(size, 1) + LayoutBudget.ArrayBytes(size, 4)
            + LayoutBudget.ArrayBytes(zeroCount, 4));

        var indices = budget.Allocate<int[]>(count, 8);
        var quads = budget.Allocate<PdfTextQuad[]>(count, 8);
        for (var i = 0; i < count; i++)
        {
            budget.Work(2);
            indices[i] = budget.Allocate<int>(seeds[i].Count, 4);
            quads[i] = budget.Allocate<PdfTextQuad>(seeds[i].Count, 64);
        }
        // Original occurrence order, never equality/object/quad deduplication.
        for (var i = 0; i < glyphs.Count; i++)
        {
            budget.Work(8); var glyph = glyphs[i]; var fragment = glyphFragments[i];
            var cursor = seeds[fragment].Cursor++;
            indices[fragment][cursor] = i;
            quads[fragment][cursor] = coordinates.Quad(glyph.MetricQuad, budget);
            // Baseline is a point and advance is a vector. Even though neither
            // is published by this stage, reject an unrepresentable transform.
            _ = coordinates.Point(glyph.Baseline, budget);
            _ = coordinates.Vector(glyph.Advance, budget);
        }
        glyphFragments = null!;
        budget.Release(LayoutBudget.ArrayBytes(glyphs.Count, 4));

        var fragments = budget.Allocate<PdfTextLayoutFragment>(count, 8);
        var issueCount = 0;
        for (var i = 0; i < count; i++)
        {
            budget.Work(8); var extents = new Extents();
            if (seeds[i].Cursor != seeds[i].Count) throw InvalidSource();
            for (var j = 0; j < quads[i].Length; j++) extents.Add(quads[i][j], budget);
            seeds[i].Degenerate = extents.Degenerate;
            if (seeds[i].Count == 0) AddIssueCount(ref issueCount, settings, budget);
            if (seeds[i].Indivisible) AddIssueCount(ref issueCount, settings, budget);
            if (seeds[i].Degenerate) AddIssueCount(ref issueCount, settings, budget);
            var box = extents.Box(budget);
            budget.Storage(128);
            fragments[i] = new(i, new(seeds[i].Start, seeds[i].Length), indices[i], quads[i], box);
        }
        // Only these outer scratch arrays are released: each inner array is now
        // retained by exactly one result wrapper and remains fully accounted.
        indices = null!; quads = null!;
        budget.Release(2 * LayoutBudget.ArrayBytes(count, 8));
        var issues = budget.Allocate<PdfTextLayoutIssue>(issueCount, 8);
        var issue = 0;
        for (var i = 0; i < count; i++)
        {
            budget.Work(4);
            if (seeds[i].Count == 0) issues[issue++] = CreateIssue(PdfTextLayoutIssueKind.MissingGeometry, i, budget);
            if (seeds[i].Indivisible) issues[issue++] = CreateIssue(PdfTextLayoutIssueKind.IndivisibleMapping, i, budget);
            if (seeds[i].Degenerate) issues[issue++] = CreateIssue(PdfTextLayoutIssueKind.DegenerateGeometry, i, budget);
        }
        if (issue != issueCount) throw InvalidSource();
        seeds = null!;
        budget.Release(LayoutBudget.ArrayBytes(count, 24));
        budget.Check();
        return new(fragments, issues);
    }

    private static void AddIssueCount(ref int count, Settings settings, LayoutBudget budget)
    {
        budget.Work(1);
        if (count >= settings.MaxIssues || count == Array.MaxLength) throw budget.Limit("MaxIssues");
        count++;
    }

    private static PdfTextLayoutIssue CreateIssue(PdfTextLayoutIssueKind kind, int fragment, LayoutBudget budget)
    {
        var indices = budget.Allocate<int>(1, 4);
        budget.Storage(96); budget.Work(2); indices[0] = fragment;
        return new(kind, indices);
    }

    // Difference coverage removes only strict interiors of glyph mappings.
    // Adjacent mappings stay separate unless a grapheme already joins them.
    // This interval sweep computes transitive closure without pairwise edges.
    private static void BuildCuts(PdfPageText source, LayoutBudget budget,
        out bool[] cuts, out int[] coverage, out int zeroCount)
    {
        var text = source.Text; var size = text.Length + 1;
        var scalars = budget.Allocate<int>(text.Length, 4);
        var starts = budget.Allocate<int>(size, 4);
        var boundaries = budget.Allocate<bool>(size, 1);
        var scalarCount = 0;
        for (var i = 0; i < text.Length; i++)
        {
            budget.Work(5); starts[scalarCount] = i; var value = text[i];
            if (char.IsLowSurrogate(value)) throw InvalidSource();
            if (char.IsHighSurrogate(value))
            {
                budget.Work(3);
                if (i + 1 == text.Length || !char.IsLowSurrogate(text[i + 1])) throw InvalidSource();
                scalars[scalarCount++] = char.ConvertToUtf32(value, text[++i]);
            }
            else scalars[scalarCount++] = value;
        }
        starts[scalarCount] = text.Length;
        ParagraphGrapheme.GetBoundaries(scalars.AsSpan(0, scalarCount),
            boundaries.AsSpan(0, scalarCount + 1), budget.Work, budget.Check);
        cuts = budget.Allocate<bool>(size, 1);
        for (var i = 0; i <= scalarCount; i++) { budget.Work(2); cuts[starts[i]] = boundaries[i]; }
        scalars = null!; starts = null!; boundaries = null!;
        budget.Release(LayoutBudget.ArrayBytes(text.Length, 4)
            + LayoutBudget.ArrayBytes(size, 4) + LayoutBudget.ArrayBytes(size, 1));
        coverage = budget.Allocate<int>(size, 4);
        zeroCount = 0;
        for (var i = 0; i < source.Glyphs.Count; i++)
        {
            budget.Work(12); var glyph = source.Glyphs[i];
            if (glyph.Utf16Start < 0 || glyph.Utf16Length < 0
                || (long)glyph.Utf16Start + glyph.Utf16Length > text.Length)
                throw InvalidSource();
            var end = glyph.Utf16Start + glyph.Utf16Length;
            if (!ScalarBoundary(text, glyph.Utf16Start) || !ScalarBoundary(text, end)) throw InvalidSource();
            ValidateGeometry(glyph, budget);
            if (glyph.Utf16Length == 0) zeroCount++;
            else if (glyph.Utf16Length > 1)
            {
                coverage[glyph.Utf16Start + 1]++;
                coverage[end]--;
            }
        }
        var active = 0;
        for (var i = 0; i < size; i++)
        {
            budget.Work(4); active += coverage[i];
            var removed = active > 0 && cuts[i];
            if (active > 0) cuts[i] = false;
            coverage[i] = removed ? 1 : 0;
        }
    }

    private static bool ScalarBoundary(string text, int position)
        => position == text.Length || !char.IsLowSurrogate(text[position]);

    private static void SortZeroGlyphs(int[] indices, PdfPageText source, LayoutBudget budget)
    {
        for (var i = indices.Length / 2 - 1; i >= 0; i--) SiftZero(indices, i, indices.Length, source, budget);
        for (var end = indices.Length - 1; end > 0; end--)
        {
            budget.Work(3); (indices[0], indices[end]) = (indices[end], indices[0]);
            SiftZero(indices, 0, end, source, budget);
        }
    }

    private static void SiftZero(int[] indices, int root, int length, PdfPageText source, LayoutBudget budget)
    {
        while (root < length / 2)
        {
            budget.Work(4); var child = root * 2 + 1;
            if (child + 1 < length && CompareZero(indices[child], indices[child + 1], source, budget) < 0) child++;
            if (CompareZero(indices[root], indices[child], source, budget) >= 0) return;
            budget.Work(3); (indices[root], indices[child]) = (indices[child], indices[root]);
            root = child;
        }
    }

    private static int CompareZero(int left, int right, PdfPageText source, LayoutBudget budget)
    {
        budget.Work(4);
        var a = source.Glyphs[left].Utf16Start; var b = source.Glyphs[right].Utf16Start;
        return a != b ? a.CompareTo(b) : left.CompareTo(right);
    }
}
