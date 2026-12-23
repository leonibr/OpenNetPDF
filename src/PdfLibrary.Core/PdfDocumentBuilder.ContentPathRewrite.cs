namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct PathTokenSpan(int Start, int End);
    private readonly record struct PathEditMatrix(double A, double B, double C, double D, double E, double F)
    {
        internal static PathEditMatrix Identity => new(1, 0, 0, 1, 0, 0);
        internal PdfTextPoint Point(double x, double y) => new(A * x + C * y + E, B * x + D * y + F);
        // Native cm applies the new local matrix before the existing outer CTM.
        internal PathEditMatrix Then(PathEditMatrix outer) => new(
            outer.A * A + outer.C * B, outer.B * A + outer.D * B,
            outer.A * C + outer.C * D, outer.B * C + outer.D * D,
            outer.A * E + outer.C * F + outer.E, outer.B * E + outer.D * F + outer.F);
        internal bool ValidatePoint(decimal x, decimal y)
        {
            var point = Point((double)x, (double)y);
            return double.IsFinite(point.X) && double.IsFinite(point.Y);
        }
    }

    private sealed record RootPathInvocation(byte[] Program, PathTokenSpan[] Construction,
        int PaintStart, int PaintEnd, string Paint, bool Clip, PathEditMatrix Matrix);

    private PathEditMatrix ReadRootPathFinalMatrix(ContentInventoryContext context, CopiedPdfPage copied)
    {
        RootPathInvocation? invocation = ReadRootPathInvocation(context, copied, -1, 0);
        var result = invocation.Matrix;
        long storage = checked(128L + ImportArrayStorage(invocation.Program.Length, 1)
            + ImportArrayStorage(invocation.Construction.Length, 8));
        invocation = null;
        context.Storage(-storage);
        return result;
    }

    private RootPathInvocation ReadRootPathInvocation(ContentInventoryContext context,
        CopiedPdfPage copied, int selectedOrdinal, int initialOrdinal, PathEditMatrix? inheritedMatrix = null)
    {
        var program = ReadContentInventoryProgram(context, copied.Contents);
        using var tokens = new ContentInventoryTokens(context, program);
        context.Storage(192);
        var operands = new List<CopiedPdfValue>();
        var construction = new List<PathTokenSpan>();
        var graphics = new List<PathEditMatrix>();
        var matrix = inheritedMatrix ?? PathEditMatrix.Identity;
        int ordinal = initialOrdinal, operandStart = -1;
        bool path = false, clip = false;
        try
        {
            while (true)
            {
                var token = tokens.Next();
                if (token.Text.Length == 0) break;
                if (tokens.IsValue(token))
                {
                    if (operandStart < 0) operandStart = checked((int)token.Offset);
                    context.Grow(operands, operands.Count + 1); operands.Add(tokens.Read(token)); continue;
                }
                context.Command(); int current = ordinal++;
                bool paint = token.Text is "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*";
                if (current == selectedOrdinal && !paint) throw context.Malformed();
                switch (token.Text)
                {
                    case "q":
                        Arity(0); context.Grow(graphics, graphics.Count + 1); graphics.Add(matrix); break;
                    case "Q":
                        Arity(0); if (graphics.Count == 0) throw context.Malformed();
                        matrix = graphics[^1]; graphics.RemoveAt(graphics.Count - 1); break;
                    case "cm":
                        Arity(6); context.Work(48);
                        matrix = new PathEditMatrix(Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)).Then(matrix);
                        if (!double.IsFinite(matrix.A) || !double.IsFinite(matrix.B) || !double.IsFinite(matrix.C)
                            || !double.IsFinite(matrix.D) || !double.IsFinite(matrix.E) || !double.IsFinite(matrix.F))
                            throw context.Unsupported();
                        break;
                    case "m": case "re":
                        Numbers(token.Text == "m" ? 2 : 4);
                        context.Segment(token.Text == "m" ? 1 : 5); path = true; Construction(checked((int)token.Offset)); break;
                    case "l": case "c": case "v": case "y":
                        Numbers(token.Text == "l" ? 2 : token.Text == "c" ? 6 : 4);
                        if (!path) throw context.Malformed(); context.Segment(); Construction(checked((int)token.Offset)); break;
                    case "h":
                        Arity(0); if (!path) throw context.Malformed(); context.Segment(); Construction(checked((int)token.Offset)); break;
                    case "W": case "W*": Arity(0); clip = true; break;
                    case "n": Arity(0); path = clip = false; construction.Clear(); break;
                    default:
                        if (paint)
                        {
                            Arity(0);
                            if (token.Text is "s" or "b" or "b*")
                            { if (!path) throw context.Malformed(); context.Segment(); }
                            if (current == selectedOrdinal)
                            {
                                if (!path) throw context.Malformed();
                                return Result(checked((int)token.Offset), tokens.Position, token.Text);
                            }
                            path = clip = false; construction.Clear();
                        }
                        // Other admitted state operators remain outside the
                        // construction spans, including colors, widths and text.
                        break;
                }
                operands.Clear(); operandStart = -1;
            }
            if (operands.Count != 0 || graphics.Count != 0 || path || clip) throw context.Malformed();
            if (selectedOrdinal < 0) return Result(program.Length, program.Length, string.Empty);
            throw new InvalidOperationException("The selected root path painting occurrence no longer exists.");
        }
        finally
        {
            long storage = checked(192L
                + (operands.Capacity == 0 ? 0 : ImportArrayStorage(operands.Capacity, IntPtr.Size))
                + (construction.Capacity == 0 ? 0 : ImportArrayStorage(construction.Capacity, 8))
                + (graphics.Capacity == 0 ? 0 : ImportArrayStorage(graphics.Capacity, 48)));
            operands.Clear(); construction.Clear(); graphics.Clear();
            // Clear values before releasing the paid list backing storage.
            operands = null!; construction = null!; graphics = null!;
            context.Storage(-storage);
        }

        void Arity(int count) { context.Work(); if (operands.Count != count) throw context.Malformed(); }
        double Number(int index)
        {
            context.Work(); var value = operands[index];
            return value.Kind == CopiedPdfKind.Number && double.IsFinite(value.Real) ? value.Real : throw context.Malformed();
        }
        void Numbers(int count)
        {
            Arity(count);
            for (var i = 0; i < count; i++) _ = Number(i);
        }
        void Construction(int tokenStart)
        {
            context.Grow(construction, construction.Count + 1);
            construction.Add(new(operandStart >= 0 ? operandStart : tokenStart, tokens.Position));
        }
        RootPathInvocation Result(int start, int end, string paint)
        {
            context.Storage(checked(128L + ImportArrayStorage(construction.Count, 8)));
            context.Work(construction.Count); var spans = new PathTokenSpan[construction.Count];
            for (var i = 0; i < spans.Length; i++) { context.Work(); spans[i] = construction[i]; }
            // Keep a static operator literal, rather than a lexer-owned token
            // string whose temporary storage is released with the lexer.
            context.Work(10);
            var stablePaint = paint switch
            {
                "S" => "S", "s" => "s", "f" => "f", "F" => "F", "f*" => "f*",
                "B" => "B", "B*" => "B*", "b" => "b", "b*" => "b*", _ => string.Empty
            };
            context.Operation.Check(); return new(program, spans, start, end, stablePaint, clip, matrix);
        }
    }
}
