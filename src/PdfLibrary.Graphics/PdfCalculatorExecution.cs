namespace PdfLibrary;

// Executes Core's closed, forward-branch instruction stream. No source parsing,
// procedure objects, external effects, retained operands or independent budgets.
internal sealed class PdfCalculatorExecution : IDisposable
{
    private readonly IPdfRenderBudget budget;
    private Value[] values = [];
    private Execution? execution;
    private long storage;
    private bool disposed;
    private PdfCalculatorExecution(IPdfRenderBudget budget) { this.budget = budget; }
    internal static PdfCalculatorExecution Create(IPdfRenderBudget budget)
    {
        budget.Reserve(256);
        try { budget.Work(1); return new(budget); }
        catch { budget.Release(256); throw; }
    }
    private enum Kind { Integer, Real, Boolean }
    private readonly record struct Value(Kind Kind, double Number, int Integer)
    {
        internal static Value Int(int value) => new(Kind.Integer, value, value);
        internal static Value Real(double value) => new(Kind.Real, value, 0);
        internal static Value Bool(bool value) => new(Kind.Boolean, 0, value ? 1 : 0);
    }

    internal void Evaluate(PdfCalculatorProgram program, ReadOnlySpan<double> input,
        Span<double> output, PdfRenderSource source)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (program.StackLimit > values.Length)
        {
            long nextStorage = checked(128L + 32L * program.StackLimit);
            budget.Reserve(nextStorage); Value[]? next = null; bool transferred = false;
            try
            {
                budget.Work(2L * program.StackLimit); next = new Value[program.StackLimit];
                var nextExecution = new Execution(next, budget);
                Array.Clear(values); budget.Release(storage);
                values = next; execution = nextExecution; storage = nextStorage; transferred = true;
            }
            finally { if (!transferred) { if (next is not null) Array.Clear(next); budget.Release(nextStorage); } }
        }
        try { execution!.Run(program, input, output, source); }
        finally { execution!.Clear(); }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; Array.Clear(values); values = []; execution = null;
        budget.Release(storage + 256); storage = 0;
    }

    private sealed class Execution(Value[] stack, IPdfRenderBudget budget)
    {
        private int count, highWater, stackLimit;
        private PdfRenderSource source;
        internal void Clear() { Array.Clear(stack, 0, highWater); count = highWater = 0; source = default; }
        private PdfException Invalid(string reason)
        {
            var template = budget.Unsupported(reason, source);
            var error = new PdfException("MalformedInput", template.Operation,
                featureId: "PDF-015", sourceOffset: source.Offset);
            foreach (System.Collections.DictionaryEntry fact in template.Data) error.Data[fact.Key] = fact.Value;
            return error;
        }
        private double Finite(double value) => double.IsFinite(value) ? value
            : throw budget.Unsupported("I48-function-numeric-profile", source);
        private Value Pop()
        {
            if (count == 0) throw Invalid("CalculatorStackUnderflow");
            Value value = stack[--count]; stack[count] = default; return value;
        }
        private void Push(Value value)
        {
            if (count == stackLimit) throw budget.Limit("MaxCalculatorStack");
            if (count == highWater) { budget.Work(1); highWater++; }
            stack[count++] = value;
        }
        private double Number(Value value) => value.Kind != Kind.Boolean ? value.Number
            : throw Invalid("CalculatorOperandType");
        private int Integer(Value value) => value.Kind == Kind.Integer ? value.Integer
            : throw Invalid("CalculatorOperandType");
        private bool Boolean(Value value) => value.Kind == Kind.Boolean ? value.Integer != 0
            : throw Invalid("CalculatorOperandType");
        private void Real(double value) => Push(Value.Real(Finite(value)));
        private void Arithmetic(PdfCalculatorOp op)
        {
            Value right = Pop(), left = Pop(); double a = Number(left), b = Number(right);
            if (left.Kind == Kind.Integer && right.Kind == Kind.Integer)
            {
                long exact = op switch {
                    PdfCalculatorOp.Add => (long)left.Integer + right.Integer,
                    PdfCalculatorOp.Sub => (long)left.Integer - right.Integer,
                    _ => (long)left.Integer * right.Integer
                };
                if (exact >= int.MinValue && exact <= int.MaxValue) { Push(Value.Int((int)exact)); return; }
            }
            Real(op switch { PdfCalculatorOp.Add => a + b, PdfCalculatorOp.Sub => a - b, _ => a * b });
        }
        private void Logical(PdfCalculatorOp op)
        {
            Value right = Pop(), left = Pop();
            if (left.Kind == Kind.Boolean && right.Kind == Kind.Boolean)
            {
                bool a = left.Integer != 0, b = right.Integer != 0;
                Push(Value.Bool(op switch { PdfCalculatorOp.And => a & b, PdfCalculatorOp.Or => a | b, _ => a ^ b }));
            }
            else
            {
                int a = Integer(left), b = Integer(right);
                Push(Value.Int(op switch { PdfCalculatorOp.And => a & b, PdfCalculatorOp.Or => a | b, _ => a ^ b }));
            }
        }
        private void Reverse(int start, int length)
        {
            for (int left = start, right = start + length - 1; left < right; left++, right--)
            { budget.Work(1); (stack[left], stack[right]) = (stack[right], stack[left]); }
        }
        internal void Run(PdfCalculatorProgram program, ReadOnlySpan<double> input, Span<double> output, PdfRenderSource origin)
        {
            source = origin; stackLimit = program.StackLimit;
            foreach (double value in input) { budget.Work(1); Real(value); }
            int cursor = 0;
            while (cursor < program.Count)
            {
                budget.Work(32); var instruction = program.Instructions[cursor++];
                switch (instruction.Op)
                {
                    case PdfCalculatorOp.Integer: Push(Value.Int(instruction.Argument)); break;
                    case PdfCalculatorOp.Real: Real(instruction.Number); break;
                    case PdfCalculatorOp.Boolean: Push(Value.Bool(instruction.Argument != 0)); break;
                    case PdfCalculatorOp.JumpIfFalse:
                        if (!Boolean(Pop())) cursor = Target(instruction.Argument); break;
                    case PdfCalculatorOp.Jump: cursor = Target(instruction.Argument); break;
                    case PdfCalculatorOp.Add: case PdfCalculatorOp.Sub: case PdfCalculatorOp.Mul:
                        Arithmetic(instruction.Op); break;
                    case PdfCalculatorOp.Abs: case PdfCalculatorOp.Neg:
                    {
                        Value value = Pop(); double number = Number(value);
                        if (value.Kind == Kind.Integer && value.Integer != int.MinValue)
                            Push(Value.Int(instruction.Op == PdfCalculatorOp.Abs ? Math.Abs(value.Integer) : -value.Integer));
                        else Real(instruction.Op == PdfCalculatorOp.Abs ? Math.Abs(number) : -number);
                        break;
                    }
                    case PdfCalculatorOp.Ceiling: case PdfCalculatorOp.Floor:
                    case PdfCalculatorOp.Round: case PdfCalculatorOp.Truncate:
                    {
                        Value value = Pop(); double number = Number(value);
                        if (value.Kind == Kind.Integer) { Push(value); break; }
                        double lower = Math.Floor(number);
                        Real(instruction.Op switch {
                            PdfCalculatorOp.Ceiling => Math.Ceiling(number), PdfCalculatorOp.Floor => lower,
                            PdfCalculatorOp.Truncate => Math.Truncate(number),
                            _ => number - lower >= .5 ? lower + 1 : lower
                        }); break;
                    }
                    case PdfCalculatorOp.Cvi:
                    {
                        double number = Math.Truncate(Number(Pop()));
                        if (number < int.MinValue || number > int.MaxValue)
                            throw budget.Unsupported("I48-function-numeric-profile", source);
                        Push(Value.Int((int)number)); break;
                    }
                    case PdfCalculatorOp.Cvr: Real(Number(Pop())); break;
                    case PdfCalculatorOp.Div:
                    {
                        double denominator = Number(Pop()), numerator = Number(Pop());
                        if (denominator == 0) throw Invalid("CalculatorArithmeticDomain");
                        Real(numerator / denominator); break;
                    }
                    case PdfCalculatorOp.Idiv: case PdfCalculatorOp.Mod:
                    {
                        int denominator = Integer(Pop()), numerator = Integer(Pop());
                        if (denominator == 0) throw Invalid("CalculatorArithmeticDomain");
                        long result = instruction.Op == PdfCalculatorOp.Idiv
                            ? (long)numerator / denominator : (long)numerator % denominator;
                        if (result < int.MinValue || result > int.MaxValue)
                            throw budget.Unsupported("I48-function-numeric-profile", source);
                        Push(Value.Int((int)result)); break;
                    }
                    case PdfCalculatorOp.Exp:
                    {
                        double exponent = Number(Pop()), basis = Number(Pop());
                        if (basis < 0 && exponent != Math.Truncate(exponent) || basis == 0 && exponent < 0)
                            throw Invalid("CalculatorArithmeticDomain");
                        Real(Math.Pow(basis, exponent)); break;
                    }
                    case PdfCalculatorOp.Atan:
                    {
                        double denominator = Number(Pop()), numerator = Number(Pop());
                        if (denominator == 0 && numerator == 0) throw Invalid("CalculatorArithmeticDomain");
                        double angle = Math.Atan2(numerator, denominator) * (180 / Math.PI);
                        Real(angle < 0 ? angle + 360 : angle); break;
                    }
                    case PdfCalculatorOp.Sin: case PdfCalculatorOp.Cos:
                    {
                        double radians = (Number(Pop()) % 360) * (Math.PI / 180);
                        Real(instruction.Op == PdfCalculatorOp.Sin ? Math.Sin(radians) : Math.Cos(radians)); break;
                    }
                    case PdfCalculatorOp.Sqrt: case PdfCalculatorOp.Ln: case PdfCalculatorOp.Log:
                    {
                        double number = Number(Pop());
                        if (number < 0 || number == 0 && instruction.Op != PdfCalculatorOp.Sqrt)
                            throw Invalid("CalculatorArithmeticDomain");
                        Real(instruction.Op switch { PdfCalculatorOp.Sqrt => Math.Sqrt(number),
                            PdfCalculatorOp.Ln => Math.Log(number), _ => Math.Log10(number) }); break;
                    }
                    case PdfCalculatorOp.And: case PdfCalculatorOp.Or: case PdfCalculatorOp.Xor:
                        Logical(instruction.Op); break;
                    case PdfCalculatorOp.Not:
                    {
                        Value value = Pop(); Push(value.Kind == Kind.Boolean
                            ? Value.Bool(value.Integer == 0) : Value.Int(~Integer(value))); break;
                    }
                    case PdfCalculatorOp.Bitshift:
                    {
                        int shift = Integer(Pop()), value = Integer(Pop());
                        Push(Value.Int(shift is >= 32 or <= -32 ? 0 : shift >= 0
                            ? unchecked((int)((uint)value << shift)) : unchecked((int)((uint)value >> -shift)))); break;
                    }
                    case PdfCalculatorOp.Eq: case PdfCalculatorOp.Ne:
                    {
                        Value right = Pop(), left = Pop();
                        bool equal = left.Kind == Kind.Boolean || right.Kind == Kind.Boolean
                            ? left.Kind == right.Kind && left.Integer == right.Integer : left.Number == right.Number;
                        Push(Value.Bool(instruction.Op == PdfCalculatorOp.Eq ? equal : !equal)); break;
                    }
                    case PdfCalculatorOp.Ge: case PdfCalculatorOp.Gt: case PdfCalculatorOp.Le: case PdfCalculatorOp.Lt:
                    {
                        double right = Number(Pop()), left = Number(Pop());
                        Push(Value.Bool(instruction.Op switch { PdfCalculatorOp.Ge => left >= right,
                            PdfCalculatorOp.Gt => left > right, PdfCalculatorOp.Le => left <= right, _ => left < right })); break;
                    }
                    case PdfCalculatorOp.Pop: _ = Pop(); break;
                    case PdfCalculatorOp.Dup:
                    {
                        if (count == 0) throw Invalid("CalculatorStackUnderflow");
                        Push(stack[count - 1]); break;
                    }
                    case PdfCalculatorOp.Exch:
                    {
                        if (count < 2) throw Invalid("CalculatorStackUnderflow");
                        (stack[count - 1], stack[count - 2]) = (stack[count - 2], stack[count - 1]); break;
                    }
                    case PdfCalculatorOp.Index:
                    {
                        int index = Integer(Pop());
                        if (index < 0 || index >= count) throw Invalid("CalculatorStackRange");
                        Push(stack[count - 1 - index]); break;
                    }
                    case PdfCalculatorOp.Copy:
                    {
                        int amount = Integer(Pop());
                        if (amount < 0 || amount > count) throw Invalid("CalculatorStackRange");
                        if (amount > stackLimit - count) throw budget.Limit("MaxCalculatorStack");
                        int start = count - amount;
                        for (int i = 0; i < amount; i++) { budget.Work(1); Push(stack[start + i]); }
                        break;
                    }
                    case PdfCalculatorOp.Roll:
                    {
                        int shift = Integer(Pop()), amount = Integer(Pop());
                        if (amount < 0 || amount > count) throw Invalid("CalculatorStackRange");
                        if (amount == 0) break;
                        int rotation = shift % amount; if (rotation < 0) rotation += amount;
                        int start = count - amount;
                        Reverse(start, amount); Reverse(start, rotation); Reverse(start + rotation, amount - rotation); break;
                    }
                    default: throw new InvalidOperationException("Invalid compiled calculator instruction.");
                }
                budget.Check();
            }
            if (count != output.Length) throw Invalid("CalculatorOutputStack");
            for (int i = 0; i < count; i++) { budget.Work(1); output[i] = Finite(Number(stack[i])); }

            int Target(int destination)
            {
                if (destination < cursor || destination > program.Count)
                    throw new InvalidOperationException("Invalid compiled calculator branch.");
                return destination;
            }
        }
    }
}
