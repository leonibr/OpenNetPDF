namespace PdfLibrary;

internal sealed partial class CffType2Validator
{
    private void Stem(int stage, bool vertical)
    {
        if (path || hintStage > stage || maskSeen) throw Malformed();
        DetectWidth((count & 1) != 0);
        if (count < 2 || (count & 1) != 0) throw Malformed();
        hintStage = stage;
        if (stage is 1 or 3) regularStems = true;
        AddStems(vertical);
    }

    private void AddStems(bool vertical)
    {
        double edge = 0;
        for (var i = 0; i < count; i += 2)
        {
            Tick();
            if (hintCount == 96) throw Malformed();
            var low = Coordinate(edge + At(i));
            var size = At(i + 1);
            if (size < 0 && size is not (-20 or -21)) throw Malformed();
            var high = Coordinate(low + size);
            var realHigh = size < 0 ? low : high;
            for (var prior = 0; prior < hintCount; prior++)
            {
                Tick();
                var hint = hints[prior];
                if (hint.Vertical != vertical) continue;
                if (low < hint.Low) throw Malformed();
                if (low < hint.High && hint.Low < realHigh) maskRequired = true;
            }
            Tick();
            hints[hintCount++] = new Hint { Low = low, High = realHigh, Vertical = vertical };
            edge = high;
        }
        Clear();
    }

    private void Mask(bool counter)
    {
        if (counter && (path || hintStage > 5)) throw Malformed();
        if (!counter && regularStems) throw Malformed();
        DetectWidth((count & 1) != 0);
        if ((count & 1) != 0) throw Malformed();
        if (count != 0)
        {
            // A first mask can stand in for the final vstem operator.
            if (path || hintStage > 4 || maskSeen) throw Malformed();
            hintStage = 4;
            AddStems(true);
        }
        if (hintCount == 0) throw Malformed();
        var maskBytes = (hintCount + 7) / 8;
        // No heap mask allocation: the maximum is 12 bytes.
        Span<byte> mask = stackalloc byte[12];
        for (var i = 0; i < maskBytes; i++) mask[i] = (byte)Read();
        var unused = (8 - hintCount % 8) % 8;
        if ((mask[maskBytes - 1] & ((1 << unused) - 1)) != 0) throw Malformed();
        if (!counter)
        {
            for (var i = 0; i < hintCount; i++)
            {
                Tick();
                if ((mask[i / 8] & (0x80 >> (i % 8))) == 0) continue;
                for (var j = 0; j < i; j++)
                {
                    Tick();
                    if ((mask[j / 8] & (0x80 >> (j % 8))) == 0) continue;
                    if (hints[i].Vertical == hints[j].Vertical &&
                        hints[i].Low < hints[j].High && hints[j].Low < hints[i].High)
                        throw Malformed();
                }
            }
            maskSeen = true;
        }
        hintStage = counter ? 5 : 6;
    }

    private void Move(int operands, bool horizontal)
    {
        DetectWidth(count == operands + 1);
        Require(operands);
        if (maskRequired && !maskSeen) throw Malformed();
        if (operands == 2) Point(At(0), At(1));
        else if (horizontal) Point(At(0), 0);
        else Point(0, At(0));
        path = true; hintStage = 7;
        Clear();
    }

    private void Point(double dx, double dy)
    {
        Tick();
        x = Coordinate(x + dx); y = Coordinate(y + dy);
        var translatedX = Coordinate(x + offsetX); var translatedY = Coordinate(y + offsetY);
        InkPoint(translatedX, translatedY);
    }

    private void Curve(double dx1, double dy1, double dx2, double dy2, double dx3, double dy3)
    { InkDraw(); Point(dx1, dy1); Point(dx2, dy2); Point(dx3, dy3); }

    private void Draw(int op)
    {
        if (!path) throw Malformed();
        InkDraw();
        switch (op)
        {
            case 5:
                if (count < 2 || count % 2 != 0) throw Malformed();
                for (var i = 0; i < count; i += 2) Point(At(i), At(i + 1));
                break;
            case 6: case 7:
                if (count == 0) throw Malformed();
                var horizontal = op == 6;
                for (var i = 0; i < count; i++)
                { Point(horizontal ? At(i) : 0, horizontal ? 0 : At(i)); horizontal = !horizontal; }
                break;
            case 8:
                if (count < 6 || count % 6 != 0) throw Malformed();
                for (var i = 0; i < count; i += 6) Six(i);
                break;
            case 24:
                if (count < 8 || (count - 2) % 6 != 0) throw Malformed();
                for (var i = 0; i < count - 2; i += 6) Six(i);
                Point(At(count - 2), At(count - 1));
                break;
            case 25:
                if (count < 8 || (count - 6) % 2 != 0) throw Malformed();
                for (var i = 0; i < count - 6; i += 2) Point(At(i), At(i + 1));
                Six(count - 6);
                break;
            case 26: case 27:
                if (count < 4 || count % 4 is not (0 or 1)) throw Malformed();
                var cursor = count % 4;
                var initial = cursor == 1 ? At(0) : 0;
                for (var i = cursor; i < count; i += 4)
                {
                    if (op == 26) Curve(initial, At(i), At(i + 1), At(i + 2), 0, At(i + 3));
                    else Curve(At(i), initial, At(i + 1), At(i + 2), At(i + 3), 0);
                    initial = 0;
                }
                break;
            case 30: case 31:
                if (count < 4 || count % 4 is not (0 or 1)) throw Malformed();
                var horizontalFirst = op == 31;
                var limit = count - count % 4;
                for (var i = 0; i < limit; i += 4)
                {
                    var final = i + 4 == limit && count != limit ? At(limit) : 0;
                    if (horizontalFirst) Curve(At(i), 0, At(i + 1), At(i + 2), final, At(i + 3));
                    else Curve(0, At(i), At(i + 1), At(i + 2), At(i + 3), final);
                    horizontalFirst = !horizontalFirst;
                }
                break;
        }
        Clear();
    }

    private void Six(int i) => Curve(At(i), At(i + 1), At(i + 2), At(i + 3), At(i + 4), At(i + 5));
}
