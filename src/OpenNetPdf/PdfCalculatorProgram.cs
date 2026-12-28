namespace OpenNetPdf;

// Core validates the closed calculator syntax. Graphics borrows these immutable
// instructions only during guarded execution; there are no procedure objects.
internal enum PdfCalculatorOp
{
    Integer, Real, Boolean, JumpIfFalse, Jump,
    Abs, Add, Atan, Ceiling, Cos, Cvi, Cvr, Div, Exp, Floor, Idiv, Ln, Log,
    Mod, Mul, Neg, Round, Sin, Sqrt, Sub, Truncate,
    And, Bitshift, Eq, Ge, Gt, Le, Lt, Ne, Not, Or, Xor,
    Copy, Dup, Exch, Index, Pop, Roll
}

internal readonly record struct PdfCalculatorInstruction(PdfCalculatorOp Op,
    double Number = 0, int Argument = 0);

internal sealed record PdfCalculatorProgram(PdfCalculatorInstruction[] Instructions,
    int Count, int StackLimit, long StorageBytes);
