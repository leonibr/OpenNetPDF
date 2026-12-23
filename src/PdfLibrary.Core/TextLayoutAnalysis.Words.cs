namespace PdfLibrary;

internal static partial class TextLayoutAnalysis
{
    private enum WordClass : byte { Empty, Delimiter, Format, Lexical, Token, Cjk }
    private readonly record struct WordData(PdfTextWord[] Words, PdfTextLine[] Lines,
        PdfTextLayoutIssue[] Issues, double[] LineHeights);

    private struct WordSeed
    {
        internal int FragmentCount, GlyphCount, TextLength, SpanCount, LastEnd,
            FragmentCursor, GlyphCursor, SpanCursor;
    }

    private static WordData AnalyzeWords(PdfPageText source, PdfTextLayoutFragment[] fragments,
        PdfTextLayoutIssue[] inheritedIssues, Settings settings, Coordinates coordinates, LayoutBudget budget)
    {
        var issueSeeds = budget.Allocate<WordIssueSeed>(fragments.Length, 12);
        for (var i = 0; i < inheritedIssues.Length; i++)
        {
            budget.Work(2);
            if (inheritedIssues[i].Kind != PdfTextLayoutIssueKind.IndivisibleMapping) continue;
            for (var j = 0; j < inheritedIssues[i].FragmentIndices.Count; j++)
            {
                budget.Work(1);
                issueSeeds[inheritedIssues[i].FragmentIndices[j]].Flags |= WordIssueFlags.ExistingIndivisible;
            }
        }
        var classes = budget.Allocate<WordClass>(fragments.Length, 1);
        var assignments = budget.Allocate<int>(fragments.Length, 4);
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(2); assignments[i] = -1;
            classes[i] = ClassifyWord(source.Text, fragments[i].SourceSpan, budget, out var mixedDelimiter);
            if (classes[i] == WordClass.Cjk) issueSeeds[i].Flags |= WordIssueFlags.Cjk;
            if (mixedDelimiter && (issueSeeds[i].Flags & WordIssueFlags.ExistingIndivisible) == 0)
                issueSeeds[i].Flags |= WordIssueFlags.Indivisible;
        }
        BuildBaselineCandidates(source, fragments, settings, coordinates, budget, issueSeeds,
            out var metrics, out var lineIds, out var candidates, out var candidateCount);
        var wordCount = AssignWords(fragments, classes, metrics, lineIds, assignments,
            issueSeeds, settings, budget);
        classes = null!; budget.Release(LayoutBudget.ArrayBytes(fragments.Length, 1));
        if (settings.Stage == PdfTextLayoutStage.Words)
            ReleaseBaselineScratch(ref metrics, ref lineIds, ref candidates, fragments.Length, budget);

        var words = MaterializeWords(source, fragments, assignments, wordCount, issueSeeds, budget);
        var lines = Array.Empty<PdfTextLine>();
        var heights = Array.Empty<double>();
        if ((uint)settings.Stage >= (uint)PdfTextLayoutStage.Lines)
            lines = MaterializeLines(fragments, words, assignments, metrics,
                lineIds, candidates, candidateCount, settings, budget);
        if (settings.Stage == PdfTextLayoutStage.ReadingOrder)
        {
            heights = budget.Allocate<double>(candidateCount, 8);
            for (var i = 0; i < fragments.Length; i++)
            {
                budget.Work(4); var metric = metrics[i];
                if (metric.Located && !metric.Mixed && metric.Height > 0)
                    heights[lineIds[i]] = Math.Max(heights[lineIds[i]], metric.Height);
            }
        }
        assignments = null!; budget.Release(LayoutBudget.ArrayBytes(fragments.Length, 4));
        var issues = MaterializeWordIssues(inheritedIssues, issueSeeds, settings, budget);
        if ((uint)settings.Stage >= (uint)PdfTextLayoutStage.Lines)
        {
            issues = BindLineIssues(issues, lineIds, budget);
            ReleaseBaselineScratch(ref metrics, ref lineIds, ref candidates, fragments.Length, budget);
        }
        issueSeeds = null!; budget.Release(LayoutBudget.ArrayBytes(fragments.Length, 12));
        budget.Check();
        return new(words, lines, issues, heights);
    }

    private static WordClass ClassifyWord(string text, PdfTextSourceSpan span, LayoutBudget budget,
        out bool mixedDelimiter)
    {
        mixedDelimiter = false;
        if (span.Utf16Length == 0) return WordClass.Empty;
        var hasDelimiter = false; var hasContent = false; var allLexical = true;
        var hasLetterNumber = false; var hasCjk = false;
        for (var p = span.Utf16Start; p < span.Utf16Start + span.Utf16Length;)
        {
            var scalar = ReadScalar(text, ref p, budget);
            var category = ParagraphUnicode.Category(scalar, budget.Work);
            budget.Work(12);
            if (category == ParagraphUnicodeCategory.Format) continue;
            if (category is ParagraphUnicodeCategory.SpaceSeparator or ParagraphUnicodeCategory.LineSeparator
                or ParagraphUnicodeCategory.ParagraphSeparator or ParagraphUnicodeCategory.Control
                || scalar is 9 or 10 or 13 or 0x85)
            {
                hasDelimiter = true; continue;
            }
            hasContent = true;
            var letterNumber = category is ParagraphUnicodeCategory.UppercaseLetter
                or ParagraphUnicodeCategory.LowercaseLetter or ParagraphUnicodeCategory.TitlecaseLetter
                or ParagraphUnicodeCategory.ModifierLetter or ParagraphUnicodeCategory.OtherLetter
                or ParagraphUnicodeCategory.DecimalDigitNumber or ParagraphUnicodeCategory.LetterNumber
                or ParagraphUnicodeCategory.OtherNumber;
            var mark = category is ParagraphUnicodeCategory.NonspacingMark
                or ParagraphUnicodeCategory.SpacingCombiningMark or ParagraphUnicodeCategory.EnclosingMark;
            if (letterNumber) hasLetterNumber = true;
            if (!letterNumber && !mark) allLexical = false;
            var script = ParagraphUnicode.Script(scalar, budget.Work);
            if ((script & (ParagraphUnicodeScripts.Han | ParagraphUnicodeScripts.Hiragana
                | ParagraphUnicodeScripts.Katakana | ParagraphUnicodeScripts.Hangul)) != 0) hasCjk = true;
        }
        if (!hasContent) return hasDelimiter ? WordClass.Delimiter : WordClass.Format;
        mixedDelimiter = hasDelimiter;
        if (hasCjk) return WordClass.Cjk;
        return !hasDelimiter && allLexical && hasLetterNumber ? WordClass.Lexical : WordClass.Token;
    }

    private static int AssignWords(PdfTextLayoutFragment[] fragments, WordClass[] classes,
        FragmentMetric[] metrics, int[] lineIds, int[] assignments, WordIssueSeed[] issues,
        Settings settings, LayoutBudget budget)
    {
        var count = 0; var previous = -1; var lastWord = -1; var pending = -1;
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(6); var kind = classes[i];
            if (kind == WordClass.Empty) continue;
            if (kind == WordClass.Format) { if (pending < 0) pending = i; continue; }
            if (kind == WordClass.Delimiter)
            {
                AttachFormats(pending, i, lastWord, classes, assignments, budget);
                pending = previous = lastWord = -1; continue;
            }
            var geometricBoundary = false;
            if (previous >= 0 && metrics[previous].Located && metrics[i].Located
                && !metrics[previous].Mixed && !metrics[i].Mixed)
            {
                geometricBoundary = lineIds[previous] != lineIds[i];
                if (!geometricBoundary && HasWordGap(fragments[previous], fragments[i],
                    metrics[previous], metrics[i], settings, budget))
                {
                    geometricBoundary = true;
                    issues[i].Flags |= WordIssueFlags.Gap; issues[i].GapPartner = previous;
                }
            }
            var joins = previous >= 0 && kind == WordClass.Lexical
                && classes[previous] == WordClass.Lexical && !geometricBoundary;
            int word;
            if (joins) word = lastWord;
            else
            {
                if (count >= settings.MaxWords || count == Array.MaxLength) throw budget.Limit("MaxWords");
                word = count++;
            }
            // Between tokens, a format run belongs to the preceding token;
            // leading formats attach to the first following token instead.
            AttachFormats(pending, i, lastWord >= 0 ? lastWord : word, classes, assignments, budget);
            pending = -1; assignments[i] = word; previous = i; lastWord = word;
        }
        AttachFormats(pending, fragments.Length, lastWord, classes, assignments, budget);
        return count;
    }

    private static void AttachFormats(int start, int end, int word, WordClass[] classes,
        int[] assignments, LayoutBudget budget)
    {
        if (start < 0 || word < 0) return;
        for (var i = start; i < end; i++)
        {
            budget.Work(2);
            if (classes[i] == WordClass.Format) assignments[i] = word;
        }
    }

    private static PdfTextWord[] MaterializeWords(PdfPageText source,
        PdfTextLayoutFragment[] fragments, int[] assignments, int count, WordIssueSeed[] issues, LayoutBudget budget)
    {
        var seeds = budget.Allocate<WordSeed>(count, 32);
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(6); var word = assignments[i]; if (word < 0) continue;
            var fragment = fragments[i]; var span = fragment.SourceSpan;
            ref var seed = ref seeds[word];
            seed.FragmentCount++; seed.GlyphCount += fragment.GlyphIndices.Count;
            seed.TextLength += span.Utf16Length;
            if (seed.SpanCount == 0 || seed.LastEnd != span.Utf16Start) seed.SpanCount++;
            seed.LastEnd = span.Utf16Start + span.Utf16Length;
        }
        var fragmentLists = budget.Allocate<int[]>(count, 8);
        var glyphLists = budget.Allocate<int[]>(count, 8);
        var spanLists = budget.Allocate<PdfTextSourceSpan[]>(count, 8);
        for (var i = 0; i < count; i++)
        {
            budget.Work(3);
            fragmentLists[i] = budget.Allocate<int>(seeds[i].FragmentCount, 4);
            glyphLists[i] = budget.Allocate<int>(seeds[i].GlyphCount, 4);
            spanLists[i] = budget.Allocate<PdfTextSourceSpan>(seeds[i].SpanCount, 8);
        }
        for (var i = 0; i < fragments.Length; i++)
        {
            budget.Work(8); var word = assignments[i]; if (word < 0) continue;
            var fragment = fragments[i]; var span = fragment.SourceSpan;
            ref var seed = ref seeds[word];
            fragmentLists[word][seed.FragmentCursor++] = i;
            if (seed.SpanCursor > 0)
            {
                var previous = spanLists[word][seed.SpanCursor - 1];
                if (previous.Utf16Start + previous.Utf16Length == span.Utf16Start)
                    spanLists[word][seed.SpanCursor - 1] = new(previous.Utf16Start, previous.Utf16Length + span.Utf16Length);
                else spanLists[word][seed.SpanCursor++] = span;
            }
            else spanLists[word][seed.SpanCursor++] = span;
            for (var j = 0; j < fragment.GlyphIndices.Count; j++)
            {
                budget.Work(2); glyphLists[word][seed.GlyphCursor++] = fragment.GlyphIndices[j];
            }
        }
        var words = budget.Allocate<PdfTextWord>(count, 8);
        for (var i = 0; i < count; i++)
        {
            budget.Work(8);
            if (seeds[i].FragmentCursor != seeds[i].FragmentCount || seeds[i].SpanCursor != seeds[i].SpanCount
                || seeds[i].GlyphCursor != seeds[i].GlyphCount) throw InvalidSource();
            SortWordGlyphs(glyphLists[i], budget);
            DiagnoseWordDirections(fragmentLists[i], fragments, source.Text, issues, budget);
            budget.Storage(32L + 2L * seeds[i].TextLength);
            var text = string.Create(seeds[i].TextLength, (source.Text, spanLists[i], budget),
                static (target, state) =>
                {
                    var written = 0;
                    for (var j = 0; j < state.Item2.Length; j++)
                    {
                        var span = state.Item2[j];
                        for (var p = span.Utf16Start; p < span.Utf16Start + span.Utf16Length; p++)
                        {
                            state.Item3.Work(1); target[written++] = state.Item1[p];
                        }
                    }
                    if (written != target.Length) throw InvalidSource();
                });
            var bounds = WordBounds(fragmentLists[i], fragments, budget);
            budget.Storage(160);
            words[i] = new(i, text, fragmentLists[i], spanLists[i], glyphLists[i], bounds);
        }
        fragmentLists = null!; glyphLists = null!; spanLists = null!; seeds = null!;
        budget.Release(3 * LayoutBudget.ArrayBytes(count, 8) + LayoutBudget.ArrayBytes(count, 32));
        return words;
    }

    private static void DiagnoseWordDirections(int[] indices, PdfTextLayoutFragment[] fragments,
        string text, WordIssueSeed[] issues, LayoutBudget budget)
    {
        byte directions = 0; var first = -1;
        for (var i = 0; i < indices.Length; i++)
        {
            budget.Work(2); var index = indices[i]; var span = fragments[index].SourceSpan;
            for (var p = span.Utf16Start; p < span.Utf16Start + span.Utf16Length;)
            {
                var scalar = ReadScalar(text, ref p, budget);
                var bidi = ParagraphUnicode.BidiClass(scalar, budget.Work);
                var strong = bidi == ParagraphBidiClass.L ? (byte)1
                    : bidi is ParagraphBidiClass.R or ParagraphBidiClass.AL ? (byte)2 : (byte)0;
                budget.Work(4); if (strong == 0) continue;
                if (directions == 0) first = index;
                else if ((directions & strong) == 0)
                {
                    issues[index].Flags |= WordIssueFlags.Bidi; issues[index].BidiPartner = first;
                }
                directions |= strong;
            }
        }
    }

    private static PdfPageBox? WordBounds(int[] indices, PdfTextLayoutFragment[] fragments, LayoutBudget budget)
    {
        var found = false; double left = 0, bottom = 0, right = 0, top = 0;
        for (var i = 0; i < indices.Length; i++)
        {
            budget.Work(8); var box = fragments[indices[i]].Bounds; if (box is null) continue;
            if (!found) { left = box.Left; bottom = box.Bottom; right = box.Right; top = box.Top; found = true; }
            else { left = Math.Min(left, box.Left); bottom = Math.Min(bottom, box.Bottom);
                right = Math.Max(right, box.Right); top = Math.Max(top, box.Top); }
        }
        if (!found) return null;
        _ = Derived(right - left); _ = Derived(top - bottom);
        budget.Storage(56); return new(left, bottom, right, top);
    }

    private static void SortWordGlyphs(int[] values, LayoutBudget budget)
    {
        for (var i = values.Length / 2 - 1; i >= 0; i--) SiftWordGlyphs(values, i, values.Length, budget);
        for (var end = values.Length - 1; end > 0; end--)
        {
            budget.Work(3); (values[0], values[end]) = (values[end], values[0]);
            SiftWordGlyphs(values, 0, end, budget);
        }
    }

    private static void SiftWordGlyphs(int[] values, int root, int length, LayoutBudget budget)
    {
        while (root < length / 2)
        {
            budget.Work(8); var child = root * 2 + 1;
            if (child + 1 < length && values[child] < values[child + 1]) child++;
            if (values[root] >= values[child]) return;
            (values[root], values[child]) = (values[child], values[root]); root = child;
        }
    }
}
