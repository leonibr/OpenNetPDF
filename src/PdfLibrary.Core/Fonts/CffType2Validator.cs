namespace PdfLibrary;

// Validation only: no rasterizer, outline allocation, memoized subroutine result,
// or retained reference to caller storage. All glyphs are executed before return.
internal sealed partial class CffType2Validator
{
    private readonly CffType2Input input;
    private readonly CffType2Budget budget;
    private readonly double[] stack = new double[48];
    private readonly double[] transient = new double[32];
    private readonly bool[] initialized = new bool[32];
    private readonly Frame[] frames = new Frame[11];
    private readonly Hint[] hints = new Hint[96];
    private int count, depth, hintCount, hintStage, sourceOffset;
    private long steps;
    private double x, y, offsetX, offsetY, width;
    private bool widthSeen, path, maskSeen, maskRequired, regularStems;

    private struct Frame { internal int Cursor, End; }
    private struct Hint { internal double Low, High; internal bool Vertical; }
    private readonly record struct Components(int Base, int Accent, double X, double Y);

    private CffType2Validator(CffType2Input input, CffType2Budget budget)
    { this.input = input; this.budget = budget; }

    internal static void ValidateAll(CffType2Input input, CffType2Budget budget)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(budget);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(budget.MaxStepsPerGlyph);
        budget.CancellationToken.ThrowIfCancellationRequested();
        budget.Boundary();
        // Includes object/array headers and the fixed stack, transient flags,
        // 11 frames, 96 hint records, component descriptor and scalar fields.
        // The selected inventory is below 8192 logical bytes, with no growth.
        budget.Reserve(8192);
        CffType2Validator? validator = null;
        try
        {
            validator = new CffType2Validator(input, budget);
            validator.ValidateInputs();
            for (var glyph = 0; glyph < input.Glyphs.Length; glyph++)
            {
                validator.steps = 0;
                validator.Tick();
                var components = validator.Execute(glyph, 0, 0, false);
                if (components.Base >= 0)
                {
                    validator.Tick();
                    validator.Execute(components.Base, 0, 0, true);
                    validator.Tick();
                    validator.Execute(components.Accent, components.X, components.Y, true);
                }
            }
            budget.CancellationToken.ThrowIfCancellationRequested();
            budget.Boundary();
        }
        finally { validator = null; budget.Release(8192); }
    }

    private void ValidateInputs()
    {
        if (input.ProgramLength < 0 || input.ProgramLength > input.Program.Length ||
            input.Glyphs.Length == 0 || input.Glyphs.Length > 65535 ||
            input.HorizontalAdvances.Length != input.Glyphs.Length ||
            input.StandardEncodingGlyphs.Length != 256 ||
            input.LocalSubroutines.Length > 65535 || input.GlobalSubroutines.Length > 65535)
            throw Malformed();
        Finite(input.DefaultWidth); Finite(input.NominalWidth);
        ValidateRanges(input.Glyphs);
        ValidateRanges(input.LocalSubroutines);
        ValidateRanges(input.GlobalSubroutines);
        for (var i = 0; i < 256; i++)
        {
            AdministrativeWork();
            if (input.StandardEncodingGlyphs[i] < -1 || input.StandardEncodingGlyphs[i] >= input.Glyphs.Length)
                throw Malformed();
        }
    }

    private void ValidateRanges(CffType2Range[] ranges)
    {
        foreach (var range in ranges)
        {
            AdministrativeWork();
            sourceOffset = range.Offset;
            if (range.Offset < 0 || range.Length < 0 || range.Offset > input.ProgramLength - range.Length)
                throw Malformed();
            if (range.Length > 65535) throw Unsupported();
        }
    }

    private void AdministrativeWork()
    {
        budget.CancellationToken.ThrowIfCancellationRequested();
        budget.Boundary(); budget.Charge(1);
    }

    private Components Execute(int glyph, double translateX, double translateY, bool component)
    {
        count = depth = hintCount = hintStage = 0;
        x = y = 0; offsetX = translateX; offsetY = translateY;
        width = input.DefaultWidth;
        widthSeen = path = maskSeen = maskRequired = regularStems = false;
        for (var i = 0; i < initialized.Length; i++) { Tick(); initialized[i] = false; }
        Tick();
        var range = input.Glyphs[glyph];
        frames[0] = new Frame { Cursor = range.Offset, End = range.Offset + range.Length };
        while (true)
        {
            var op = Read();
            if (op >= 32 || op == 28)
            {
                Push(Number(op));
                continue;
            }
            Tick();
            switch (op)
            {
                case 1: Stem(1, false); break;
                case 18: Stem(2, false); break;
                case 3: Stem(3, true); break;
                case 23: Stem(4, true); break;
                case 19: Mask(false); break;
                case 20: Mask(true); break;
                case 4: Move(1, false); break;
                case 21: Move(2, false); break;
                case 22: Move(1, true); break;
                case 5: case 6: case 7: case 8: case 24: case 25:
                case 26: case 27: case 30: case 31:
                    Draw(op); break;
                case 10: Call(input.LocalSubroutines); break;
                case 29: Call(input.GlobalSubroutines); break;
                case 11:
                    Tick();
                    if (depth == 0 || frames[depth].Cursor != frames[depth].End) throw Malformed();
                    depth--; break;
                case 12: Escape(Read()); break;
                case 14:
                    DetectWidth(count is 1 or 5);
                    if (count is not (0 or 4)) throw Malformed();
                    if (maskRequired && !maskSeen) throw Malformed();
                    // endchar may terminate inside a subroutine; it must still
                    // be the final instruction of each active program extent.
                    for (var i = 0; i <= depth; i++)
                    { Tick(); if (frames[i].Cursor != frames[i].End) throw Malformed(); }
                    if (width != input.HorizontalAdvances[glyph]) throw Unsupported();
                    if (count == 0) return new Components(-1, -1, 0, 0);
                    if (component) throw Malformed();
                    var ax = Coordinate(At(0)); var ay = Coordinate(At(1));
                    var baseCode = Integer(At(2)); var accentCode = Integer(At(3));
                    if (baseCode is < 0 or > 255 || accentCode is < 0 or > 255) throw Malformed();
                    Tick(2);
                    var baseGlyph = input.StandardEncodingGlyphs[baseCode];
                    var accentGlyph = input.StandardEncodingGlyphs[accentCode];
                    if (baseGlyph < 0 || accentGlyph < 0) throw Unsupported();
                    if (baseGlyph == glyph || accentGlyph == glyph) throw Malformed();
                    return new Components(baseGlyph, accentGlyph, ax, ay);
                default: throw Malformed();
            }
        }
    }

    private int Read()
    {
        Tick();
        ref var frame = ref frames[depth];
        sourceOffset = frame.Cursor;
        if (frame.Cursor >= frame.End) throw Malformed();
        return input.Program[frame.Cursor++];
    }

    private double Number(int first)
    {
        if (first == 28) return unchecked((short)((Read() << 8) | Read()));
        if (first <= 246) return first - 139;
        if (first <= 250) return (first - 247) * 256 + Read() + 108;
        if (first <= 254) return -(first - 251) * 256 - Read() - 108;
        var bits = unchecked((int)(((uint)Read() << 24) | ((uint)Read() << 16) | ((uint)Read() << 8) | (uint)Read()));
        return bits / 65536.0;
    }

    private void Tick(long amount = 1)
    {
        budget.CancellationToken.ThrowIfCancellationRequested();
        budget.Boundary();
        if (amount > budget.MaxStepsPerGlyph - steps)
            throw new PdfException("ResourceLimitExceeded", budget.Operation, "MaxCffStepsPerGlyph", "PDF-080", sourceOffset);
        budget.Charge(amount);
        steps += amount;
    }

    private double At(int index)
    { Tick(); if ((uint)index >= (uint)count) throw Malformed(); return stack[index]; }
    private double Pop()
    { Tick(); if (count == 0) throw Malformed(); return stack[--count]; }
    private void Push(double value)
    { Tick(); Finite(value); if (count == 48) throw Malformed(); stack[count++] = value; }
    private void Set(int index, double value)
    { Tick(); Finite(value); if ((uint)index >= (uint)count) throw Malformed(); stack[index] = value; }
    private void Clear() { Tick(count); count = 0; }
    private void Require(int expected) { if (count != expected) throw Malformed(); }
    private void Finite(double value) { if (!double.IsFinite(value)) throw Malformed(); }
    private double Coordinate(double value)
    { Finite(value); if (value < -1000000 || value > 1000000) throw Unsupported(); return value; }
    private int Integer(double value)
    {
        Finite(value);
        if (value != Math.Truncate(value)) throw Malformed();
        if (value < int.MinValue || value > int.MaxValue) throw Malformed();
        return (int)value;
    }
    private PdfException Malformed() => new("MalformedInput", budget.Operation, featureId: "PDF-013", sourceOffset: sourceOffset);
    private PdfException Unsupported() => new("UnsupportedFeature", budget.Operation, featureId: "PDF-013", sourceOffset: sourceOffset);

    private void DetectWidth(bool explicitWidth)
    {
        if (widthSeen) return;
        Tick(); widthSeen = true;
        if (!explicitWidth) return;
        width = input.NominalWidth + At(0); Finite(width);
        for (var i = 1; i < count; i++) { Tick(2); stack[i - 1] = stack[i]; }
        count--;
    }

    private void Call(CffType2Range[] subroutines)
    {
        Tick();
        var operand = Integer(Pop());
        var bias = subroutines.Length < 1240 ? 107 : subroutines.Length < 33900 ? 1131 : 32768;
        var index = (long)operand + bias;
        if (index < 0 || index >= subroutines.Length || depth == 10) throw Malformed();
        var range = subroutines[(int)index];
        depth++;
        frames[depth] = new Frame { Cursor = range.Offset, End = range.Offset + range.Length };
    }
}
