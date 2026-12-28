using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

internal static partial class PdfTrueTypeOutline
{
    // The guarded Core caller lends only validated font bytes. Original contour
    // points survive component assembly; implied points are made only at emission.
    internal static PdfRenderGlyphOutline Read(PdfRenderTrueTypeProgram program, ushort glyphId,
        IPdfRenderBudget budget, PdfRenderSource source)
    {
        budget.Check(); budget.Work(16);
        ValidateProgram(program, glyphId, budget, source);
        OwnedGlyphPoints? points = null;
        PdfRenderPathSegment[]? segments = null;
        long outputStorage = 0, temporary = 0;
        Exception? primary = null;
        try
        {
            budget.Reserve(256); temporary = 256; // Both bounded contour visitor closures.
            points = Expand(program, glyphId, budget, source);
            NormalizePenOrigin(points, budget, source);
            int count = 0;
            Walk(points, budget, true, _ => count++);
            long required = (count == 0 ? 0 : Storage(count, Unsafe.SizeOf<PdfRenderPathSegment>())) + 128;
            budget.Check(); budget.Reserve(required); outputStorage = required;
            Charge(budget, 2L * count); budget.Check(); segments = count == 0 ? [] : new PdfRenderPathSegment[count];
            int written = 0;
            Walk(points, budget, false, segment => segments![written++] = segment);
            budget.Check();
            points.Dispose(); points = null;
            var result = new PdfRenderGlyphOutline(segments, outputStorage, budget);
            segments = null; outputStorage = 0;
            return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (segments is not null) Array.Clear(segments);
            segments = null;
            try { points?.Dispose(); }
            catch (Exception cleanup) when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = cleanup; }
            finally
            {
                try { Release(budget, outputStorage, primary); }
                finally { Release(budget, temporary, primary); }
            }
        }
    }

    private static void ValidateProgram(PdfRenderTrueTypeProgram program, ushort glyphId,
        IPdfRenderBudget budget, PdfRenderSource source)
    {
        var reader = new GlyphReader(program.Bytes.Span, budget, source);
        int stride = program.LongLoca ? 4 : 2;
        if (program.UnitsPerEm is < 16 or > 16384 || program.GlyphCount is < 1 or > 65535
            || glyphId >= program.GlyphCount || !reader.Range(program.GlyfOffset, program.GlyfLength)
            || !reader.Range(program.LocaOffset, program.LocaLength)
            || (long)(program.GlyphCount + 1) * stride > program.LocaLength) throw reader.Invalid();
    }

    private static GlyphReader OpenGlyph(PdfRenderTrueTypeProgram program, ushort glyphId,
        IPdfRenderBudget budget, PdfRenderSource source)
    {
        var reader = new GlyphReader(program.Bytes.Span, budget, source);
        if (glyphId >= program.GlyphCount) throw reader.Invalid();
        int stride = program.LongLoca ? 4 : 2, location = program.LocaOffset + glyphId * stride;
        uint begin = program.LongLoca ? reader.UInt32(location) : 2u * reader.UInt16(location);
        uint end = program.LongLoca ? reader.UInt32(location + stride) : 2u * reader.UInt16(location + stride);
        if (begin > end || end > (uint)program.GlyfLength) throw reader.Invalid();
        reader.Cursor = program.GlyfOffset + (int)begin; reader.End = program.GlyfOffset + (int)end;
        return reader;
    }

    private static OwnedGlyphPoints ReadSimple(ref GlyphReader reader, int contours,
        int minimumX, int minimumY, int maximumX, int maximumY, IPdfRenderBudget budget, PdfRenderSource source)
    {
        var result = OwnedGlyphPoints.Create(budget, source);
        try
        {
            if (contours == 0 && reader.Cursor == reader.End) return result;
            if (2L * contours + 2 > reader.End - reader.Cursor) throw reader.Invalid();
            result.EnsureContours(contours);
            int previous = -1;
            for (int i = 0; i < contours; i++)
            {
                reader.Step(1); int point = reader.Word();
                if (point <= previous || point == 65535) throw reader.Invalid();
                result.Ends[i] = previous = point;
            }
            result.ContourCount = contours;
            int count = previous + 1;
            int instructions = reader.Word(); reader.Skip(instructions); // Never execute bytecode.
            budget.GlyphPoints(count); budget.Check();
            result.EnsurePoints(count); result.PointCount = count;
            int at = 0;
            while (at < count)
            {
                byte flag = reader.Byte();
                if ((flag & 0x80) != 0) throw reader.Invalid();
                int repeat = (flag & 8) == 0 ? 0 : reader.Byte();
                if (repeat >= count - at) throw reader.Invalid();
                for (int i = 0; i <= repeat; i++) { reader.Step(1); result.Flags[at++] = flag; }
            }
            if (count != 0)
            {
                ReadAxis(ref reader, result.Flags, result.X, count, 2, 16, minimumX, maximumX);
                ReadAxis(ref reader, result.Flags, result.Y, count, 4, 32, minimumY, maximumY);
            }
            return result;
        }
        catch (Exception error)
        {
            try { result.Dispose(); }
            catch (Exception cleanup) { error.Data["PdfLibrary.CleanupFailed"] = cleanup; }
            throw;
        }
    }

    private static void Release(IPdfRenderBudget budget, long bytes, Exception? primary)
    {
        if (bytes == 0) return;
        try { budget.Release(bytes); }
        catch (Exception cleanup) when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = cleanup; }
    }

    private static void Charge(IPdfRenderBudget budget, long amount)
    {
        while (amount > 0)
        { budget.Check(); long part = Math.Min(1024, amount); budget.Work(part); amount -= part; }
    }

    private static long Storage(int count, int size) => checked((64L + (long)count * size + 7) & ~7L);

    private static void ReadAxis(ref GlyphReader reader, byte[] flags, double[] values, int count, int shortBit, int sameBit,
        int expectedMinimum, int expectedMaximum)
    {
        int value = 0, minimum = int.MaxValue, maximum = int.MinValue;
        for (int i = 0; i < count; i++)
        {
            reader.Step(1); int delta = 0; byte flag = flags[i];
            if ((flag & shortBit) != 0) { delta = reader.Byte(); if ((flag & sameBit) == 0) delta = -delta; }
            else if ((flag & sameBit) == 0) delta = reader.Int16();
            long next = (long)value + delta;
            // The admitted validator compares every actual extremum to the
            // signed-16-bit glyf box, so a point outside that range is inconsistent.
            if (next is < short.MinValue or > short.MaxValue) throw reader.Invalid();
            value = (int)next; values[i] = value;
            minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
        }
        if (minimum != expectedMinimum || maximum != expectedMaximum) throw reader.Invalid();
    }

    private static void Walk(OwnedGlyphPoints points, IPdfRenderBudget budget,
        bool chargeImplied, Action<PdfRenderPathSegment> emit)
    {
        int first = 0;
        for (int contour = 0; contour < points.ContourCount; contour++)
        {
            int last = points.Ends[contour];
            budget.Work(1); budget.Check(); int index = first, remaining = last - first + 1;
            PdfRenderPoint start;
            if (On(first)) { start = Point(first); index++; remaining--; }
            else if (On(last)) { start = Point(last); remaining--; }
            else start = Midpoint(Point(last), Point(first));
            Output(new(PdfRenderPathVerb.Move, start));
            while (remaining > 0)
            {
                budget.Work(1); budget.Check();
                int current = index; Advance(); remaining--;
                if (On(current)) Output(new(PdfRenderPathVerb.Line, Point(current)));
                else
                {
                    PdfRenderPoint end;
                    if (remaining == 0) end = start;
                    else if (On(index)) { end = Point(index); Advance(); remaining--; }
                    else end = Midpoint(Point(current), Point(index));
                    Output(new(PdfRenderPathVerb.Quadratic, end, Point(current)));
                }
            }
            Output(new(PdfRenderPathVerb.Close, start)); first = last + 1;
            void Advance() { budget.Work(1); if (++index > last) index = first; }
        }
        bool On(int index) { budget.Work(1); return (points.Flags[index] & 1) != 0; }
        PdfRenderPoint Point(int index) { budget.Work(2); return new(points.X[index], points.Y[index]); }
        PdfRenderPoint Midpoint(PdfRenderPoint a, PdfRenderPoint b)
        {
            budget.Work(4); if (chargeImplied) budget.GlyphPoints(1);
            return new(a.X / 2 + b.X / 2, a.Y / 2 + b.Y / 2);
        }
        void Output(PdfRenderPathSegment segment) { budget.Work(1); emit(segment); }
    }

    private ref struct GlyphReader
    {
        private readonly ReadOnlySpan<byte> data;
        private readonly IPdfRenderBudget budget;
        private readonly PdfRenderSource source;
        internal int Cursor, End;
        private int untilCheck;
        internal GlyphReader(ReadOnlySpan<byte> data, IPdfRenderBudget budget, PdfRenderSource source)
        { this.data = data; this.budget = budget; this.source = source; Cursor = End = 0; untilCheck = 1024; }
        internal bool Range(int offset, int length) => offset >= 0 && length >= 0 && offset <= data.Length && length <= data.Length - offset;
        internal PdfException Invalid() => budget.Unsupported("I47-truetype-program", source);
        internal void Step(int amount)
        {
            if (amount > untilCheck) { budget.Check(); untilCheck = 1024; }
            budget.Work(amount); untilCheck -= amount;
            if (untilCheck == 0) { budget.Check(); untilCheck = 1024; }
        }
        internal ushort UInt16(int offset)
        { Step(2); if (!Range(offset, 2)) throw Invalid(); return BinaryPrimitives.ReadUInt16BigEndian(data.Slice(offset, 2)); }
        internal uint UInt32(int offset)
        { Step(4); if (!Range(offset, 4)) throw Invalid(); return BinaryPrimitives.ReadUInt32BigEndian(data.Slice(offset, 4)); }
        internal byte Byte() { Step(1); if (Cursor >= End) throw Invalid(); return data[Cursor++]; }
        internal ushort Word() { if (Cursor > End - 2) throw Invalid(); ushort value = UInt16(Cursor); Cursor += 2; return value; }
        internal short Int16() => unchecked((short)Word());
        internal void Skip(int count)
        {
            if (count < 0 || count > End - Cursor) throw Invalid();
            for (int i = 0; i < count; i += 1024) { budget.Check(); Step(Math.Min(1024, count - i)); }
            Cursor += count;
        }
    }
}
