namespace PdfLibrary;

internal static partial class TextPattern
{
    private readonly record struct MatchSeed(int Start, int End);

    private sealed partial class Engine
    {
        private int[] current = [], following = [], closureStack = [];
        private bool[] visited = [];
        private int pending;

        private PdfTextPatternMatch[] Scan()
        {
            current = budget.Allocate<int>(stateCount); following = budget.Allocate<int>(stateCount);
            closureStack = budget.Allocate<int>(stateCount); visited = budget.Allocate<bool>(stateCount);
            MatchSeed[] seeds = []; int count = 0, candidate = 0;
            while (candidate <= scalars.Length)
            {
                budget.Work(1); int end = FindAt(candidate);
                if (end < 0) { candidate++; continue; }
                if (count >= settings.Matches) throw budget.Limit("MaxMatches");
                budget.Grow(ref seeds, count + 1); seeds[count++] = new(candidate, end);
                if (end > candidate) candidate = end;
                else if (candidate == scalars.Length) break;
                else candidate++; // One whole scalar after a nullable match.
            }
            var result = MaterializeMatches(seeds, count);
            budget.Drop(ref seeds); budget.Drop(ref current); budget.Drop(ref following);
            budget.Drop(ref closureStack); budget.Drop(ref visited);
            return result;
        }

        private int FindAt(int start)
        {
            ResetClosure(); Push(entry); Expand(start, current, out int count);
            int position = start, best = -1;
            while (true)
            {
                for (int i = 0; i < count; i++)
                { budget.Work(1); if (states[current[i]].Kind == StateKind.Accept) best = position; }
                if (position == scalars.Length || count == 0) return best;
                ResetClosure();
                for (int i = 0; i < count; i++)
                {
                    budget.Work(2); var state = states[current[i]];
                    if (Matches(state, scalars[position])) Push(state.Next);
                }
                Expand(position + 1, following, out count);
                budget.Work(3); (current, following) = (following, current); position++;
            }
        }

        private void ResetClosure()
        {
            pending = 0;
            for (int i = 0; i < visited.Length; i++) { budget.Work(1); visited[i] = false; }
        }
        private void Push(int state)
        {
            budget.Work(3);
            if ((uint)state >= (uint)states.Length) throw InvalidSource();
            if (visited[state]) return;
            visited[state] = true;
            if (pending >= closureStack.Length) throw InvalidSource();
            closureStack[pending++] = state;
        }
        private void Expand(int position, int[] output, out int count)
        {
            count = 0;
            while (pending != 0)
            {
                budget.Work(3); int index = closureStack[--pending]; var state = states[index];
                switch (state.Kind)
                {
                    case StateKind.Jump: Push(state.Next); break;
                    case StateKind.Split: Push(state.Next); Push(state.Other); break;
                    case StateKind.Start: if (position == 0) Push(state.Next); break;
                    case StateKind.End: if (position == scalars.Length) Push(state.Next); break;
                    default:
                        if (count >= output.Length) throw InvalidSource();
                        output[count++] = index; break;
                }
            }
        }

        private bool Matches(State state, int scalar)
        {
            budget.Work(1);
            if (state.Kind == StateKind.Accept) return false;
            if (state.Kind == StateKind.Character) return scalar == state.Scalar;
            if (state.Kind == StateKind.Any) return scalar != 10;
            if (state.Kind != StateKind.Class) throw InvalidSource();
            bool found = false;
            for (int i = 0; i < state.Count; i++)
            {
                budget.Work(2); var range = compiledRanges[state.First + i];
                if (scalar >= range.Low && scalar <= range.High) { found = true; break; }
            }
            return state.Negated ? !found : found;
        }

        private PdfTextPatternMatch[] MaterializeMatches(MatchSeed[] seeds, int count)
        {
            var result = budget.Allocate<PdfTextPatternMatch>(count);
            for (int i = 0; i < count; i++)
            {
                budget.Work(4); int start = starts[seeds[i].Start], end = starts[seeds[i].End];
                int associated = 0;
                if (end > start)
                    for (int g = 0; g < source.Glyphs.Count; g++)
                    {
                        budget.Work(4); var glyph = source.Glyphs[g];
                        if (glyph.Utf16Length > 0 && glyph.Utf16Start < end
                            && glyph.Utf16Start + glyph.Utf16Length > start) associated++;
                    }
                var indices = budget.Allocate<int>(associated);
                var quads = budget.Allocate<PdfTextQuad>(associated);
                int next = 0;
                if (end > start)
                    for (int g = 0; g < source.Glyphs.Count; g++)
                    {
                        budget.Work(4); var glyph = source.Glyphs[g];
                        if (glyph.Utf16Length <= 0 || glyph.Utf16Start >= end
                            || glyph.Utf16Start + glyph.Utf16Length <= start) continue;
                        indices[next] = g; quads[next++] = glyph.MetricQuad;
                    }
                if (next != associated) throw InvalidSource();
                bool partial = end > start && (!fragmentBoundaries[start] || !fragmentBoundaries[end]);
                string text = CopyText(start, end - start);
                budget.Storage(160); result[i] = new(i, new(start, end - start), text, indices, quads, partial);
            }
            return result;
        }

        private string CopyText(int start, int length)
        {
            if (length == 0) return string.Empty;
            budget.Storage(checked((32L + length * 2L + 7L) & ~7L));
            return string.Create(length, (Owner: this, Start: start), static (target, state) =>
            {
                for (int i = 0; i < target.Length; i++)
                { state.Owner.budget.Work(1); target[i] = state.Owner.source.Text[state.Start + i]; }
            });
        }
    }
}
