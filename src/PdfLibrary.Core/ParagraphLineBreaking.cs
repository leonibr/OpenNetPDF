using System.Runtime.CompilerServices;
using L = PdfLibrary.ParagraphLineClass;
using C = PdfLibrary.ParagraphUnicodeCategory;

namespace PdfLibrary;

internal readonly record struct ParagraphBreakOpportunity(int Utf16Offset, bool Mandatory);

// Unicode 17.0.0, UAX #14 revision 55, default rules without tailoring.
internal static partial class ParagraphLineBreaking
{
    internal static ParagraphLineBreakResult Analyze(string text, int maxInputCodeUnits,
        Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(text); ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release);
        ArgumentNullException.ThrowIfNull(checkpoint);
        if (maxInputCodeUnits <= 0) throw new ArgumentOutOfRangeException(nameof(maxInputCodeUnits));
        checkpoint();
        if (text.Length > maxInputCodeUnits) throw Limit("MaxTextCodeUnitsPerRun");
        reserve(256); // Engine, callback, references and alignment, before construction.
        Engine? engine = null;
        Exception? failure = null;
        try
        {
            engine = new Engine(work, reserve, release, checkpoint);
            return engine.Run(text);
        }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { release(engine is null ? 256 : engine.Storage); }
            catch when (failure is not null) { failure.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private static PdfException Limit(string name)
        => new("ResourceLimitExceeded", "GetParagraphLineBreaks", name, "PDF-013");

    private struct Token
    {
        internal int Scalar, NonSpace, RegionalCount;
        internal L Class;
        internal C Category;
        internal bool EastAsian, PotentialEmoji, NumericTail;
    }

    private readonly record struct Raw(int Start, L Class, int Token, bool Ignored);

    private sealed class Engine
    {
        private readonly Action<long> ownerWork, reserve, release;
        private readonly Action checkpoint;
        private readonly Action<long> charge;
        internal long Storage = 256;
        private int untilCheckpoint = 1024;
        private Token[] tokens = [];
        private int tokenCount;

        internal Engine(Action<long> work, Action<long> reserve, Action<long> release, Action checkpoint)
        { ownerWork = work; this.reserve = reserve; this.release = release; this.checkpoint = checkpoint; charge = Charge; }

        internal void Charge(long amount)
        {
            while (amount > 0)
            {
                int part = (int)Math.Min(amount, untilCheckpoint);
                ownerWork(part); amount -= part; untilCheckpoint -= part;
                if (untilCheckpoint == 0) { checkpoint(); untilCheckpoint = 1024; }
            }
        }

        private void Admit(long bytes)
        {
            checkpoint();
            if (bytes > long.MaxValue - Storage) throw Limit("MaxAccountedStorageBytes");
            reserve(bytes); Storage += bytes;
        }

        private static long ArrayBytes<T>(int length) where T : struct
            => (24L + (long)length * Unsafe.SizeOf<T>() + 7) & ~7L;

        private T[] Allocate<T>(int length) where T : struct
        { Charge(length); Admit(ArrayBytes<T>(length)); return new T[length]; }

        internal ParagraphLineBreakResult Run(string text)
        {
            int n = 0;
            for (int u = 0; u < text.Length; u++, n++)
            {
                Charge(2);
                if (char.IsHighSurrogate(text[u]))
                {
                    if (++u == text.Length || !char.IsLowSurrogate(text[u]))
                        throw new ArgumentException("Ill-formed UTF16.", nameof(text));
                }
                else if (char.IsLowSurrogate(text[u])) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
            }
            if (n == int.MaxValue) throw Limit("MaxAccountedStorageBytes");
            tokens = Allocate<Token>(n);
            var raw = Allocate<Raw>(n);
            var output = Allocate<ParagraphBreakOpportunity>(n + 1);
            for (int i = 0, u = 0; i < n; i++, u++)
            {
                Charge(8); int start = u, scalar = text[u];
                if (char.IsHighSurrogate(text[u])) { scalar = char.ConvertToUtf32(text[u], text[u + 1]); u++; }
                L kind = (L)Lookup(scalar, LineRanges);
                C category = ParagraphUnicode.Category(scalar, charge);
                // LB1: the default resolutions, including strict CJ -> NS.
                kind = kind switch
                {
                    L.AI or L.SG or L.XX => L.AL,
                    L.SA => category is C.NonspacingMark or C.SpacingCombiningMark ? L.CM : L.AL,
                    L.CJ => L.NS,
                    _ => kind
                };
                bool mark = kind is L.CM or L.ZWJ;
                bool ignored = mark && tokenCount != 0 &&
                    tokens[tokenCount - 1].Class is not (L.BK or L.CR or L.LF or L.NL or L.SP or L.ZW);
                raw[i] = new(start, kind, tokenCount - (ignored ? 1 : 0), ignored);
                if (ignored) continue; // LB9: ignored in all later contexts, not duplicated base classes.
                // LB10 also resets ancillary properties to those of U+0041.
                var token = new Token
                {
                    Scalar = mark ? 0x41 : scalar, Class = mark ? L.AL : kind,
                    Category = mark ? C.UppercaseLetter : category,
                    EastAsian = !mark && Lookup(scalar, EastAsianRanges) != 0,
                    PotentialEmoji = !mark && category == C.Unassigned && ParagraphUnicode.ExtendedPictographic(scalar, charge)
                };
                token.NonSpace = token.Class == L.SP ? (tokenCount == 0 ? -1 : tokens[tokenCount - 1].NonSpace) : tokenCount;
                token.RegionalCount = token.Class == L.RI ? (tokenCount == 0 ? 1 : tokens[tokenCount - 1].RegionalCount + 1) : 0;
                token.NumericTail = token.Class == L.NU || token.Class is L.SY or L.IS && tokenCount != 0 && tokens[tokenCount - 1].NumericTail;
                tokens[tokenCount++] = token;
            }
            int count = 0, previousNonSpace = -1;
            for (int i = 1; i < n; i++)
            {
                Charge(8);
                Raw a = raw[i - 1], b = raw[i];
                if (a.Class != L.SP) previousNonSpace = i - 1;
                bool mandatory = false, allowed;
                // Ordered non-tailorable rules on actual scalars, before LB9 elision.
                if (a.Class == L.BK) { allowed = true; mandatory = true; } // LB4
                else if (a.Class == L.CR && b.Class == L.LF) allowed = false; // LB5
                else if (a.Class is L.CR or L.LF or L.NL) { allowed = true; mandatory = true; }
                else if (Hard(b.Class)) allowed = false; // LB6
                else if (b.Class is L.SP or L.ZW) allowed = false; // LB7
                else if (previousNonSpace >= 0 && raw[previousNonSpace].Class == L.ZW) allowed = true; // LB8
                else if (a.Class == L.ZWJ || b.Ignored) allowed = false; // LB8a, LB9
                else allowed = Break(b.Token);
                if (allowed) { Charge(1); output[count++] = new(b.Start, mandatory); }
            }
            Charge(1); output[count++] = new(text.Length, true); // LB3, including empty input.
            Admit(96); // Result object and its disposal accounting; output remains owned.
            checkpoint();
            long owned = ArrayBytes<ParagraphBreakOpportunity>(output.Length) + 96;
            var result = new ParagraphLineBreakResult(output, count, release, owned);
            Storage -= owned;
            return result;
        }

        private int Lookup(int scalar, ReadOnlySpan<int> ranges)
        {
            int low = 0, high = ranges.Length / 3 - 1;
            Charge(1);
            while (low <= high)
            {
                Charge(4); int middle = low + (high - low) / 2, at = middle * 3;
                if (scalar < ranges[at]) high = middle - 1;
                else if (scalar > ranges[at + 1]) low = middle + 1;
                else return ranges[at + 2];
            }
            return 0;
        }

        private bool Break(int right)
        {
            // Constant-size rule predicates: a bounded charge covers each rule's
            // comparisons, indexed context reads and boolean combinations. No scans.
            Charge(16);
            int left = right - 1;
            Token a = tokens[left], b = tokens[right]; L x = a.Class, y = b.Class;
            int beforeSpaces = a.NonSpace;
            L z = beforeSpaces < 0 ? L.XX : tokens[beforeSpaces].Class;
            if (x == L.WJ || y == L.WJ) return false; // LB11
            Charge(4);
            if (x == L.GL) return false; // LB12
            if (y == L.GL && x is not (L.SP or L.BA or L.HY or L.HH)) return false; // LB12a
            Charge(8);
            if (y is L.CL or L.CP or L.EX or L.SY) return false; // LB13
            if (z == L.OP) return false; // LB14
            Charge(16);
            if (beforeSpaces >= 0 && z == L.QU && tokens[beforeSpaces].Category == C.InitialQuotePunctuation &&
                (beforeSpaces == 0 || QuoteInitialContext(tokens[beforeSpaces - 1].Class))) return false; // LB15a
            Charge(12);
            if (y == L.QU && b.Category == C.FinalQuotePunctuation &&
                (right + 1 == tokenCount || QuoteFinalContext(tokens[right + 1].Class))) return false; // LB15b
            Charge(8);
            if (x == L.SP && y == L.IS && Next(right, L.NU)) return true; // LB15c
            if (y == L.IS) return false; // LB15d
            if (z is L.CL or L.CP && y == L.NS) return false; // LB16
            if (z == L.B2 && y == L.B2) return false; // LB17
            if (x == L.SP) return true; // LB18
            Charge(16);
            if (y == L.QU && b.Category != C.InitialQuotePunctuation ||
                x == L.QU && a.Category != C.FinalQuotePunctuation) return false; // LB19
            Charge(20);
            if (y == L.QU && (!a.EastAsian || right + 1 == tokenCount || !tokens[right + 1].EastAsian) ||
                x == L.QU && (!b.EastAsian || left == 0 || !tokens[left - 1].EastAsian)) return false; // LB19a
            if (x == L.CB || y == L.CB) return true; // LB20
            Charge(16);
            if (x is L.HY or L.HH && Alphabetic(y) &&
                (left == 0 || HyphenInitialContext(tokens[left - 1].Class))) return false; // LB20a
            if (y is L.BA or L.HH or L.HY or L.NS || x == L.BB) return false; // LB21
            Charge(12);
            if (x is L.HY or L.HH && left != 0 && tokens[left - 1].Class == L.HL && y != L.HL) return false; // LB21a
            if (x == L.SY && y == L.HL) return false; // LB21b
            if (y == L.IN) return false; // LB22
            Charge(16);
            if (Alphabetic(x) && y == L.NU || x == L.NU && Alphabetic(y)) return false; // LB23
            if (x == L.PR && y is L.ID or L.EB or L.EM || x is L.ID or L.EB or L.EM && y == L.PO) return false; // LB23a
            if (x is L.PR or L.PO && Alphabetic(y) || Alphabetic(x) && y is L.PR or L.PO) return false; // LB24
            Charge(24);
            if (y is L.PO or L.PR && (a.NumericTail || x is L.CL or L.CP && left != 0 && tokens[left - 1].NumericTail)) return false;
            if (x is L.PO or L.PR && (y == L.NU || y == L.OP &&
                (Next(right, L.NU) || Next(right, L.IS) && right + 2 < tokenCount && tokens[right + 2].Class == L.NU))) return false;
            if (y == L.NU && (x is L.HY or L.IS || a.NumericTail)) return false; // LB25
            Charge(16);
            if (x == L.JL && y is L.JL or L.JV or L.H2 or L.H3 ||
                x is L.JV or L.H2 && y is L.JV or L.JT || x is L.JT or L.H3 && y == L.JT) return false; // LB26
            if (Hangul(x) && y == L.PO || x == L.PR && Hangul(y)) return false; // LB27
            if (Alphabetic(x) && Alphabetic(y)) return false; // LB28
            Charge(20);
            if (x == L.AP && Aksara(b) || Aksara(a) && y is L.VF or L.VI ||
                x == L.VI && left != 0 && Aksara(tokens[left - 1]) && (y == L.AK || b.Scalar == 0x25CC) ||
                Aksara(a) && Aksara(b) && Next(right, L.VF)) return false; // LB28a
            Charge(12);
            if (x == L.IS && Alphabetic(y)) return false; // LB29
            if ((Alphabetic(x) || x == L.NU) && y == L.OP && !b.EastAsian ||
                x == L.CP && !a.EastAsian && (Alphabetic(y) || y == L.NU)) return false; // LB30
            Charge(8);
            if (x == L.RI && y == L.RI && (a.RegionalCount & 1) != 0) return false; // LB30a
            if ((x == L.EB || a.PotentialEmoji) && y == L.EM) return false; // LB30b
            return true; // LB31
        }

        private bool Next(int index, L kind) => index + 1 < tokenCount && tokens[index + 1].Class == kind;
        private static bool Alphabetic(L c) => c is L.AL or L.HL;
        private static bool Hangul(L c) => c is L.JL or L.JV or L.JT or L.H2 or L.H3;
        private static bool Aksara(Token t) => t.Class is L.AK or L.AS || t.Scalar == 0x25CC;
        private static bool QuoteInitialContext(L c) => c is L.BK or L.CR or L.LF or L.NL or L.OP or L.QU or L.GL or L.SP or L.ZW;
        private static bool QuoteFinalContext(L c) => c is L.SP or L.GL or L.WJ or L.CL or L.QU or L.CP or L.EX or L.IS or L.SY or L.BK or L.CR or L.LF or L.NL or L.ZW;
        private static bool HyphenInitialContext(L c) => c is L.BK or L.CR or L.LF or L.NL or L.SP or L.ZW or L.CB or L.GL;
    }

    private static bool Hard(L c) => c is L.BK or L.CR or L.LF or L.NL;
}

internal sealed class ParagraphLineBreakResult : IDisposable
{
    private ParagraphBreakOpportunity[]? values;
    private readonly int count;
    private Action<long>? release;
    private readonly long storage;

    internal ParagraphLineBreakResult(ParagraphBreakOpportunity[] values, int count, Action<long> release, long storage)
    { this.values = values; this.count = count; this.release = release; this.storage = storage; }

    internal ReadOnlySpan<ParagraphBreakOpportunity> Breaks
    {
        get
        {
            if (values is null) throw new ObjectDisposedException(nameof(ParagraphLineBreakResult));
            return values.AsSpan(0, count);
        }
    }

    public void Dispose()
    {
        if (values is null) return;
        values = null;
        var callback = release; release = null;
        callback?.Invoke(storage);
    }
}
