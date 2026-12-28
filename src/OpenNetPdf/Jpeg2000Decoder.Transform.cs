namespace OpenNetPdf;

internal sealed partial class Jpeg2000Decoder
{
    // Signed 256-bit Q64 values preserve the fractional length-one lifting
    // cases through all 32 two-dimensional decomposition levels. This avoids
    // both floating-point loss of reversible integers and shift-count wrapping.
    private readonly struct FixedInteger(Int128 high, UInt128 low)
    {
        private readonly Int128 high = high;
        private readonly UInt128 low = low;
        internal static FixedInteger From(long integer)
        {
            var value = (Int128)integer << 64;
            return new FixedInteger(value < 0 ? -1 : 0, unchecked((UInt128)value));
        }
        public static FixedInteger operator +(FixedInteger left, FixedInteger right)
        {
            var low = unchecked(left.low + right.low);
            var high = checked(left.high + right.high + (low < left.low ? 1 : 0));
            return new FixedInteger(high, low);
        }
        public static FixedInteger operator -(FixedInteger value)
        {
            var low = unchecked(~value.low + 1);
            var high = unchecked(~value.high + (low == 0 ? 1 : 0));
            return new FixedInteger(high, low);
        }
        public static FixedInteger operator -(FixedInteger left, FixedInteger right) => left + -right;
        internal FixedInteger Right(int count)
        {
            if (count == 0) return this;
            return new FixedInteger(high >> count,
                (low >> count) | unchecked((UInt128)(high << (128 - count))));
        }
        internal FixedInteger Left(int count)
        {
            if (count == 0) return this;
            return new FixedInteger(unchecked((high << count) | (Int128)(low >> (128 - count))), low << count);
        }
        internal FixedInteger FloorInteger() => Right(64).Left(64);
        internal int Sample(int precision)
        {
            var shifted = this + From(1L << (precision - 1)) + new FixedInteger(0, (UInt128)1 << 63);
            if (shifted.high < 0) return 0;
            var maximum = (1 << precision) - 1;
            if (shifted.high != 0 || shifted.low >> 64 > (UInt128)maximum) return maximum;
            return (int)(shifted.low >> 64);
        }
    }

    private void DecodeTile(Tile tile)
    {
        if (tile.Decoded) return;
        var width = checked((int)(tile.X1 - tile.X0));
        var height = checked((int)(tile.Y1 - tile.Y0));
        var area = (long)width * height;
        if (area > System.Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes");
        var size = (int)area;
        for (var c = 0; c < containerComponents; c++)
        {
            budget.Work();
            var component = tile.Components![c];
            var elementBytes = component.Style.Transform == 1 ? 32 : 8;
            if (elementBytes == 32) component.Integers = Array<FixedInteger>(size, 32);
            else component.Reals = Array<double>(size, 8);
            tile.PlaneCharge = checked(tile.PlaneCharge + 32L + (long)size * elementBytes);
            foreach (var resolution in component.Resolutions)
                foreach (var precinct in resolution.Precincts)
                    foreach (var group in precinct.Groups)
                        foreach (var block in group.Blocks)
                        { budget.Work(); DecodeBlock(tile, component, block); }
            InverseWavelet(tile, component, width, height);
        }
        if (tile.Header.Transform != 0)
        {
            var components = tile.Components!;
            if (components[0].Integers is { } luminance)
            {
                var blueDifference = components[1].Integers!;
                var redDifference = components[2].Integers!;
                for (var i = 0; i < size; i++)
                {
                    budget.Work();
                    var y = luminance[i];
                    var cb = blueDifference[i]; var cr = redDifference[i];
                    var green = y - (cb + cr).Right(66).Left(64);
                    luminance[i] = cr + green;
                    blueDifference[i] = green;
                    redDifference[i] = cb + green;
                }
            }
            else
            {
                var realLuminance = components[0].Reals!;
                var blueDifference = components[1].Reals!;
                var redDifference = components[2].Reals!;
                for (var i = 0; i < size; i++)
                {
                    budget.Work();
                    var y = realLuminance[i];
                    var cb = blueDifference[i]; var cr = redDifference[i];
                    realLuminance[i] = y + 1.402 * cr;
                    blueDifference[i] = y - 0.34413 * cb - 0.71414 * cr;
                    redDifference[i] = y + 1.772 * cb;
                }
            }
        }
        tile.Decoded = true;
    }

    private void InverseWavelet(Tile tile, Component component, int stride, int height)
    {
        var size = Math.Max(stride, height);
        var elementBytes = component.Integers is not null ? 32 : 8;
        if ((long)size * elementBytes > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes");
        var integers = component.Integers is null ? null : Array<FixedInteger>(size, 32);
        var reals = component.Integers is not null ? null : Array<double>(size, 8);
        var charge = checked(32L + (long)size * elementBytes);
        Exception? primary = null;
        try
        {
            for (var r = 1; r <= component.Style.Levels; r++)
            {
                budget.Work();
                var level = component.Style.Levels - r;
                var scale = 1L << level;
                var x0 = Ceil(tile.X0, scale); var y0 = Ceil(tile.Y0, scale);
                var x1 = Ceil(tile.X1, scale); var y1 = Ceil(tile.Y1, scale);
                var width = (int)(x1 - x0); var rows = (int)(y1 - y0);
                if (width == 0 || rows == 0) continue;
                var lowWidth = (int)(Ceil(x1, 2) - Ceil(x0, 2));
                var lowHeight = (int)(Ceil(y1, 2) - Ceil(y0, 2));
                for (var y = 0; y < rows; y++)
                {
                    var low = 0; var high = lowWidth;
                    for (var x = 0; x < width; x++)
                    {
                        budget.Work();
                        var source = y * stride + (((x0 + x) & 1) == 0 ? low++ : high++);
                        if (integers is not null) integers[x] = component.Integers![source];
                        else reals![x] = component.Reals![source];
                    }
                    if (integers is not null) InverseInteger(integers, width, x0);
                    else InverseReal(reals!, width, x0);
                    for (var x = 0; x < width; x++)
                    {
                        budget.Work();
                        if (integers is not null) component.Integers![y * stride + x] = integers[x];
                        else component.Reals![y * stride + x] = reals![x];
                    }
                }
                for (var x = 0; x < width; x++)
                {
                    var low = 0; var high = lowHeight;
                    for (var y = 0; y < rows; y++)
                    {
                        budget.Work();
                        var source = ((((y0 + y) & 1) == 0 ? low++ : high++) * stride) + x;
                        if (integers is not null) integers[y] = component.Integers![source];
                        else reals![y] = component.Reals![source];
                    }
                    if (integers is not null) InverseInteger(integers, rows, y0);
                    else InverseReal(reals!, rows, y0);
                    for (var y = 0; y < rows; y++)
                    {
                        budget.Work();
                        if (integers is not null) component.Integers![y * stride + x] = integers[y];
                        else component.Reals![y * stride + x] = reals![y];
                    }
                }
            }
        }
        catch (Exception failure) { primary = failure; throw; }
        finally { integers = null; reals = null; Refund(charge, primary); }
    }

    private static int Mirror(int index, int length)
    {
        if (index < 0) return -index;
        if (index >= length) return 2 * length - 2 - index;
        return index;
    }
    private void InverseInteger(FixedInteger[] values, int length, long origin)
    {
        if (length == 1)
        { if ((origin & 1) != 0) values[0] = values[0].Right(1); return; }
        var firstEven = (int)(origin & 1);
        for (var i = firstEven; i < length; i += 2)
        {
            budget.Work();
            var sum = values[Mirror(i - 1, length)] + values[Mirror(i + 1, length)] + FixedInteger.From(2);
            values[i] -= sum.Right(66).Left(64);
        }
        for (var i = 1 - firstEven; i < length; i += 2)
        {
            budget.Work();
            var sum = values[Mirror(i - 1, length)] + values[Mirror(i + 1, length)];
            values[i] += sum.Right(65).Left(64);
        }
    }

    private void InverseReal(double[] values, int length, long origin)
    {
        if (length == 1)
        { if ((origin & 1) != 0) values[0] *= 0.5; return; }
        var firstEven = (int)(origin & 1);
        const double scale = 1.230174104914001;
        for (var i = 0; i < length; i++)
        { budget.Work(); values[i] *= ((origin + i) & 1) == 0 ? scale : 1 / scale; }
        Lift(values, length, firstEven, -0.443506852043971);
        Lift(values, length, 1 - firstEven, -0.882911075530934);
        Lift(values, length, firstEven, 0.052980118572961);
        Lift(values, length, 1 - firstEven, 1.586134342059924);
    }
    private void Lift(double[] values, int length, int first, double factor)
    {
        for (var i = first; i < length; i += 2)
        {
            budget.Work();
            values[i] += factor * (values[Mirror(i - 1, length)] + values[Mirror(i + 1, length)]);
            if (!double.IsFinite(values[i])) throw Bad();
        }
    }

    public bool ReadRow(Span<byte> destination)
    {
        EnsureUsable();
        var storage = Precision <= 8 ? 1 : 2;
        var bytes = checked(Width * Channels * storage);
        if (destination.Length < bytes) throw new ArgumentException("The row buffer is too short.", nameof(destination));
        if (nextRow == Height) { Complete(); return false; }
        try
        {
            var y = imageY + nextRow;
            var tileRow = (int)((y - tileY) / tileHeight);
            for (var column = 0; column < tilesAcross; column++)
            {
                budget.Work();
                var tile = tiles![tileRow * tilesAcross + column];
                DecodeTile(tile);
                var tileWidth = checked((int)(tile.X1 - tile.X0));
                var sourceRow = checked((int)(y - tile.Y0) * tileWidth);
                var target = checked((int)(tile.X0 - imageX) * Channels * storage);
                for (var x = 0; x < tileWidth; x++)
                    for (var c = 0; c < Channels; c++)
                    {
                        budget.Work();
                        var source = c == Components ? alphaChannel : channelOrder![c];
                        var component = tile.Components![source];
                        var index = sourceRow + x;
                        int value;
                        if (component.Integers is not null) value = component.Integers[index].Sample(Precision);
                        else
                        {
                            var sample = component.Reals![index];
                            if (!double.IsFinite(sample)) throw Bad();
                            var level = Math.Floor(sample + (1 << (Precision - 1)) + 0.5);
                            value = (int)Math.Clamp(level, 0, (1 << Precision) - 1);
                        }
                        if (storage == 2) destination[target++] = (byte)(value >> 8);
                        destination[target++] = (byte)value;
                        budget.Produced(storage);
                    }
            }
            nextRow++;
            var lastTile = tiles![tileRow * tilesAcross];
            if (imageY + nextRow == lastTile.Y1)
                for (var column = 0; column < tilesAcross; column++)
                {
                    var tile = tiles[tileRow * tilesAcross + column];
                    foreach (var component in tile.Components!) { component.Integers = null; component.Reals = null; }
                    var charge = tile.PlaneCharge; tile.PlaneCharge = 0; Refund(charge);
                }
            return true;
        }
        catch { failed = true; throw; }
    }

    public void Complete()
    {
        EnsureUsable();
        if (complete) return;
        if (nextRow != Height) throw Bad();
        budget.Check(); complete = true;
    }
    private void EnsureUsable()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (failed) throw new InvalidOperationException("The JPEG 2000 decode attempt has failed.");
        budget.Check();
    }
}
