namespace PdfLibrary;

internal sealed partial class CffType2Validator
{
    private void Escape(int op)
    {
        Tick();
        switch (op)
        {
            case 0: Require(0); return; // Defined obsolete dotsection no-op.
            case 3: Binary(op); return;
            case 4: Binary(op); return;
            case 5: Push(Pop() == 0 ? 1 : 0); return;
            case 9: Push(Math.Abs(Pop())); return;
            case 10: case 11: case 12: case 15: case 24: Binary(op); return;
            case 14: Push(-Pop()); return;
            case 18: Pop(); return;
            case 20:
                var putIndex = Integer(Pop()); var value = Pop();
                if (putIndex is < 0 or >= 32) throw Malformed();
                Tick(2); transient[putIndex] = value; initialized[putIndex] = true; return;
            case 21:
                var getIndex = Integer(Pop());
                if (getIndex is < 0 or >= 32) throw Malformed();
                Tick(2); if (!initialized[getIndex]) throw Malformed();
                Push(transient[getIndex]); return;
            case 22:
                var v2 = Pop(); var v1 = Pop(); var s2 = Pop(); var s1 = Pop();
                Push(v1 <= v2 ? s1 : s2); return;
            case 23: throw Unsupported(); // Random has no deterministic profile.
            case 26:
                var root = Pop(); if (root < 0) throw Malformed(); Push(Math.Sqrt(root)); return;
            case 27: Push(At(count - 1)); return;
            case 28:
                var b = Pop(); var a = Pop(); Push(b); Push(a); return;
            case 29:
                var index = Integer(Pop());
                // Type2 explicitly defines negative index as the top element.
                if (index < 0) index = 0;
                if (index >= count) throw Malformed();
                Push(At(count - 1 - index)); return;
            case 30: Roll(); return;
            case 34: case 35: case 36: case 37: Flex(op); return;
            default: throw Malformed();
        }
    }

    private void Binary(int op)
    {
        var b = Pop(); var a = Pop();
        if (op == 12 && b == 0) throw Malformed();
        var result = op switch
        {
            3 => a != 0 && b != 0 ? 1 : 0,
            4 => a != 0 || b != 0 ? 1 : 0,
            10 => a + b,
            11 => a - b,
            12 => a / b,
            15 => a == b ? 1 : 0,
            24 => a * b,
            _ => throw Malformed()
        };
        Push(result);
    }

    private void Roll()
    {
        var shift = Integer(Pop()); var length = Integer(Pop());
        if (length < 0 || length > count) throw Malformed();
        if (length == 0) return;
        shift %= length;
        if (shift < 0) shift += length;
        // Three in-place reversals avoid an extra scratch allocation.
        Reverse(count - length, count - 1);
        Reverse(count - length, count - length + shift - 1);
        Reverse(count - length + shift, count - 1);
    }

    private void Reverse(int first, int last)
    {
        while (first < last)
        {
            var a = At(first); var b = At(last);
            Set(first++, b); Set(last--, a);
        }
    }

    private void Flex(int op)
    {
        if (!path) throw Malformed();
        switch (op)
        {
            case 34:
                Require(7);
                Curve(At(0), 0, At(1), At(2), At(3), 0);
                Curve(At(4), 0, At(5), -At(2), At(6), 0);
                break;
            case 35:
                Require(13);
                // Flex depth is a hint, not a coordinate displacement.
                _ = At(12);
                Six(0); Six(6);
                break;
            case 36:
                Require(9);
                var endingY = FiniteSum(At(1), At(3), At(7));
                Curve(At(0), At(1), At(2), At(3), At(4), 0);
                Curve(At(5), 0, At(6), At(7), At(8), -endingY);
                break;
            case 37:
                Require(11);
                var dx = FiniteSum(At(0), At(2), At(4), At(6), At(8));
                var dy = FiniteSum(At(1), At(3), At(5), At(7), At(9));
                Six(0);
                if (Math.Abs(dx) > Math.Abs(dy)) Curve(At(6), At(7), At(8), At(9), At(10), -dy);
                else Curve(At(6), At(7), At(8), At(9), -dx, At(10));
                break;
        }
        Clear();
    }

    private double FiniteSum(double a, double b, double c)
    { var sum = a + b; Finite(sum); sum += c; Finite(sum); return sum; }

    private double FiniteSum(double a, double b, double c, double d, double e)
    { var sum = FiniteSum(a, b, c); sum += d; Finite(sum); sum += e; Finite(sum); return sum; }
}
