using System.Globalization;

namespace OpenNetPdf;

// The braces below are syntax, never PostScript procedure values. Both arms are
// validated while compiling; evaluation receives only bounded forward branches.
internal static class PdfCalculatorCompiler
{
    internal static PdfCalculatorProgram Compile(ReadOnlySpan<byte> source, int maxBytes,
        int maxInstructions, int maxDepth, int maxStack, PatternDataBudget budget,
        Action<long> reserve, Action<long> release)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxInstructions);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxStack);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release);
        budget.Checkpoint();
        if (source.Length > maxBytes) throw budget.Limit("MaxCalculatorProgramBytes");
        if (maxDepth > Array.MaxLength) throw budget.Limit("MaxCalculatorDepth");
        reserve(128); Compilation? compilation = null;
        try
        {
            budget.Charge(); compilation = new(maxInstructions, maxDepth, budget, reserve, release);
            compilation.Initialize(); var reader = new Reader(source, budget);
            if (reader.Next().Kind != TokenKind.Open) throw budget.Invalid("calculator");
            compilation.Push(new(-1, -1, true));
            while (true)
            {
                Token token = reader.Next(); budget.Charge();
                if (token.Kind == TokenKind.End) throw budget.Invalid("calculator");
                if (token.Kind == TokenKind.Open)
                {
                    int jump = compilation.Emit(new(PdfCalculatorOp.JumpIfFalse));
                    compilation.Push(new(jump, -1, false));
                }
                else if (token.Kind == TokenKind.Close)
                {
                    var frame = compilation.Pop();
                    Token following = reader.Next();
                    if (frame.Root)
                    {
                        if (following.Kind != TokenKind.End) throw budget.Invalid("calculator");
                        return compilation.Finish(maxStack);
                    }
                    if (frame.EndJump >= 0)
                    {
                        if (!reader.Is(following, "ifelse"u8)) throw budget.Invalid("calculator");
                        compilation.Patch(frame.EndJump);
                    }
                    else if (reader.Is(following, "if"u8)) compilation.Patch(frame.FalseJump);
                    else if (following.Kind == TokenKind.Open)
                    {
                        int endJump = compilation.Emit(new(PdfCalculatorOp.Jump));
                        compilation.Patch(frame.FalseJump);
                        compilation.Push(new(-1, endJump, false));
                    }
                    else throw budget.Invalid("calculator");
                }
                else if (token.Kind == TokenKind.Word)
                {
                    var bytes = source.Slice(token.Start, token.Length);
                    if (bytes[0] is >= (byte)'0' and <= (byte)'9' or (byte)'+' or (byte)'-' or (byte)'.')
                        compilation.Emit(Number(bytes, budget, reserve, release));
                    else if (reader.Is(token, "true"u8)) compilation.Emit(new(PdfCalculatorOp.Boolean, Argument: 1));
                    else if (reader.Is(token, "false"u8)) compilation.Emit(new(PdfCalculatorOp.Boolean));
                    else if (reader.Is(token, "if"u8) || reader.Is(token, "ifelse"u8)) throw budget.Invalid("calculator");
                    else compilation.Emit(new(Operator(bytes, budget)));
                }
                else throw Unsupported(budget, "I48-calculator-syntax");
            }
        }
        finally { compilation?.Dispose(); compilation = null; release(128); }
    }

    private static PdfCalculatorInstruction Number(ReadOnlySpan<byte> bytes, PatternDataBudget budget,
        Action<long> reserve, Action<long> release)
    {
        budget.Charge(8L * bytes.Length + 16); int at = 0, digits = 0; bool real = false;
        if (bytes[at] is (byte)'+' or (byte)'-') at++;
        for (; at < bytes.Length; at++)
        {
            byte value = bytes[at];
            if (value is >= (byte)'0' and <= (byte)'9') digits++;
            else if (value == '.' && !real) real = true;
            else throw budget.Invalid("calculator");
        }
        if (digits == 0) throw budget.Invalid("calculator");
        // Bound conversion scratch conservatively as well as the borrowed token;
        // no numeric spelling is materialized as a retained string.
        long scratch = 4096L + 4L * bytes.Length; reserve(scratch);
        try
        {
            if (!real)
            {
                // An oversized integer spelling is not silently changed into a real.
                if (!int.TryParse(bytes, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int integer))
                    throw Unsupported(budget, "I48-function-numeric-profile");
                return new(PdfCalculatorOp.Integer, Argument: integer);
            }
            if (!double.TryParse(bytes, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out double number) || !double.IsFinite(number))
                throw Unsupported(budget, "I48-function-numeric-profile");
            return new(PdfCalculatorOp.Real, number);
        }
        finally { release(scratch); }
    }

    private static PdfCalculatorOp Operator(ReadOnlySpan<byte> name, PatternDataBudget budget)
    {
        // Fixed closed vocabulary; no identifier/string allocation or global map.
        budget.Charge(512);
        if (name.SequenceEqual("abs"u8)) return PdfCalculatorOp.Abs;
        if (name.SequenceEqual("add"u8)) return PdfCalculatorOp.Add;
        if (name.SequenceEqual("atan"u8)) return PdfCalculatorOp.Atan;
        if (name.SequenceEqual("ceiling"u8)) return PdfCalculatorOp.Ceiling;
        if (name.SequenceEqual("cos"u8)) return PdfCalculatorOp.Cos;
        if (name.SequenceEqual("cvi"u8)) return PdfCalculatorOp.Cvi;
        if (name.SequenceEqual("cvr"u8)) return PdfCalculatorOp.Cvr;
        if (name.SequenceEqual("div"u8)) return PdfCalculatorOp.Div;
        if (name.SequenceEqual("exp"u8)) return PdfCalculatorOp.Exp;
        if (name.SequenceEqual("floor"u8)) return PdfCalculatorOp.Floor;
        if (name.SequenceEqual("idiv"u8)) return PdfCalculatorOp.Idiv;
        if (name.SequenceEqual("ln"u8)) return PdfCalculatorOp.Ln;
        if (name.SequenceEqual("log"u8)) return PdfCalculatorOp.Log;
        if (name.SequenceEqual("mod"u8)) return PdfCalculatorOp.Mod;
        if (name.SequenceEqual("mul"u8)) return PdfCalculatorOp.Mul;
        if (name.SequenceEqual("neg"u8)) return PdfCalculatorOp.Neg;
        if (name.SequenceEqual("round"u8)) return PdfCalculatorOp.Round;
        if (name.SequenceEqual("sin"u8)) return PdfCalculatorOp.Sin;
        if (name.SequenceEqual("sqrt"u8)) return PdfCalculatorOp.Sqrt;
        if (name.SequenceEqual("sub"u8)) return PdfCalculatorOp.Sub;
        if (name.SequenceEqual("truncate"u8)) return PdfCalculatorOp.Truncate;
        if (name.SequenceEqual("and"u8)) return PdfCalculatorOp.And;
        if (name.SequenceEqual("bitshift"u8)) return PdfCalculatorOp.Bitshift;
        if (name.SequenceEqual("eq"u8)) return PdfCalculatorOp.Eq;
        if (name.SequenceEqual("ge"u8)) return PdfCalculatorOp.Ge;
        if (name.SequenceEqual("gt"u8)) return PdfCalculatorOp.Gt;
        if (name.SequenceEqual("le"u8)) return PdfCalculatorOp.Le;
        if (name.SequenceEqual("lt"u8)) return PdfCalculatorOp.Lt;
        if (name.SequenceEqual("ne"u8)) return PdfCalculatorOp.Ne;
        if (name.SequenceEqual("not"u8)) return PdfCalculatorOp.Not;
        if (name.SequenceEqual("or"u8)) return PdfCalculatorOp.Or;
        if (name.SequenceEqual("xor"u8)) return PdfCalculatorOp.Xor;
        if (name.SequenceEqual("copy"u8)) return PdfCalculatorOp.Copy;
        if (name.SequenceEqual("dup"u8)) return PdfCalculatorOp.Dup;
        if (name.SequenceEqual("exch"u8)) return PdfCalculatorOp.Exch;
        if (name.SequenceEqual("index"u8)) return PdfCalculatorOp.Index;
        if (name.SequenceEqual("pop"u8)) return PdfCalculatorOp.Pop;
        if (name.SequenceEqual("roll"u8)) return PdfCalculatorOp.Roll;
        throw Unsupported(budget, "I48-calculator-operator");
    }

    private static Exception Unsupported(PatternDataBudget budget, string reason)
    {
        var error = budget.Unsupported("calculator");
        error.Data["PdfLibrary.CalculatorReason"] = reason; return error;
    }

    private enum TokenKind { End, Open, Close, Word, Other }
    private readonly record struct Token(TokenKind Kind, int Start = 0, int Length = 0);
    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> source;
        private readonly PatternDataBudget budget;
        private int position;
        internal Reader(ReadOnlySpan<byte> source, PatternDataBudget budget)
        { this.source = source; this.budget = budget; }
        internal bool Is(Token token, ReadOnlySpan<byte> expected)
        { budget.Charge(expected.Length); return token.Kind == TokenKind.Word && source.Slice(token.Start, token.Length).SequenceEqual(expected); }
        internal Token Next()
        {
            while (position < source.Length)
            {
                budget.Charge(); byte value = source[position];
                if (White(value)) { position++; continue; }
                if (value != '%') break;
                do { budget.Charge(); position++; }
                while (position < source.Length && source[position] is not (byte)'\r' and not (byte)'\n');
            }
            if (position == source.Length) return new(TokenKind.End);
            byte first = source[position]; int start = position++;
            if (first == '{') return new(TokenKind.Open);
            if (first == '}') return new(TokenKind.Close);
            if (Delimiter(first)) return new(TokenKind.Other);
            while (position < source.Length && !White(source[position]) && !Delimiter(source[position]))
            { budget.Charge(); position++; }
            return new(TokenKind.Word, start, position - start);
        }
        private static bool White(byte value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool Delimiter(byte value) => value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>'
            or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    }

    private readonly record struct Frame(int FalseJump, int EndJump, bool Root);
    private sealed class Compilation(int maximum, int depth, PatternDataBudget budget,
        Action<long> reserve, Action<long> release) : IDisposable
    {
        private PdfCalculatorInstruction[] instructions = [];
        private Frame[] frames = [];
        private int count, frameCount;
        private long storage, frameStorage;
        internal void Initialize()
        {
            long bytes = 64L + 32L * depth; reserve(bytes); frameStorage = bytes;
            budget.Charge(2L * depth); frames = new Frame[depth];
            Grow();
        }
        internal void Push(Frame frame)
        {
            budget.Charge(); if (frameCount == frames.Length) throw budget.Limit("MaxCalculatorDepth");
            frames[frameCount++] = frame;
        }
        internal Frame Pop()
        {
            budget.Charge(); if (frameCount == 0) throw budget.Invalid("calculator");
            var frame = frames[--frameCount]; frames[frameCount] = default; return frame;
        }
        internal int Emit(PdfCalculatorInstruction instruction)
        {
            budget.Charge(); if (count == maximum) throw budget.Limit("MaxCalculatorInstructions");
            if (count == instructions.Length) Grow();
            int index = count++; instructions[index] = instruction; return index;
        }
        internal void Patch(int index)
        { budget.Charge(); instructions[index] = instructions[index] with { Argument = count }; }
        private void Grow()
        {
            int capacity = (int)Math.Min(Math.Min(maximum, Array.MaxLength), Math.Max(4L, 2L * instructions.Length));
            if (capacity <= instructions.Length) throw budget.Limit("MaxCalculatorInstructions");
            long bytes = 64L + 24L * capacity; reserve(bytes);
            PdfCalculatorInstruction[]? candidate = null; bool published = false;
            try
            {
                // Prepay allocation, copies and the eventual entire-array clear.
                // Cleanup/retirement never consumes work or checks cancellation.
                budget.Charge(2L * capacity); candidate = new PdfCalculatorInstruction[capacity];
                for (int at = 0; at < count; at += 1024)
                {
                    int length = Math.Min(1024, count - at); budget.Charge(length);
                    instructions.AsSpan(at, length).CopyTo(candidate.AsSpan(at, length));
                }
                var prior = instructions; long old = storage;
                instructions = candidate; candidate = null; storage = bytes; published = true;
                Array.Clear(prior); if (old != 0) release(old);
            }
            finally { if (!published) { if (candidate is not null) Array.Clear(candidate); candidate = null; release(bytes); } }
        }
        internal PdfCalculatorProgram Finish(int stackLimit)
        {
            budget.Checkpoint(); reserve(64); bool delivered = false;
            try
            {
                budget.Charge(); var program = new PdfCalculatorProgram(instructions, count, stackLimit, checked(storage + 64));
                instructions = []; storage = 0; delivered = true; return program;
            }
            finally { if (!delivered) release(64); }
        }
        public void Dispose()
        {
            Array.Clear(instructions); instructions = []; if (storage != 0) { release(storage); storage = 0; }
            Array.Clear(frames); frames = []; if (frameStorage != 0) { release(frameStorage); frameStorage = 0; }
        }
    }
}
