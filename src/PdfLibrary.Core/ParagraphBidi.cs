using System.Runtime.CompilerServices;
using B = PdfLibrary.ParagraphBidiClass;

namespace PdfLibrary;

internal enum ParagraphBidiDirection { LeftToRight, RightToLeft, FirstStrong }

// Unicode 17, UAX #9 revision 51. No host Unicode properties or shaping here.
internal sealed partial class ParagraphBidi
{
    private readonly Action<long> ownerWork, reserve, release;
    private readonly Action checkpoint;
    private readonly Action<long> chargedWork;
    private readonly long maxWork, maxStorage;
    private long work, storage;
    private int[] scalars = [], starts = [], matches = [], active = [], runOf = [],
        runStarts = [], runEnds = [], runNext = [], incoming = [], sequence = [], pairs = [], bracketStack = [], isolateStack = [];
    private B[] original = [], types = [];
    private byte[] levels = [], explicitLevels = [], bases = [];
    private Status[] statuses = [];
    private readonly record struct Status(byte Level, B Override, bool Isolate);

    private ParagraphBidi(Action<long> work, Action<long> reserve, Action<long> release,
        Action checkpoint, long maxWork, long maxStorage)
    { ownerWork = work; this.reserve = reserve; this.release = release; this.checkpoint = checkpoint; this.maxWork = maxWork; this.maxStorage = maxStorage; chargedWork = Charge; }

    // Owner has snapshotted public options. Empty lineEnds means mandatory lines;
    // nonempty endpoints are exclusive UTF16 offsets and must include hard breaks.
    // Owner additionally validates grapheme/joining/shaped-cluster boundaries.
    internal static ParagraphBidiResult Resolve(string text, ParagraphBidiDirection direction,
        ReadOnlySpan<int> lineEnds, Action<long> work, Action<long> reserve,
        Action<long> release, Action checkpoint, int maxInputCodeUnits = 4096,
        int maxLines = 256, long maxWork = 10_000_000, long maxStorage = 16_777_216)
    {
        ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (direction is < ParagraphBidiDirection.LeftToRight or > ParagraphBidiDirection.FirstStrong ||
            maxInputCodeUnits <= 0 || maxLines is <= 0 or > 256 || maxWork is <= 0 or > 10_000_000 ||
            maxStorage is <= 0 or > 16_777_216) throw new ArgumentOutOfRangeException(nameof(direction));
        checkpoint();
        if (maxStorage < 384) throw Limit("MaxAccountedStorageBytes");
        reserve(384); // Engine, its bound work callback and alignment, before creation.
        ParagraphBidi? engine = null;
        Exception? failure = null;
        try
        {
            engine = new ParagraphBidi(work, reserve, release, checkpoint, maxWork, maxStorage) { storage = 384 };
            if (text.Length > maxInputCodeUnits) throw Limit("MaxTextCodeUnitsPerRun");
            return engine.Run(text, direction, lineEnds, maxLines);
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { long remaining = engine is null ? 384 : engine.storage; if (remaining != 0) release(remaining); }
            catch when (failure is not null) { failure.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private ParagraphBidiResult Run(string text, ParagraphBidiDirection direction, ReadOnlySpan<int> endpoints, int maxLines)
    {
        int n = 0;
        for (var u = 0; u < text.Length; u++, n++)
        {
            Charge(1);
            if (char.IsHighSurrogate(text[u]))
            { if (++u == text.Length || !char.IsLowSurrogate(text[u])) throw new ArgumentException("Ill-formed UTF16.", nameof(text)); }
            else if (char.IsLowSurrogate(text[u])) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
        }
        scalars = Allocate<int>(n); starts = Allocate<int>(n); original = Allocate<B>(n);
        types = Allocate<B>(n); levels = Allocate<byte>(n); explicitLevels = Allocate<byte>(n); bases = Allocate<byte>(n);
        matches = Allocate<int>(n); active = Allocate<int>(n); runOf = Allocate<int>(n);
        runStarts = Allocate<int>(n); runEnds = Allocate<int>(n); runNext = Allocate<int>(n);
        incoming = Allocate<int>(n); sequence = Allocate<int>(n); pairs = Allocate<int>(n);
        isolateStack = Allocate<int>(n); bracketStack = Allocate<int>(63); statuses = Allocate<Status>(126);
        for (int i = 0, u = 0; i < n; i++, u++)
        {
            Charge(1); starts[i] = u; int c = text[u];
            if (char.IsHighSurrogate(text[u])) { c = char.ConvertToUtf32(text[u], text[u + 1]); u++; }
            scalars[i] = c; original[i] = types[i] = ParagraphUnicode.BidiClass(c, chargedWork); matches[i] = -1;
        }
        for (int start = 0; start < n;)
        {
            int end = start;
            while (end < n) { Charge(1); if (original[end++] == B.B) break; }
            // CRLF is one newline function, including in FirstStrong paragraphs.
            if (end < n && scalars[end - 1] == 13 && scalars[end] == 10) { Charge(1); end++; }
            MatchIsolates(start, end);
            byte b = direction == ParagraphBidiDirection.FirstStrong ? FirstStrong(start, end) : (byte)direction;
            for (int i = start; i < end; i++) { Charge(1); bases[i] = b; }
            Explicit(start, end, b); Implicit(start, end, b); start = end;
        }
        return Lines(text.Length, endpoints, maxLines, direction);
    }

    private void MatchIsolates(int start, int end)
    {
        int count = 0;
        for (int i = start; i < end; i++)
        {
            Charge(1);
            if (IsIsolate(original[i])) isolateStack[count++] = i;
            else if (original[i] == B.PDI && count != 0)
            { int opening = isolateStack[--count]; matches[opening] = i; matches[i] = opening; }
        }
    }

    private byte FirstStrong(int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            Charge(1); var t = original[i];
            if (IsIsolate(t)) { i = matches[i] < 0 ? end : matches[i]; continue; }
            if (t == B.L) return 0;
            if (t is B.R or B.AL) return 1;
        }
        return 0;
    }

    private void Explicit(int start, int end, byte b)
    {
        int top = 0, overflowIsolate = 0, overflowEmbedding = 0, validIsolate = 0;
        statuses[0] = new(b, B.ON, false);
        for (int i = start; i < end; i++)
        {
            Charge(1); var t = original[i]; var status = statuses[top]; levels[i] = status.Level;
            if (t is B.RLE or B.LRE or B.RLO or B.LRO || IsIsolate(t))
            {
                bool isolate = IsIsolate(t);
                bool rtl = t is B.RLE or B.RLO or B.RLI || t == B.FSI && FirstStrong(i + 1, matches[i] < 0 ? end : matches[i]) == 1;
                int next = rtl ? (status.Level + 1) | 1 : (status.Level + 2) & ~1;
                if (isolate && status.Override != B.ON) types[i] = status.Override;
                if (next <= 125 && overflowIsolate == 0 && overflowEmbedding == 0)
                {
                    statuses[++top] = new((byte)next, t == B.RLO ? B.R : t == B.LRO ? B.L : B.ON, isolate);
                    if (isolate) validIsolate++;
                }
                else if (isolate) overflowIsolate++;
                else if (overflowIsolate == 0) overflowEmbedding++;
            }
            else if (t == B.PDI)
            {
                if (overflowIsolate != 0) overflowIsolate--;
                else if (validIsolate != 0)
                {
                    overflowEmbedding = 0;
                    while (!statuses[top].Isolate) { Charge(1); top--; }
                    top--; validIsolate--;
                }
                levels[i] = statuses[top].Level;
                if (statuses[top].Override != B.ON) types[i] = statuses[top].Override;
            }
            else if (t == B.PDF)
            {
                if (overflowIsolate == 0)
                { if (overflowEmbedding != 0) overflowEmbedding--; else if (top != 0 && !statuses[top].Isolate) top--; }
            }
            else if (t == B.B) levels[i] = b;
            else if (t != B.BN && status.Override != B.ON) types[i] = status.Override;
            if (Removed(t)) levels[i] = 255;
            explicitLevels[i] = levels[i];
        }
    }

    private void Implicit(int start, int end, byte b)
    {
        int count = 0, runs = 0;
        for (int i = start; i < end; i++)
        {
            Charge(1); if (levels[i] == 255) continue;
            if (count == 0 || explicitLevels[active[count - 1]] != levels[i])
            { if (runs != 0) runEnds[runs - 1] = count; runStarts[runs] = count; runNext[runs] = -1; incoming[runs++] = 0; }
            runOf[i] = runs - 1; active[count++] = i;
        }
        if (runs == 0) return;
        runEnds[runs - 1] = count;
        for (int r = 0; r < runs; r++)
        {
            Charge(1); int last = active[runEnds[r] - 1];
            if (IsIsolate(original[last]) && matches[last] >= 0)
            { int next = runOf[matches[last]]; if (next != r) { runNext[r] = next; incoming[next] = 1; } }
        }
        for (int r = 0; r < runs; r++)
        {
            Charge(1); if (incoming[r] != 0) continue;
            int length = 0, lastRun = r;
            for (int q = r; q >= 0; q = runNext[q])
            {
                Charge(1); lastRun = q;
                for (int k = runStarts[q]; k < runEnds[q]; k++) { Charge(1); sequence[length++] = active[k]; }
            }
            int firstPosition = runStarts[r], lastPosition = runEnds[lastRun] - 1;
            byte before = firstPosition == 0 ? b : explicitLevels[active[firstPosition - 1]];
            int last = sequence[length - 1];
            byte after = lastPosition + 1 == count || IsIsolate(original[last]) ? b : explicitLevels[active[lastPosition + 1]];
            B sos = Direction(Math.Max(before, explicitLevels[sequence[0]])), eos = Direction(Math.Max(after, explicitLevels[last]));
            Weak(length, sos); Brackets(length, sos); Neutrals(length, sos, eos);
            for (int k = 0; k < length; k++)
            {
                Charge(1); int i = sequence[k]; var t = types[i];
                if ((levels[i] & 1) == 0) levels[i] += (byte)(t == B.R ? 1 : t is B.EN or B.AN ? 2 : 0);
                else if (t is B.L or B.EN or B.AN) levels[i]++;
            }
        }
    }

    private void Weak(int n, B sos)
    {
        B previous = sos;
        for (int k = 0; k < n; k++)
        { Charge(1); int i = sequence[k]; if (types[i] == B.NSM) types[i] = IsIsolate(previous) || previous == B.PDI ? B.ON : previous; previous = types[i]; }
        B strong = sos;
        for (int k = 0; k < n; k++)
        { Charge(1); int i = sequence[k]; if (types[i] == B.EN && strong == B.AL) types[i] = B.AN; else if (types[i] is B.R or B.L or B.AL) strong = types[i]; }
        for (int k = 0; k < n; k++) { Charge(1); int i = sequence[k]; if (types[i] == B.AL) types[i] = B.R; }
        for (int k = 1; k + 1 < n; k++)
        {
            Charge(1); int i = sequence[k]; B a = types[sequence[k - 1]], z = types[sequence[k + 1]];
            if (a == z && (types[i] == B.ES && a == B.EN || types[i] == B.CS && a is B.EN or B.AN)) types[i] = a;
        }
        for (int k = 0; k < n;)
        {
            Charge(1); if (types[sequence[k]] != B.ET) { k++; continue; }
            int first = k;
            while (k < n && types[sequence[k]] == B.ET) { Charge(1); k++; }
            if (first > 0 && types[sequence[first - 1]] == B.EN || k < n && types[sequence[k]] == B.EN)
                for (int j = first; j < k; j++) { Charge(1); types[sequence[j]] = B.EN; }
        }
        for (int k = 0; k < n; k++) { Charge(1); int i = sequence[k]; if (types[i] is B.ES or B.ET or B.CS) types[i] = B.ON; }
        strong = sos;
        for (int k = 0; k < n; k++)
        { Charge(1); int i = sequence[k]; if (types[i] is B.L or B.R) strong = types[i]; else if (types[i] == B.EN && strong == B.L) types[i] = B.L; }
    }

    private void Brackets(int n, B sos)
    {
        int top = 0;
        for (int k = 0; k < n; k++) { Charge(1); pairs[k] = -1; }
        for (int k = 0; k < n; k++)
        {
            Charge(1); int i = sequence[k]; if (types[i] != B.ON) continue;
            var bracket = ParagraphUnicode.Bracket(scalars[i], chargedWork); if (bracket is null) continue;
            if (bracket.Value.Opening)
            {
                // BD16 overflow discards ALL pairs for this sequence.
                if (top == 63) return;
                bracketStack[top++] = k;
            }
            else for (int j = top - 1; j >= 0; j--)
            {
                Charge(1); int opening = bracketStack[j];
                int target = ParagraphUnicode.Bracket(scalars[sequence[opening]], chargedWork)!.Value.PairedScalar;
                if (CanonicalBracket(target) != CanonicalBracket(scalars[i])) continue;
                pairs[opening] = k; top = j; break;
            }
        }
        // Indexed by opening position: no opaque sort or uncharged search.
        for (int k = 0; k < n; k++)
        {
            Charge(1); int close = pairs[k]; if (close < 0) continue;
            B embedding = Direction(explicitLevels[sequence[k]]), opposite = embedding == B.L ? B.R : B.L;
            bool foundOpposite = false, foundEmbedding = false;
            for (int j = k + 1; j < close; j++)
            { Charge(1); B t = Strong(types[sequence[j]]); if (t == embedding) { foundEmbedding = true; break; } if (t == opposite) foundOpposite = true; }
            if (!foundEmbedding && !foundOpposite) continue;
            B resolved = embedding;
            if (!foundEmbedding)
            {
                B preceding = sos;
                for (int j = k - 1; j >= 0; j--) { Charge(1); B t = Strong(types[sequence[j]]); if (t is B.L or B.R) { preceding = t; break; } }
                if (preceding == opposite) resolved = opposite;
            }
            types[sequence[k]] = types[sequence[close]] = resolved;
            FollowingMarks(k + 1, n, resolved); FollowingMarks(close + 1, n, resolved);
        }
    }
    private void FollowingMarks(int k, int n, B type)
    { for (; k < n; k++) { Charge(1); if (original[sequence[k]] != B.NSM) break; types[sequence[k]] = type; } }
    private static int CanonicalBracket(int c) => c == 0x232A ? 0x3009 : c == 0x2329 ? 0x3008 : c;

    private void Neutrals(int n, B sos, B eos)
    {
        B previous = sos;
        for (int k = 0; k < n;)
        {
            Charge(1); if (!Neutral(types[sequence[k]])) { previous = Strong(types[sequence[k++]]); continue; }
            int first = k;
            while (k < n && Neutral(types[sequence[k]])) { Charge(1); k++; }
            B following = k == n ? eos : Strong(types[sequence[k]]);
            B resolved = previous == following ? previous : Direction(explicitLevels[sequence[first]]);
            for (int j = first; j < k; j++) { Charge(1); types[sequence[j]] = resolved; }
        }
    }

    private static bool IsIsolate(B t) => t is B.LRI or B.RLI or B.FSI;
    private static bool Removed(B t) => t is B.LRE or B.RLE or B.LRO or B.RLO or B.PDF or B.BN;
    private static bool Neutral(B t) => t is B.B or B.S or B.WS or B.ON or B.LRI or B.RLI or B.FSI or B.PDI;
    private static B Strong(B t) => t is B.EN or B.AN ? B.R : t;
    private static B Direction(int level) => (level & 1) == 0 ? B.L : B.R;
    private void Charge(long amount)
    {
        while (amount > 0)
        {
            long step = Math.Min(amount, 1024); ownerWork(step); checkpoint();
            if (step > maxWork - work) throw Limit("MaxWork"); work += step; amount -= step;
        }
    }
    private void Reserve(long bytes)
    { checkpoint(); if (bytes > maxStorage - storage) throw Limit("MaxAccountedStorageBytes"); reserve(bytes); storage += bytes; }
    private T[] Allocate<T>(int n) where T : struct
    { checkpoint(); Charge(n); Reserve(Bytes<T>(n)); return new T[n]; }
    private static long Bytes<T>(int n) where T : struct => checked((24L + (long)n * Unsafe.SizeOf<T>() + 7) & ~7L);
    private static PdfException Limit(string limit) => new("ResourceLimitExceeded", "ShapeParagraph", limit, "PDF-013");
}
