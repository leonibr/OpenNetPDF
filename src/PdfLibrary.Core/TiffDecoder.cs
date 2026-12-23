namespace PdfLibrary;

// Original implementation of TIFF 6.0 sections 2–15,18–19. Only the selected
// unsigned Gray/RGB/palette profile is admitted; no platform image API is used.
internal sealed partial class TiffDecoder : IImageRowDecoder
{
    private ReadOnlyMemory<byte> input;
    private readonly ImageCodecBudget budget;
    private readonly bool little;
    private long storage;
    private bool disposed;
    private Field[] fields = [];
    private readonly record struct Field(int Tag, int Type, uint Count, int Data);
    private int sourceWidth, sourceHeight, bits, samples, photometric, compression,
        orientation, planar, fillOrder, predictor, blockWidth, blockHeight, across, down;
    private uint t4, t6;
    private Field offsets, counts, palette;
    internal int Width { get; private set; }
    internal int Height { get; private set; }
    internal int Components { get; private set; }
    internal int Precision { get; private set; }
    internal bool HasAlpha { get; private set; }
    private int Unit => (Components + (HasAlpha ? 1 : 0)) * (Precision > 8 ? 2 : 1);

    private TiffDecoder(ReadOnlyMemory<byte> input, ImageCodecBudget budget, bool little)
    { this.input = input; this.budget = budget; this.little = little; }

    internal static TiffDecoder Open(ReadOnlyMemory<byte> input, int pageIndex, ImageCodecBudget budget)
    {
        budget.Check();
        if (pageIndex < 0) throw new ArgumentOutOfRangeException(nameof(pageIndex));
        if (input.Length > budget.Limits.MaxImageEncodedBytes) throw budget.Limit("MaxImageEncodedBytes");
        if (input.Length < 8) throw budget.Malformed(0);
        var little = input.Span[0] == 73 && input.Span[1] == 73;
        if (!little && !(input.Span[0] == 77 && input.Span[1] == 77)) throw budget.Malformed(0);
        budget.Reserve(512);
        TiffDecoder? decoder = null;
        try
        {
            decoder = new(input, budget, little) { storage = 512 };
            var magic = decoder.U16(2);
            if (magic == 43) throw budget.Unsupported(2); // BigTIFF is a separate profile.
            if (magic != 42) throw budget.Malformed(2);
            decoder.ReadDirectories(pageIndex);
            decoder.Configure();
            decoder.PrepareRows();
            return decoder;
        }
        catch { if (decoder is null) budget.Release(512); else decoder.Dispose(); throw; }
    }

    private void ReadDirectories(int selected)
    {
        // Only offsets are retained for cycle detection; field payloads remain
        // borrowed slices of the owned container, including read-only overlaps.
        var capacity = Math.Min(budget.Limits.MaxTiffDirectories, input.Length / 6);
        var visitedBytes = 64L + 4L * capacity;
        Reserve(visitedBytes); uint[]? visited = null;
        try
        {
            budget.Work(capacity); visited = new uint[capacity];
            var offset = U32(4); var directories = 0; var found = false;
            if (offset == 0) throw budget.Malformed(4);
            while (offset != 0)
            {
                budget.Work();
                if (directories >= budget.Limits.MaxTiffDirectories) throw budget.Limit("MaxTiffDirectories", offset);
                for (var i = 0; i < directories; i++)
                { budget.Work(); if (visited[i] == offset) throw budget.Malformed(offset); }
                if (directories == capacity) throw budget.Malformed(offset);
                visited[directories] = offset;
                if (offset < 8 || (offset & 1) != 0) throw budget.Malformed(offset);
                var at = Range(offset, 2); var count = U16(at);
                if (count == 0) throw budget.Malformed(at);
                Range(offset + 2L, 12L * count + 4);
                Field[]? candidate = null;
                if (directories == selected)
                {
                    Reserve(64L + 32L * count); budget.Work(count);
                    candidate = new Field[count]; fields = candidate;
                }
                var previous = -1;
                for (var i = 0; i < count; i++)
                {
                    budget.Record(); var field = ParseField(at + 2 + i * 12);
                    if (field.Tag <= previous) throw budget.Malformed(at + 2 + i * 12);
                    previous = field.Tag;
                    if (candidate is not null) candidate[i] = field;
                }
                if (candidate is not null) found = true;
                offset = U32(at + 2 + count * 12); directories++;
            }
            if (!found) throw new ArgumentOutOfRangeException("pageIndex", "The selected TIFF directory does not exist.");
        }
        finally { visited = null; Release(visitedBytes); }
    }

    private Field ParseField(int at)
    {
        var tag = U16(at); var type = U16(at + 2); var count = U32(at + 4);
        var size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 0 };
        if (size == 0) throw budget.Unsupported(at + 2);
        var bytes = (long)size * count;
        var address = bytes <= 4 ? at + 8L : U32(at + 8);
        if (bytes > 4 && (address & 1) != 0) throw budget.Malformed(at + 8);
        return new(tag, type, count, Range(address, bytes));
    }

    private Field Find(int tag, bool required = false)
    {
        foreach (var field in fields)
        { budget.Work(); if (field.Tag == tag) return field; }
        if (required) throw budget.Malformed();
        return default;
    }
    private uint Value(Field field, long index = 0)
    {
        budget.Work();
        if (index < 0 || index >= field.Count) throw budget.Malformed(field.Data);
        return field.Type switch
        {
            3 => U16(field.Data + checked((int)index * 2)),
            4 => U32(field.Data + checked((int)index * 4)),
            _ => throw budget.Malformed(field.Data)
        };
    }
    private uint Scalar(int tag, uint fallback, bool required = false)
    {
        var field = Find(tag, required); if (field.Tag == 0) return fallback;
        if (field.Count != 1) throw budget.Malformed(field.Data);
        return Value(field);
    }
    private int Dimension(uint value)
    {
        if (value == 0) throw budget.Malformed();
        if (value > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension");
        return (int)value;
    }
    private void Configure()
    {
        sourceWidth = Dimension(Scalar(256, 0, true)); sourceHeight = Dimension(Scalar(257, 0, true));
        if ((long)sourceWidth * sourceHeight > budget.Limits.MaxImagePixels) throw budget.Limit("MaxImagePixels");
        compression = Small(Scalar(259, 1)); photometric = Small(Scalar(262, 0, true));
        samples = Small(Scalar(277, 1)); planar = Small(Scalar(284, 1));
        orientation = Small(Scalar(274, 1)); fillOrder = Small(Scalar(266, 1));
        predictor = Small(Scalar(317, 1)); t4 = Scalar(292, 0); t6 = Scalar(293, 0);
        if (samples < 1 || planar is < 1 or > 2 || orientation is < 1 or > 8 || fillOrder is < 1 or > 2)
            throw budget.Malformed();
        var bitField = Find(258); bits = bitField.Tag == 0 ? 1 : Small(Value(bitField));
        if (bitField.Tag != 0)
        {
            if (bitField.Count != samples) throw budget.Malformed(bitField.Data);
            for (var i = 0; i < samples; i++) if (Value(bitField, i) != bits) throw budget.Unsupported(bitField.Data);
        }
        if (photometric is < 0 or > 3) throw budget.Unsupported();
        Components = photometric is 2 or 3 ? 3 : 1;
        var sourceColors = photometric == 2 ? 3 : 1;
        var extras = Find(338);
        HasAlpha = samples == sourceColors + 1;
        if (samples != sourceColors && !HasAlpha) throw budget.Unsupported();
        if (extras.Tag != 0 && extras.Count != samples - sourceColors) throw budget.Malformed(extras.Data);
        if (HasAlpha && (extras.Tag == 0 || extras.Count != 1 || Value(extras) != 2)) throw budget.Unsupported();
        if (photometric == 3)
        {
            if (HasAlpha || bits is not (1 or 2 or 4 or 8)) throw budget.Unsupported();
            palette = Find(320, true);
            if (palette.Type != 3 || palette.Count != 3U * (1U << bits)) throw budget.Malformed(palette.Data);
            Precision = 16;
        }
        else
        {
            if (bits is not (1 or 2 or 4 or 8 or 16) || (photometric == 2 || HasAlpha) && bits is not (8 or 16))
                throw budget.Unsupported();
            Precision = bits;
        }
        var format = Find(339);
        if (format.Tag != 0)
        {
            if (format.Count != samples) throw budget.Malformed(format.Data);
            for (var i = 0; i < samples; i++) if (Value(format, i) != 1) throw budget.Unsupported(format.Data);
        }
        if (compression is not (1 or 32773 or 2 or 3 or 4 or 5)) throw budget.Unsupported();
        if (predictor is not (1 or 2)) throw budget.Unsupported();
        if (predictor == 2 && compression != 5) throw budget.Unsupported();
        if (compression is 2 or 3 or 4)
        {
            if (bits != 1 || samples != 1 || photometric > 1) throw budget.Malformed();
            if ((t4 & ~7U) != 0 || (t6 & ~2U) != 0) throw budget.Malformed();
            if ((t4 & 2) != 0 || (t6 & 2) != 0) throw budget.Unsupported();
        }
        foreach (var field in fields)
        {
            budget.Work();
            if (field.Tag is 254 && (Scalar(254, 0) & ~3U) != 0) throw budget.Unsupported(field.Data);
            if (field.Tag is not (254 or 255 or 256 or 257 or 258 or 259 or 262 or 266 or 269 or 270 or 271 or 272
                or 273 or 274 or 277 or 278 or 279 or 282 or 283 or 284 or 285 or 286 or 287 or 292 or 293
                or 296 or 297 or 305 or 306 or 315 or 316 or 317 or 320 or 322 or 323 or 324 or 325 or 338 or 339))
                throw budget.Unsupported(field.Data);
        }
        var tiled = Find(322).Tag != 0 || Find(323).Tag != 0 || Find(324).Tag != 0 || Find(325).Tag != 0;
        if (tiled)
        {
            if (Find(273).Tag != 0 || Find(278).Tag != 0 || Find(279).Tag != 0) throw budget.Malformed();
            blockWidth = Dimension(Scalar(322, 0, true)); blockHeight = Dimension(Scalar(323, 0, true));
            if ((blockWidth & 15) != 0 || (blockHeight & 15) != 0) throw budget.Malformed();
            offsets = Find(324, true); counts = Find(325, true);
        }
        else
        {
            blockWidth = sourceWidth; var rows = Scalar(278, uint.MaxValue);
            if (rows == 0) throw budget.Malformed();
            blockHeight = (int)Math.Min(rows, (uint)sourceHeight);
            offsets = Find(273, true); counts = Find(279, true);
        }
        across = (int)(((long)sourceWidth + blockWidth - 1) / blockWidth);
        down = (int)(((long)sourceHeight + blockHeight - 1) / blockHeight);
        var blocks = (long)across * down * (planar == 2 ? samples : 1);
        if (blocks > budget.Limits.MaxTiffBlocks) throw budget.Limit("MaxTiffBlocks");
        if (offsets.Count != blocks || counts.Count != blocks) throw budget.Malformed();
        for (var i = 0L; i < blocks; i++)
        { budget.Record(); var length = Value(counts, i); if (length == 0) throw budget.Malformed(); Range(Value(offsets, i), length); }
        Width = orientation >= 5 ? sourceHeight : sourceWidth; Height = orientation >= 5 ? sourceWidth : sourceHeight;
        if ((long)Width * Unit > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes");
        if ((long)Width * Height * Unit > budget.Limits.MaxImageDecodedBytes) throw budget.Limit("MaxImageDecodedBytes");
    }
    private int Small(uint value) => value <= int.MaxValue ? (int)value : throw budget.Unsupported();
    private int Range(long offset, long length)
    { if (offset < 0 || length < 0 || offset > input.Length || length > input.Length - offset) throw budget.Malformed(offset); return (int)offset; }
    private ushort U16(int at)
    { budget.Work(); var span = input.Span.Slice(Range(at, 2), 2); return little ? System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(span) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(span); }
    private uint U32(int at)
    { budget.Work(); var span = input.Span.Slice(Range(at, 4), 4); return little ? System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(span) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(span); }
    private void Reserve(long bytes) { budget.Reserve(bytes); storage += bytes; }
    private void Release(long bytes) { storage -= bytes; budget.Release(bytes); }
}
