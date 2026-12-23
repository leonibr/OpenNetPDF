using B = PdfLibrary.ParagraphBidiClass;

namespace PdfLibrary;

internal readonly record struct ParagraphBidiLine(int ScalarStart, int ScalarEnd,
    int Utf16Start, int Utf16End, byte BaseLevel, int FirstVisualScalar, int VisualScalarCount);

internal sealed partial class ParagraphBidi
{
    private ParagraphBidiResult Lines(int textLength, ReadOnlySpan<int> endpoints, int maxLines, ParagraphBidiDirection direction)
    {
        int n = scalars.Length, endpoint = 0, previousEndpoint = 0;
        if (endpoints.Length > maxLines) throw Limit("MaxLines");
        for (int k = 0; k < endpoints.Length; k++)
        {
            Charge(1); int end = endpoints[k];
            if (end <= previousEndpoint || end > textLength) throw new ArgumentException("Line endpoints must increase through the complete input.", nameof(endpoints));
            previousEndpoint = end;
        }
        if (!endpoints.IsEmpty && previousEndpoint != textLength) throw new ArgumentException("The final endpoint must equal the input length.", nameof(endpoints));
        var lines = Allocate<ParagraphBidiLine>(maxLines);
        var lineLevels = Allocate<byte>(n); var visual = Allocate<int>(n);
        for (int i = 0; i < n; i++) { Charge(1); lineLevels[i] = levels[i]; }
        int lineStart = 0, count = 0, visualCount = 0;
        bool trailingHard = false;
        for (int i = 0; i < n; i++)
        {
            Charge(1); int utf16End = i + 1 == n ? textLength : starts[i + 1];
            bool crlf = scalars[i] == 13 && i + 1 < n && scalars[i + 1] == 10;
            bool hard = !crlf && HardSeparator(scalars[i]);
            int requested = endpoint < endpoints.Length ? endpoints[endpoint] : int.MaxValue;
            if (requested < utf16End || crlf && requested == utf16End)
                throw new ArgumentException("A line endpoint splits a scalar or CRLF.", nameof(endpoints));
            bool soft = requested == utf16End;
            if (hard && !endpoints.IsEmpty && !soft)
                throw new ArgumentException("Line endpoints must include every mandatory separator end.", nameof(endpoints));
            if (!hard && !soft) continue;
            if (soft) endpoint++;
            AddLine(lineStart, i + 1, textLength, ref count, ref visualCount, lines, lineLevels, visual, maxLines, direction);
            lineStart = i + 1; trailingHard = hard;
        }
        if (lineStart < n || count == 0 || trailingHard)
            AddLine(lineStart, n, textLength, ref count, ref visualCount, lines, lineLevels, visual, maxLines, direction);
        Reserve(160);
        long retained = 160 + Bytes<int>(n) * 3 + Bytes<B>(n) + Bytes<byte>(n) * 3 + Bytes<ParagraphBidiLine>(maxLines);
        checkpoint();
        // Release scratch before transferring result ownership. In particular a
        // failing cleanup callback must not strand an unpublished charged result.
        long scratch = storage - retained;
        types = []; explicitLevels = []; matches = []; active = []; runOf = [];
        runStarts = []; runEnds = []; runNext = []; incoming = []; sequence = [];
        pairs = []; bracketStack = []; isolateStack = []; statuses = [];
        release(scratch); storage = retained;
        checkpoint();
        var result = new ParagraphBidiResult(scalars, starts, original, levels, lineLevels, bases,
            visual, visualCount, lines, count, retained, release);
        storage = 0;
        return result;
    }

    private void AddLine(int start, int end, int textLength, ref int count, ref int visualCount,
        ParagraphBidiLine[] lines, byte[] lineLevels, int[] visual, int maxLines, ParagraphBidiDirection direction)
    {
        if (count == maxLines) throw Limit("MaxLines");
        byte b = start < bases.Length ? bases[start] : start > 0 && original[start - 1] != B.B ? bases[start - 1] :
            direction == ParagraphBidiDirection.RightToLeft ? (byte)1 : (byte)0;
        // A terminal empty paragraph gets its own explicit/default paragraph level.
        int trailing = end;
        while (trailing > start)
        {
            Charge(1); int i = trailing - 1;
            if (Removed(original[i])) { trailing--; continue; }
            if (!L1Whitespace(original[i])) break;
            lineLevels[i] = b; trailing--;
        }
        for (int i = start; i < end; i++)
        {
            Charge(1); if (original[i] is not (B.B or B.S)) continue;
            lineLevels[i] = b;
            for (int j = i - 1; j >= start; j--)
            {
                Charge(1); if (Removed(original[j])) continue;
                if (!L1Whitespace(original[j])) break;
                lineLevels[j] = b;
            }
        }
        int first = visualCount;
        for (int i = start; i < end; i++) { Charge(1); if (lineLevels[i] != 255) visual[visualCount++] = i; }
        ReorderIndices(lineLevels, visual.AsSpan(first, visualCount - first), chargedWork);
        lines[count++] = new(start, end, start == starts.Length ? textLength : starts[start],
            end == starts.Length ? textLength : starts[end], b, first, visualCount - first);
    }

    private static bool L1Whitespace(B type) => type is B.WS or B.LRI or B.RLI or B.FSI or B.PDI;
    internal static bool HardSeparator(int scalar) => scalar is 13 or 10 or 0x85 or 0x2028 or 0x2029;

    // L2 over preinitialized logical indices. The level array is indexed by those
    // indices. Never feed the resulting scalar order to a shaper: logical backing
    // order is required for joining and marks, even for X9-removed joiners.
    private static void ReorderIndices(ReadOnlySpan<byte> levels, Span<int> indices, Action<long> charge)
    {
        int highest = 0, lowestOdd = 256;
        for (int k = 0; k < indices.Length; k++)
        { charge(1); byte level = levels[indices[k]]; highest = Math.Max(highest, level); if ((level & 1) != 0) lowestOdd = Math.Min(lowestOdd, level); }
        for (int level = highest; level >= lowestOdd; level--)
        {
            for (int k = 0; k < indices.Length;)
            {
                charge(1); if (levels[indices[k]] < level) { k++; continue; }
                int start = k++;
                while (k < indices.Length && levels[indices[k]] >= level) { charge(1); k++; }
                for (int a = start, z = k - 1; a < z; a++, z--)
                { charge(1); (indices[a], indices[z]) = (indices[z], indices[a]); }
            }
        }
    }

    // L3 rendering seam: caller supplies complete shaped units in logical order,
    // with one L1-adjusted level per unit and no unit crossing a level/actual line.
    // Only unit indices move; a unit's glyph origins, mark attachments, joining
    // clusters and internal placement order are preserved. The owner charges both
    // supplied buffers, and its callback checks cancellation/deadline <=1024 units.
    internal static void ReorderShapedUnits(ReadOnlySpan<byte> unitLevels, Span<int> visualUnitIndices, Action<long> charge)
    {
        ArgumentNullException.ThrowIfNull(charge);
        if (unitLevels.Length != visualUnitIndices.Length) throw new ArgumentException("Unit buffers must have equal lengths.");
        for (int i = 0; i < unitLevels.Length; i++)
        {
            charge(1); if (unitLevels[i] > 126) throw new ArgumentOutOfRangeException(nameof(unitLevels));
            visualUnitIndices[i] = i;
        }
        ReorderIndices(unitLevels, visualUnitIndices, charge);
    }

    // L4 applies only to the working glyph input; the caller retains the original
    // source scalar for CID/ActualText and rejects a missing mapped cmap glyph.
    // Automatic font rtlm must remain disabled to avoid mirroring twice.
    internal static int MirroredScalar(int scalar, byte resolvedLevel, Action<long> charge)
    {
        ArgumentNullException.ThrowIfNull(charge); charge(1);
        if (resolvedLevel == 255 || (resolvedLevel & 1) == 0 || !ParagraphUnicode.IsMirrored(scalar, charge)) return scalar;
        return ParagraphUnicode.Mirror(scalar, charge) ?? throw new PdfException("UnsupportedFeature", "ShapeParagraph", featureId: "PDF-013");
    }
}

// No mutable arrays escape. The parent paragraph owner supplies builder lifetime
// guards on public views; internal consumers copy under their own reservations.
// Scratch is released by Resolve, while all retained capacities stay charged here.
internal sealed class ParagraphBidiResult : IDisposable
{
    private int[]? scalars;
    private int[]? starts, visual;
    private ParagraphBidiClass[]? original;
    private byte[]? levels, lineLevels, bases;
    private ParagraphBidiLine[]? lines;
    private Action<long>? release;
    private readonly long storage;
    private readonly int lineCount, visualCount;
    internal ParagraphBidiResult(int[] scalars, int[] starts, ParagraphBidiClass[] original,
        byte[] levels, byte[] lineLevels, byte[] bases, int[] visual, int visualCount,
        ParagraphBidiLine[] lines, int lineCount, long storage, Action<long> release)
    {
        this.scalars = scalars; this.starts = starts; this.original = original; this.levels = levels;
        this.lineLevels = lineLevels; this.bases = bases; this.visual = visual; this.visualCount = visualCount;
        this.lines = lines; this.lineCount = lineCount; this.storage = storage; this.release = release;
    }
    internal ReadOnlySpan<int> Scalars { get { Guard(); return scalars; } }
    internal ReadOnlySpan<int> ScalarUtf16Starts { get { Guard(); return starts; } }
    internal ReadOnlySpan<ParagraphBidiClass> OriginalTypes { get { Guard(); return original; } }
    internal ReadOnlySpan<byte> ResolvedLevels { get { Guard(); return levels; } }
    internal ReadOnlySpan<byte> LineLevels { get { Guard(); return lineLevels; } }
    internal ReadOnlySpan<byte> ParagraphBaseLevels { get { Guard(); return bases; } }
    internal ReadOnlySpan<int> VisualScalarIndices { get { Guard(); return visual.AsSpan(0, visualCount); } }
    internal ReadOnlySpan<ParagraphBidiLine> Lines { get { Guard(); return lines.AsSpan(0, lineCount); } }
    private void Guard() { if (scalars is null) throw new ObjectDisposedException(nameof(ParagraphBidiResult)); }
    public void Dispose()
    {
        if (scalars is null) return;
        scalars = null; starts = null; original = null; levels = null; lineLevels = null; bases = null; visual = null; lines = null;
        var callback = release; release = null; callback!(storage);
    }
}
