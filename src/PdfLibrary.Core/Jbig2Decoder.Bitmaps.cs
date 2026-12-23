namespace PdfLibrary;

internal sealed partial class Jbig2Decoder
{
    private Bitmap NewBitmap(uint width, uint height, bool auxiliary = true)
    {
        if (!auxiliary && (width == 0 || height == 0)) throw budget.Malformed();
        if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension");
        var area = checked((long)width * height);
        if (area > budget.Limits.MaxImagePixels) throw budget.Limit("MaxImagePixels");
        if (!auxiliary && area > budget.Limits.MaxImageDecodedBytes) throw budget.Limit("MaxImageDecodedBytes");
        if (width > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes");
        if (area > Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes");
        if (auxiliary && area > budget.Limits.MaxJbig2SymbolPixels - bitmapPixels) throw budget.Limit("MaxJbig2SymbolPixels");
        Reserve(128); ReserveArray((int)area, 1); budget.Work(64);
        var result = new Bitmap { Width = (int)width, Height = (int)height, Stride = (int)width,
            RootWidth = (int)width, RootHeight = (int)height, Pixels = new byte[(int)area], Auxiliary = auxiliary };
        result.Root = result;
        if (auxiliary) bitmapPixels += area;
        return result;
    }

    private Bitmap View(Bitmap source, long x, long y, int width, int height)
    {
        Reserve(128); budget.Work(64);
        var root = source.Root!; root.RootReferences++;
        return new Bitmap { Width = width, Height = height, Stride = root.Stride,
            RootWidth = root.Width, RootHeight = root.Height, OffsetX = source.OffsetX + x,
            OffsetY = source.OffsetY + y, Pixels = root.Pixels, Root = root };
    }

    private void ReleaseBitmap(Bitmap bitmap)
    {
        if (--bitmap.Handles != 0) return;
        var root = bitmap.Root!;
        if (!ReferenceEquals(root, bitmap)) { bitmap.Pixels = []; Release(128); }
        if (--root.RootReferences != 0) return;
        var area = (long)root.Width * root.Height;
        root.Pixels = [];
        if (root.Auxiliary) bitmapPixels -= area;
        Release(checked(160 + area));
    }

    private void Fill(Bitmap bitmap, int value)
    {
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++) { budget.Work(); bitmap.Set(x, y, value); }
    }

    private void Compose(Bitmap destination, Bitmap source, long left, long top, int operation)
    {
        if (operation is < 0 or > 4) throw budget.Malformed();
        if (source.Width == 0 || source.Height == 0 || left >= destination.Width || top >= destination.Height
            || left <= -(long)source.Width || top <= -(long)source.Height) return;
        var startX = (int)Math.Clamp(-left, 0L, source.Width);
        var startY = (int)Math.Clamp(-top, 0L, source.Height);
        var endX = (int)Math.Clamp((long)destination.Width - left, 0L, source.Width);
        var endY = (int)Math.Clamp((long)destination.Height - top, 0L, source.Height);
        for (var y = startY; y < endY; y++)
            for (var x = startX; x < endX; x++)
            {
                budget.Work(4);
                var dx = (int)(left + x); var dy = (int)(top + y);
                var a = destination.Get(dx, dy); var b = source.Get(x, y);
                var value = operation switch { 0 => a | b, 1 => a & b, 2 => a ^ b, 3 => 1 ^ a ^ b, _ => b };
                destination.Set(dx, dy, value);
            }
    }

    private void Region(Segment segment, DataReader reader)
    {
        var width = reader.U32(); var height = reader.U32();
        segment.X = reader.U32(); segment.Y = reader.U32(); var flags = reader.Byte();
        segment.Operator = flags & 7;
        if ((flags & 248) != 0 || segment.Operator > 4) throw budget.Malformed(reader.At);
        if (IsIntermediate(segment.Type) && (pageFlags & 32) == 0) throw budget.Malformed(reader.At);
        var refinement = segment.Type is 40 or 42 or 43;
        if (!refinement && (pageFlags & 64) == 0 && segment.Operator != ((pageFlags >> 3) & 3)) throw budget.Malformed(reader.At);
        if (refinement && (pageFlags & 2) == 0) throw budget.Malformed(reader.At);
        var bitmap = NewBitmap(width, height); segment.Bitmap = bitmap;
        switch (segment.Type)
        {
            case 36: case 38: case 39: GenericSegment(segment, reader, bitmap); break;
            case 40: case 42: case 43: RefinementSegment(segment, reader, bitmap); break;
            case 20: case 22: case 23: HalftoneSegment(segment, reader, bitmap); break;
            case 4: case 6: case 7: TextSegment(segment, reader, bitmap); break;
            default: throw budget.Malformed(segment.Origin);
        }
        if (reader.Remaining != 0) throw budget.Malformed(reader.At);
        if (!IsIntermediate(segment.Type))
        {
            if (bitmap.Width != 0 && bitmap.Height != 0 && segment.X < Width && segment.Y < Height)
            {
                if (segment.Y <= stripeEnd) throw budget.Malformed(segment.Origin);
                paintedEnd = Math.Max(paintedEnd, Math.Min(Height - 1L, segment.Y + bitmap.Height - 1));
            }
            Compose(page!, bitmap, segment.X, segment.Y, segment.Operator);
            segment.Bitmap = null; ReleaseBitmap(bitmap);
        }
    }

    private void GenericSegment(Segment segment, DataReader reader, Bitmap bitmap)
    {
        var flags = reader.Byte(); var mmr = (flags & 1) != 0; var template = (flags >> 1) & 3;
        if ((flags & 240) != 0 || (mmr && template != 0)) throw budget.Malformed(reader.At);
        Span<int> adaptive = stackalloc int[8];
        if (!mmr) ReadAdaptive(reader, adaptive, template == 0 ? 4 : 1, true);
        if (mmr)
        {
            var bytes = reader.Take(reader.Remaining);
            if (Mmr(bitmap, bytes, false) != bytes.Length) throw budget.Malformed(reader.At);
        }
        else
        {
            var contexts = Bytes(1 << (template == 0 ? 16 : template == 1 ? 13 : 10));
            var mq = new Arithmetic(reader.Take(reader.Remaining), budget);
            Generic(bitmap, mq, contexts, template, (flags & 8) != 0, adaptive, null);
            mq.Finish(); ReleaseBytes(ref contexts);
        }
    }

    private int Mmr(Bitmap target, ReadOnlyMemory<byte> data, bool requireEnd)
    {
        if (target.Width == 0 || target.Height == 0)
        {
            budget.Work(3);
            if (data.Length >= 3 && data.Span[0] == 0 && data.Span[1] == 16 && data.Span[2] == 1) return 3;
            if (requireEnd) throw budget.Malformed();
            return 0;
        }
        using var nested = budget.WithoutProduction();
        using var fax = CcittDecoder.Open(data, new CcittDecodeParameters(target.Width, target.Height, K: -1, EndOfBlock: requireEnd), nested);
        var buffer = Bytes(target.Width);
        try
        {
            for (var y = 0; y < target.Height; y++)
            {
                if (!fax.ReadRow(buffer)) throw budget.Malformed();
                for (var x = 0; x < target.Width; x++) { budget.Work(); target.Set(x, y, 1 - buffer[x]); }
            }
            return fax.CompleteMmrPrefix(requireEnd);
        }
        finally { ReleaseBytes(ref buffer); }
    }

    private void Generic(Bitmap bitmap, Arithmetic mq, byte[] contexts, int template,
        bool typical, ReadOnlySpan<int> adaptive, Bitmap? skip)
    {
        var ltp = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            if (typical) ltp ^= mq.Decode(contexts, template switch { 0 => 0x9B25, 1 => 0x0795, 2 => 0xE5, _ => 0x195 });
            for (var x = 0; x < bitmap.Width; x++)
            {
                budget.Work();
                if (ltp != 0) { bitmap.Set(x, y, bitmap.Get(x, y - 1)); continue; }
                if (skip is not null && skip.Get(x, y) != 0) { bitmap.Set(x, y, 0); continue; }
                var context = GenericContext(bitmap, x, y, template, adaptive);
                bitmap.Set(x, y, mq.Decode(contexts, context));
            }
        }
    }

    private int GenericContext(Bitmap bitmap, int x, int y, int template, ReadOnlySpan<int> adaptive)
    {
        var context = 0;
        if (template == 0)
        {
            AddAdaptive(ref context, bitmap, x, y, adaptive, 3);
            for (var dx = -1; dx <= 1; dx++) Add(ref context, bitmap, x + dx, y - 2);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 2);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 1);
            for (var dx = -2; dx <= 2; dx++) Add(ref context, bitmap, x + dx, y - 1);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 0);
            for (var dx = -4; dx < 0; dx++) Add(ref context, bitmap, x + dx, y);
        }
        else if (template == 1)
        {
            for (var dx = -1; dx <= 2; dx++) Add(ref context, bitmap, x + dx, y - 2);
            for (var dx = -2; dx <= 2; dx++) Add(ref context, bitmap, x + dx, y - 1);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 0);
            for (var dx = -3; dx < 0; dx++) Add(ref context, bitmap, x + dx, y);
        }
        else if (template == 2)
        {
            for (var dx = -1; dx <= 1; dx++) Add(ref context, bitmap, x + dx, y - 2);
            for (var dx = -2; dx <= 1; dx++) Add(ref context, bitmap, x + dx, y - 1);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 0);
            for (var dx = -2; dx < 0; dx++) Add(ref context, bitmap, x + dx, y);
        }
        else
        {
            for (var dx = -3; dx <= 1; dx++) Add(ref context, bitmap, x + dx, y - 1);
            AddAdaptive(ref context, bitmap, x, y, adaptive, 0);
            for (var dx = -4; dx < 0; dx++) Add(ref context, bitmap, x + dx, y);
        }
        return context;
    }

    private void RefinementSegment(Segment segment, DataReader reader, Bitmap bitmap)
    {
        var flags = reader.Byte(); var template = flags & 1;
        if ((flags & 252) != 0) throw budget.Malformed(reader.At);
        Span<int> adaptive = stackalloc int[4];
        if (template == 0) { ReadAdaptive(reader, adaptive[..2], 1, true); ReadAdaptive(reader, adaptive[2..], 1, false); }
        Bitmap reference;
        Segment? preceding = null;
        if (segment.References.Length == 0)
        {
            if (segment.Operator != 4) throw budget.Malformed(segment.Origin);
            reference = View(page!, segment.X, segment.Y, bitmap.Width, bitmap.Height);
        }
        else
        {
            preceding = segments[segment.References[0]]!;
            if (preceding.Bitmap is null || preceding.RegionConsumed || preceding.X != segment.X || preceding.Y != segment.Y
                || preceding.Operator != segment.Operator || preceding.Bitmap.Width != bitmap.Width || preceding.Bitmap.Height != bitmap.Height)
                throw budget.Malformed(segment.Origin);
            reference = preceding.Bitmap; reference.Handles++;
        }
        var contexts = Bytes(template == 0 ? 8192 : 1024);
        try
        {
            var mq = new Arithmetic(reader.Take(reader.Remaining), budget);
            Refine(bitmap, reference, 0, 0, mq, contexts, template, (flags & 2) != 0, adaptive);
            mq.Finish();
            if (preceding is not null)
            {
                preceding.RegionConsumed = true;
                preceding.Bitmap = null; ReleaseBitmap(reference);
            }
        }
        finally { ReleaseBitmap(reference); ReleaseBytes(ref contexts); }
    }

    private void Refine(Bitmap bitmap, Bitmap reference, int deltaX, int deltaY, Arithmetic mq,
        byte[] contexts, int template, bool typical, ReadOnlySpan<int> adaptive)
    {
        var ltp = 0;
        for (var y = 0; y < bitmap.Height; y++)
        {
            if (typical) ltp ^= mq.Decode(contexts, template == 0 ? 0x10 : 0x08);
            for (var x = 0; x < bitmap.Width; x++)
            {
                budget.Work(); var rx = (long)x - deltaX; var ry = (long)y - deltaY;
                var predicted = reference.Get(rx, ry); var uniform = ltp != 0;
                if (uniform)
                    for (var dy = -1; dy <= 1; dy++)
                        for (var dx = -1; dx <= 1; dx++) { budget.Work(); if (reference.Get(rx + dx, ry + dy) != predicted) uniform = false; }
                if (uniform) { bitmap.Set(x, y, predicted); continue; }
                var context = 0;
                if (template == 0) AddAdaptive(ref context, bitmap, x, y, adaptive, 0);
                else Add(ref context, bitmap, x - 1, y - 1);
                Add(ref context, bitmap, x, y - 1); Add(ref context, bitmap, x + 1, y - 1); Add(ref context, bitmap, x - 1, y);
                if (template == 0)
                {
                    AddAdaptive(ref context, reference, rx, ry, adaptive, 1);
                    Add(ref context, reference, rx, ry - 1); Add(ref context, reference, rx + 1, ry - 1);
                }
                else Add(ref context, reference, rx, ry - 1);
                for (var dx = -1; dx <= 1; dx++) Add(ref context, reference, rx + dx, ry);
                if (template == 0) Add(ref context, reference, rx - 1, ry + 1);
                Add(ref context, reference, rx, ry + 1); Add(ref context, reference, rx + 1, ry + 1);
                bitmap.Set(x, y, mq.Decode(contexts, context));
            }
        }
    }

    private void Add(ref int context, Bitmap bitmap, long x, long y) { budget.Work(); context = (context << 1) | bitmap.Get(x, y); }
    private void AddAdaptive(ref int context, Bitmap bitmap, long x, long y, ReadOnlySpan<int> adaptive, int index)
        => Add(ref context, bitmap, x + adaptive[index * 2], y + adaptive[index * 2 + 1]);
    private void ReadAdaptive(DataReader reader, Span<int> adaptive, int count, bool causal)
    {
        for (var i = 0; i < count; i++)
        {
            var x = reader.SignedByte(); var y = reader.SignedByte();
            if (causal && (y > 0 || (y == 0 && x >= 0))) throw budget.Malformed(reader.At);
            adaptive[2 * i] = x; adaptive[2 * i + 1] = y;
        }
    }

    private void ReleaseBytes(ref byte[] data) { var size = 32L + data.Length; data = []; Release(size); }
    private void ReleaseSegment(Segment segment)
    {
        if (segment.Bitmap is not null) { var bitmap = segment.Bitmap; segment.Bitmap = null; ReleaseBitmap(bitmap); }
        for (var i = 0; i < segment.Symbols.Length; i++)
        { budget.Work(); if (segment.Symbols[i] is { } symbol) { segment.Symbols[i] = null; ReleaseBitmap(symbol); } }
        if (segment.Symbols.Length != 0)
        {
            var bytes = 32L + 8L * segment.Symbols.Length; symbolSlots -= segment.Symbols.Length;
            segment.Symbols = []; Release(bytes);
        }
        if (segment.GenericContexts.Length != 0) ReleaseBytes(ref segment.GenericContexts);
        if (segment.RefinementContexts.Length != 0) ReleaseBytes(ref segment.RefinementContexts);
        if (segment.Table is { } table) { segment.Table = null; ReleaseTable(table); }
    }

    private sealed class Bitmap
    {
        internal int Width, Height, Stride, RootWidth, RootHeight;
        internal long OffsetX, OffsetY;
        internal int Handles = 1, RootReferences = 1;
        internal bool Auxiliary;
        internal Bitmap? Root;
        internal byte[] Pixels = [];
        internal int Get(long x, long y)
        {
            if (x < 0 || x >= Width || y < 0 || y >= Height) return 0;
            var rx = x + OffsetX; var ry = y + OffsetY;
            if (rx < 0 || ry < 0 || rx >= RootWidth || ry >= RootHeight) return 0;
            return Pixels[(int)(ry * Stride + rx)];
        }
        internal void Set(int x, int y, int value) => Pixels[(int)((y + OffsetY) * Stride + x + OffsetX)] = (byte)value;
    }
}
