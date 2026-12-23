namespace PdfLibrary;

internal static partial class PdfTrueTypeOutline
{
    private readonly record struct Component(ushort Flags, double A, double B, double C, double D, int First, int Second);
    private sealed class GlyphFrame(ushort glyph)
    {
        internal readonly ushort Glyph = glyph;
        internal bool Opened, Done, LastComponent, Instructions;
        internal int Cursor, End, Components;
        internal Component Pending;
        internal OwnedGlyphPoints? Shape;
    }

    private static OwnedGlyphPoints Expand(PdfRenderTrueTypeProgram program, ushort glyph,
        IPdfRenderBudget budget, PdfRenderSource source)
    {
        int capacity = (int)Math.Min(program.GlyphCount, Math.Max(1L, (long)budget.MaxResourceDepth + 1));
        long arrayStorage = Storage(capacity, IntPtr.Size) + 256; // Active-frame array and its bounded visitor context.
        budget.Reserve(arrayStorage);
        GlyphFrame?[]? stack = null;
        long frameStorage = 0;
        OwnedGlyphPoints? completed = null;
        Exception? primary = null;
        try
        {
            Charge(budget, 2L * capacity); stack = new GlyphFrame?[capacity];
            int depth = 0; Push(glyph, depth);
            while (depth >= 0)
            {
                budget.Check(); budget.Work(1); var frame = stack[depth]!;
                if (!frame.Opened)
                {
                    var reader = OpenGlyph(program, frame.Glyph, budget, source);
                    if (reader.Cursor == reader.End)
                    {
                        frame.Shape = OwnedGlyphPoints.Create(budget, source);
                        InitializeMetrics(frame.Shape, program, frame.Glyph, 0, 0, budget, source); frame.Done = true;
                    }
                    else
                    {
                        if (reader.End - reader.Cursor < 10) throw reader.Invalid();
                        int contours = reader.Int16();
                        int left = reader.Int16(), bottom = reader.Int16(), right = reader.Int16(), top = reader.Int16();
                        if (left > right || bottom > top) throw reader.Invalid();
                        if (contours >= 0)
                        {
                            frame.Shape = ReadSimple(ref reader, contours, left, bottom, right, top, budget, source);
                            InitializeMetrics(frame.Shape, program, frame.Glyph, frame.Shape.PointCount == 0 ? 0 : left,
                                frame.Shape.PointCount == 0 ? 0 : top, budget, source);
                            frame.Done = true;
                        }
                        else
                        {
                            frame.Shape = OwnedGlyphPoints.Create(budget, source);
                            InitializeMetrics(frame.Shape, program, frame.Glyph, left, top, budget, source);
                            frame.Cursor = reader.Cursor; frame.End = reader.End;
                        }
                    }
                    frame.Opened = true;
                }
                if (frame.Done)
                {
                    if (frame.Shape is { PointCount: 0, MetricsSelected: false } empty && empty.Metrics.Available
                        && (empty.Metrics.XMin != 0 || empty.Metrics.YMax != 0))
                        InitializeMetrics(empty, program, frame.Glyph, 0, 0, budget, source, false);
                    completed = frame.Shape!; frame.Shape = null; stack[depth] = null;
                    frameStorage -= 256; budget.Release(256); depth--;
                    if (depth < 0) { var result = completed; completed = null; return result!; }
                    Exception? appendError = null;
                    try { Append(stack[depth]!.Shape!, completed, stack[depth]!.Pending, program, budget, source); }
                    catch (Exception error) { appendError = error; throw; }
                    finally
                    {
                        try { completed.Dispose(); }
                        catch (Exception cleanup) when (appendError is not null) { appendError.Data["PdfLibrary.CleanupFailed"] = cleanup; }
                        finally { completed = null; }
                    }
                    continue;
                }
                var componentReader = new GlyphReader(program.Bytes.Span, budget, source) { Cursor = frame.Cursor, End = frame.End };
                if (frame.LastComponent)
                {
                    if (frame.Instructions) { int count = componentReader.Word(); componentReader.Skip(count); }
                    frame.Done = true; continue;
                }
                ushort flags = componentReader.Word(), child = componentReader.Word();
                int transforms = flags & 0x00c8;
                if ((flags & 0xe010) != 0 || transforms != 0 && (transforms & (transforms - 1)) != 0
                    || (flags & 0x1800) == 0x1800 || child >= program.GlyphCount) throw componentReader.Invalid();
                if (++frame.Components > 65535 || frame.Components == 1 && (flags & 2) == 0) throw componentReader.Invalid();
                bool words = (flags & 1) != 0, xy = (flags & 2) != 0;
                int first, second;
                if (words)
                {
                    first = xy ? componentReader.Int16() : componentReader.Word();
                    second = xy ? componentReader.Int16() : componentReader.Word();
                }
                else
                {
                    first = xy ? unchecked((sbyte)componentReader.Byte()) : componentReader.Byte();
                    second = xy ? unchecked((sbyte)componentReader.Byte()) : componentReader.Byte();
                }
                double a = 1, b = 0, c = 0, d = 1;
                if (transforms == 8) a = d = componentReader.Int16() / 16384d;
                else if (transforms == 64) { a = componentReader.Int16() / 16384d; d = componentReader.Int16() / 16384d; }
                else if (transforms == 128)
                {
                    a = componentReader.Int16() / 16384d; b = componentReader.Int16() / 16384d;
                    c = componentReader.Int16() / 16384d; d = componentReader.Int16() / 16384d;
                }
                frame.Pending = new(flags, a, b, c, d, first, second);
                frame.Cursor = componentReader.Cursor; frame.LastComponent = (flags & 32) == 0;
                frame.Instructions |= (flags & 0x100) != 0;
                // Replay shared children in their actual order; only the active
                // stack is a cycle, and no source or expanded-glyph cache is held.
                for (int i = 0; i <= depth; i++)
                { budget.Work(1); budget.Check(); if (stack[i]!.Glyph == child) throw componentReader.Invalid(); }
                Push(child, ++depth);
            }
            throw budget.Unsupported("I47-truetype-program", source);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (stack is not null)
            {
                foreach (var frame in stack)
                {
                    if (frame?.Shape is not { } shape) continue;
                    try { shape.Dispose(); }
                    catch (Exception cleanup) when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = cleanup; }
                    frame.Shape = null;
                }
                Array.Clear(stack); stack = null;
            }
            try { completed?.Dispose(); }
            catch (Exception cleanup) when (primary is not null) { primary.Data["PdfLibrary.CleanupFailed"] = cleanup; }
            finally { Release(budget, frameStorage + arrayStorage, primary); }
        }
        void Push(ushort child, int depth)
        {
            if (depth != 0) budget.ResourceInvocation(depth); budget.Check();
            if (depth >= capacity) throw budget.Limit("MaxResourceDepth");
            budget.Reserve(256); frameStorage += 256;
            stack![depth] = new GlyphFrame(child);
        }
    }

    private static void Append(OwnedGlyphPoints parent, OwnedGlyphPoints child, Component component,
        PdfRenderTrueTypeProgram program, IPdfRenderBudget budget, PdfRenderSource source)
    {
        budget.Check(); budget.Work(16);
        double tx, ty;
        if ((component.Flags & 2) != 0)
        {
            tx = component.First; ty = component.Second;
            if ((component.Flags & 0x800) != 0)
            { double x = tx; tx = component.A * x + component.C * ty; ty = component.B * x + component.D * ty; }
            // Neither offset flag means the OpenType-recommended unscaled offset.
            // ROUND_XY_TO_GRID is deliberately not performed by an unhinted reader.
        }
        else
        {
            var p = AttachmentPoint(parent, component.First, program, budget, source);
            var c = AttachmentPoint(child, component.Second, program, budget, source);
            tx = p.X - (component.A * c.X + component.C * c.Y);
            ty = p.Y - (component.B * c.X + component.D * c.Y);
        }
        Finite(tx); Finite(ty);
        budget.GlyphPoints(child.PointCount); // Actual expanded component points, not implied curve points.
        int pointBase = parent.PointCount, contourBase = parent.ContourCount;
        parent.EnsurePoints(checked(pointBase + child.PointCount));
        parent.EnsureContours(checked(contourBase + child.ContourCount));
        for (int i = 0; i < child.PointCount; i++)
        {
            budget.Work(12); budget.Check(); double x = child.X[i], y = child.Y[i];
            parent.X[pointBase + i] = Finite(component.A * x + component.C * y + tx);
            parent.Y[pointBase + i] = Finite(component.B * x + component.D * y + ty);
            parent.Flags[pointBase + i] = child.Flags[i];
        }
        for (int i = 0; i < child.ContourCount; i++)
        { budget.Work(2); budget.Check(); parent.Ends[contourBase + i] = checked(pointBase + child.Ends[i]); }
        parent.PointCount += child.PointCount; parent.ContourCount += child.ContourCount;
        SelectComponentMetrics(parent, child, component, budget);
        // Metric selection follows attachment/placement and copies the child's
        // untransformed quartet. It never changes the PDF's declared widths.
        double Finite(double value)
        { if (!double.IsFinite(value)) throw budget.Unsupported("I47-truetype-transform", source); return value; }
    }

    private sealed class OwnedGlyphPoints(IPdfRenderBudget budget, PdfRenderSource source) : IDisposable
    {
        internal byte[] Flags = [];
        internal double[] X = [], Y = [];
        internal int[] Ends = [];
        internal int PointCount, ContourCount;
        internal EffectiveMetrics Metrics;
        internal bool MetricsSelected;
        private const int HeaderStorage = 384; // Object plus quartet, deferred role facts and profile flags.
        private long pointStorage, contourStorage;
        private bool disposed;
        internal static OwnedGlyphPoints Create(IPdfRenderBudget budget, PdfRenderSource source)
        {
            budget.Reserve(HeaderStorage);
            try { return new(budget, source); }
            catch (Exception error) { Release(budget, HeaderStorage, error); throw; }
        }
        internal void EnsurePoints(int required)
        {
            if (required < 0 || required > 65535) throw budget.Unsupported("I47-truetype-program", source);
            if (required <= Flags.Length) return;
            int capacity = (int)Math.Min(65535, Math.Max(required, Math.Max(4L, 2L * Flags.Length)));
            long bytes = Storage(capacity, 1) + 2 * Storage(capacity, sizeof(double));
            budget.Reserve(bytes); byte[]? flags = null; double[]? x = null, y = null;
            try
            {
                Charge(budget, 6L * capacity); flags = new byte[capacity]; x = new double[capacity]; y = new double[capacity];
                for (int i = 0; i < PointCount; i++)
                { budget.Work(3); budget.Check(); flags[i] = Flags[i]; x[i] = X[i]; y[i] = Y[i]; }
            }
            catch (Exception error)
            {
                if (flags is not null) Array.Clear(flags); if (x is not null) Array.Clear(x); if (y is not null) Array.Clear(y);
                flags = null; x = y = null; Release(budget, bytes, error); throw;
            }
            Array.Clear(Flags); Array.Clear(X); Array.Clear(Y);
            Flags = flags!; X = x!; Y = y!; long old = pointStorage; pointStorage = bytes; budget.Release(old);
        }
        internal void EnsureContours(int required)
        {
            if (required < 0 || required > 65535) throw budget.Unsupported("I47-truetype-program", source);
            if (required <= Ends.Length) return;
            int capacity = (int)Math.Min(65535, Math.Max(required, Math.Max(4L, 2L * Ends.Length)));
            long bytes = Storage(capacity, sizeof(int)); budget.Reserve(bytes); int[]? ends = null;
            try
            {
                Charge(budget, 2L * capacity); ends = new int[capacity];
                for (int i = 0; i < ContourCount; i++) { budget.Work(1); budget.Check(); ends[i] = Ends[i]; }
            }
            catch (Exception error)
            { if (ends is not null) Array.Clear(ends); ends = null; Release(budget, bytes, error); throw; }
            Array.Clear(Ends); Ends = ends!; long old = contourStorage; contourStorage = bytes; budget.Release(old);
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            Array.Clear(Flags); Array.Clear(X); Array.Clear(Y); Array.Clear(Ends);
            Flags = []; X = Y = []; Ends = []; PointCount = ContourCount = 0;
            Metrics = default; MetricsSelected = false;
            long bytes = HeaderStorage + pointStorage + contourStorage; pointStorage = contourStorage = 0; budget.Release(bytes);
        }
    }
}
