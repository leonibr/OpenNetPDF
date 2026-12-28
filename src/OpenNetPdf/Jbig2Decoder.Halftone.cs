namespace OpenNetPdf;

internal sealed partial class Jbig2Decoder
{
    private void PatternDictionary(Segment segment, DataReader reader)
    {
        var flags = reader.Byte(); var mmr = (flags & 1) != 0; var template = (flags >> 1) & 3;
        if ((flags & 248) != 0 || (mmr && template != 0)) throw budget.Malformed(reader.At);
        var width = reader.Byte(); var height = reader.Byte(); var maximum = reader.U32();
        if (width == 0 || height == 0 || maximum == uint.MaxValue) throw budget.Malformed(reader.At);
        var total = (long)maximum + 1;
        if (total > budget.Limits.MaxJbig2Symbols) throw budget.Limit("MaxJbig2Symbols");
        var collectiveWidth = checked(total * width);
        if (collectiveWidth > uint.MaxValue) throw budget.Limit("MaxImageDimension");
        var collective = NewBitmap((uint)collectiveWidth, (uint)height);
        try
        {
            if (mmr)
            {
                var payload = reader.Take(reader.Remaining);
                if (Mmr(collective, payload, false) != payload.Length) throw budget.Malformed(reader.At);
            }
            else
            {
                Span<int> adaptive = stackalloc int[8] { -width,0,-3,-1,2,-2,-2,-2 };
                var contexts = Bytes(1 << (template == 0 ? 16 : template == 1 ? 13 : 10));
                try
                {
                    var mq = new Arithmetic(reader.Take(reader.Remaining), budget);
                    Generic(collective, mq, contexts, template, false, adaptive, null); mq.Finish();
                }
                finally { ReleaseBytes(ref contexts); }
            }
            segment.Symbols = Symbols((int)total); segment.PatternWidth = width; segment.PatternHeight = height;
            for (var i = 0; i < total; i++)
            { budget.Work(); segment.Symbols[i] = View(collective, i * width, 0, width, height); }
        }
        finally { ReleaseBitmap(collective); }
    }

    private void HalftoneSegment(Segment segment, DataReader reader, Bitmap bitmap)
    {
        var dictionary = segments[segment.References[0]]!;
        if (dictionary.Symbols.Length == 0) throw budget.Malformed(reader.At);
        var flags = reader.Byte(); var mmr = (flags & 1) != 0; var template = (flags >> 1) & 3;
        var skipEnabled = (flags & 8) != 0; var operation = (flags >> 4) & 7;
        if (operation > 4 || (mmr && (template != 0 || skipEnabled))) throw budget.Malformed(reader.At);
        var gridWidth = reader.U32(); var gridHeight = reader.U32();
        var gridX = reader.I32(); var gridY = reader.I32(); var stepX = reader.U16(); var stepY = reader.U16();
        if (gridWidth == 0 || gridHeight == 0) throw budget.Malformed(reader.At);
        var plane = NewBitmap(gridWidth, gridHeight);
        Bitmap? skip = null;
        int[] indices = [];
        byte[] contexts = [];
        try
        {
            indices = Ints(checked(plane.Width * plane.Height));
            if (skipEnabled)
            {
                skip = NewBitmap(gridWidth, gridHeight);
                for (var y = 0; y < plane.Height; y++)
                    for (var x = 0; x < plane.Width; x++)
                    {
                        budget.Work(5);
                        var px = ((long)gridX + (long)y * stepY + (long)x * stepX) >> 8;
                        var py = ((long)gridY + (long)y * stepX - (long)x * stepY) >> 8;
                        if (px + dictionary.PatternWidth <= 0 || py + dictionary.PatternHeight <= 0 || px >= bitmap.Width || py >= bitmap.Height)
                            skip.Set(x, y, 1);
                    }
            }
            var bitCount = SymbolCodeLength(dictionary.Symbols.Length);
            var data = reader.Take(reader.Remaining); var offset = 0;
            Arithmetic? mq = null;
            if (!mmr && bitCount != 0)
            {
                contexts = Bytes(1 << (template == 0 ? 16 : template == 1 ? 13 : 10));
                mq = new Arithmetic(data, budget);
            }
            Span<int> adaptive = stackalloc int[8] { template <= 1 ? 3 : 2,-1,-3,-1,2,-2,-2,-2 };
            for (var bit = bitCount - 1; bit >= 0; bit--)
            {
                if (mmr) offset += Mmr(plane, data[offset..], true);
                else Generic(plane, mq!, contexts, template, false, adaptive, skip);
                for (var y = 0; y < plane.Height; y++)
                    for (var x = 0; x < plane.Width; x++)
                    {
                        budget.Work(3); var index = y * plane.Width + x;
                        var value = plane.Get(x, y) ^ ((indices[index] >> (bit + 1)) & 1);
                        indices[index] |= value << bit;
                    }
            }
            if (mmr ? offset != data.Length : bitCount == 0 ? data.Length != 0 : false) throw budget.Malformed(reader.At);
            mq?.Finish();
            if ((flags & 128) != 0) Fill(bitmap, 1);
            for (var y = 0; y < plane.Height; y++)
                for (var x = 0; x < plane.Width; x++)
                {
                    budget.Work(5); var index = indices[y * plane.Width + x];
                    if ((uint)index >= (uint)dictionary.Symbols.Length) throw budget.Malformed(reader.At);
                    var px = ((long)gridX + (long)y * stepY + (long)x * stepX) >> 8;
                    var py = ((long)gridY + (long)y * stepX - (long)x * stepY) >> 8;
                    Compose(bitmap, dictionary.Symbols[index]!, px, py, operation);
                }
        }
        finally
        {
            if (indices.Length != 0) { var bytes = 32L + 4L * indices.Length; indices = []; Release(bytes); }
            if (contexts.Length != 0) ReleaseBytes(ref contexts);
            if (skip is not null) ReleaseBitmap(skip);
            ReleaseBitmap(plane);
        }
    }

    private Bitmap?[] Symbols(int count)
    {
        if (count < 0 || count > budget.Limits.MaxJbig2Symbols - symbolSlots) throw budget.Limit("MaxJbig2Symbols");
        ReserveArray(count, 8); symbolSlots += count;
        return new Bitmap?[count];
    }

    private int SymbolCodeLength(int count)
    {
        var length = 0;
        for (var maximum = count - 1; maximum > 0; maximum >>= 1) { budget.Work(); length++; }
        return length;
    }
}
