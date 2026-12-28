namespace OpenNetPdf;

// Managed Part-1 decoder. The input is owned by the invoking image operation;
// all decoder-owned capacities are charged to that same operation's budget.
internal sealed partial class Jpeg2000Decoder : IImageRowDecoder
{
    private readonly ImageCodecBudget budget;
    private ReadOnlyMemory<byte> input, code;
    private long held;
    private bool disposed, failed, complete, entered, readingCode;
    private int codeOrigin, markers;
    private int nextRow, containerComponents, containerPrecision, alphaChannel = -1;
    private int alphaAssociations;
    private int[]? channelOrder;
    private Tile[]? tiles;
    private int tilesAcross, tilesDown;
    private long imageX, imageY, imageRight, imageBottom, tileX, tileY, tileWidth, tileHeight;
    private Header? mainHeader;
    private int[]? mainHeaderEnds;
    private int tileParts, codeBlocks, packets;

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int Components { get; private set; }
    public int Precision { get; private set; }
    public bool HasAlpha => alphaChannel >= 0;
    internal bool HasEmbeddedAlpha => HasAlpha;
    internal bool HasUnassociatedAlpha => HasAlpha && alphaAssociations == 8;
    internal PdfDecodedImageColor ContainerColor => Components == 1 ? PdfDecodedImageColor.Gray : PdfDecodedImageColor.Rgb;
    private int Channels => Components + (HasAlpha ? 1 : 0);

    internal static Jpeg2000Decoder Open(ReadOnlyMemory<byte> input, ImageCodecBudget budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        budget.Check();
        if (input.Length > budget.Limits.MaxImageEncodedBytes) throw budget.Limit("MaxImageEncodedBytes");
        budget.Reserve(512);
        Jpeg2000Decoder? decoder = null;
        var entered = false;
        try
        {
            budget.Enter(); entered = true;
            decoder = new Jpeg2000Decoder(input, budget);
            decoder.entered = true;
            decoder.ReadContainer();
            decoder.readingCode = true;
            decoder.ReadCodeStream();
            return decoder;
        }
        catch (Exception primary)
        {
            try
            {
                if (decoder is null)
                { if (entered) budget.Leave(); budget.Release(512); }
                else decoder.Dispose();
            }
            catch (Exception cleanup) { primary.Data["ImageCodecCleanupException"] = cleanup; }
            throw;
        }
    }

    private Jpeg2000Decoder(ReadOnlyMemory<byte> input, ImageCodecBudget budget)
    { this.input = input; this.budget = budget; held = 512; }

    private void Hold(long bytes)
    {
        budget.Reserve(bytes);
        held = checked(held + bytes);
    }

    private void Refund(long bytes)
    { held -= bytes; budget.Release(bytes); }

    private void Refund(long bytes, Exception? primary)
    {
        if (primary is null) { Refund(bytes); return; }
        try { Refund(bytes); }
        catch (Exception cleanup) { primary.Data["ImageCodecCleanupException"] = cleanup; }
    }

    private T[] Array<T>(int count, int elementBytes)
    {
        if (count < 0 || count > System.Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes");
        var charge = checked(32L + (long)count * elementBytes);
        Hold(charge);
        try
        {
            budget.Work(checked((long)count * elementBytes));
            var result = new T[count];
            budget.Check();
            return result;
        }
        catch (Exception primary) { Refund(charge, primary); throw; }
    }

    private int Byte(ReadOnlyMemory<byte> source, ref int position, int end)
    {
        budget.Work();
        if (position >= end) throw Bad(position);
        return source.Span[position++];
    }
    private int U16(ReadOnlyMemory<byte> source, ref int position, int end) =>
        (Byte(source, ref position, end) << 8) | Byte(source, ref position, end);
    private uint U32(ReadOnlyMemory<byte> source, ref int position, int end) =>
        ((uint)U16(source, ref position, end) << 16) | (uint)U16(source, ref position, end);
    private ulong U64(ReadOnlyMemory<byte> source, ref int position, int end) =>
        ((ulong)U32(source, ref position, end) << 32) | U32(source, ref position, end);
    private PdfException Bad(long? offset = null) => budget.Malformed(offset.HasValue && readingCode ? offset + codeOrigin : offset);
    private PdfException Unselected(long? offset = null) => budget.Unsupported(offset.HasValue && readingCode ? offset + codeOrigin : offset);

    private readonly record struct Box(uint Type, int Start, int End, bool ExtendsEof);
    private Box ReadBox(ref int position, int end, bool parentReachesEof)
    {
        budget.Enter();
        try
        {
            budget.Record();
            var start = position;
            var length = (ulong)U32(input, ref position, end);
            var extendsEof = length == 0;
            var type = U32(input, ref position, end);
            if (length == 1) length = U64(input, ref position, end);
            else if (length == 0)
            {
                if (!parentReachesEof) throw Bad(start);
                length = (ulong)(end - start);
            }
            if (length < (ulong)(position - start) || length > (ulong)(end - start)) throw Bad(start);
            return new Box(type, position, checked(start + (int)length), extendsEof);
        }
        finally { budget.Leave(); }
    }

    private void ReadContainer()
    {
        if (input.Length >= 4)
        {
            budget.Work(4);
            if (input.Span[0] == 255 && input.Span[1] == 0x4F && input.Span[2] == 255 && input.Span[3] == 0x51)
                throw Unselected(0);
        }
        var position = 0;
        var signature = ReadBox(ref position, input.Length, true);
        if (signature.Type != 0x6A502020 || signature.Start != 8 || signature.End != 12 ||
            U32(input, ref position, signature.End) != 0x0D0A870A) throw Bad(0);
        var fileType = ReadBox(ref position, input.Length, true);
        if (fileType.Type != 0x66747970 || fileType.End - position < 12 || ((fileType.End - position) & 3) != 0) throw Bad(position);
        var brand = U32(input, ref position, fileType.End);
        _ = U32(input, ref position, fileType.End); // Minor versions remain parseable (I.5.2).
        if (brand != 0x6A703220) throw Unselected(position - 8);
        var compatible = false;
        while (position < fileType.End)
        {
            var entry = U32(input, ref position, fileType.End);
            if (entry == 0x6A703220) compatible = true;
            else if (entry is not (0x4A325030 or 0x4A325031)) throw Unselected(position - 4);
        }
        if (!compatible) throw Bad(position);
        var headerSeen = false; var codeSeen = false;
        while (position < input.Length)
        {
            var box = ReadBox(ref position, input.Length, true);
            switch (box.Type)
            {
                case 0x6A703268: // jp2h
                    if (headerSeen || codeSeen) throw Bad(position);
                    ReadImageHeader(box, box.ExtendsEof);
                    headerSeen = true;
                    break;
                case 0x6A703263: // jp2c
                    if (!headerSeen || codeSeen) throw Bad(position);
                    code = input.Slice(box.Start, box.End - box.Start);
                    codeOrigin = box.Start;
                    codeSeen = true;
                    break;
                case 0x6A502020: case 0x66747970: throw Bad(position);
                default: SkipMetadata(box); break;
            }
            position = box.End;
        }
        if (!headerSeen || !codeSeen) throw Bad(position);
    }

    private void ReadImageHeader(Box parent, bool parentReachesEof)
    {
        budget.Enter();
        try
        {
            var position = parent.Start;
            var image = ReadBox(ref position, parent.End, parentReachesEof);
            if (image.Type != 0x69686472 || image.End - position != 14) throw Bad(position);
            var height = U32(input, ref position, image.End);
            var width = U32(input, ref position, image.End);
            containerComponents = U16(input, ref position, image.End);
            var bits = Byte(input, ref position, image.End);
            if (Byte(input, ref position, image.End) != 7) throw Unselected(position - 1);
            var unknownColor = Byte(input, ref position, image.End);
            var intellectualProperty = Byte(input, ref position, image.End);
            if (unknownColor > 1 || intellectualProperty > 1 || width == 0 || height == 0 || containerComponents == 0 || containerComponents > 16384) throw Bad(position);
            if (width > budget.Limits.MaxImageDimension || height > budget.Limits.MaxImageDimension) throw budget.Limit("MaxImageDimension");
            if ((ulong)width * height > (ulong)budget.Limits.MaxImagePixels) throw budget.Limit("MaxImagePixels");
            Width = (int)width; Height = (int)height;
            if (containerComponents > 4) throw Unselected(position);
            if (bits != 255) containerPrecision = UnsignedPrecision(bits, position);
            var bpccSeen = false; var colorSeen = false; var definitionsSeen = false;
            var colorFinished = false; var resolutionSeen = false;
            channelOrder = Array<int>(containerComponents, 4);
            for (var i = 0; i < channelOrder.Length; i++) channelOrder[i] = i;
            while (position < parent.End)
            {
                var box = ReadBox(ref position, parent.End, parentReachesEof);
                if (colorSeen && box.Type != 0x636F6C72) colorFinished = true;
                switch (box.Type)
                {
                    case 0x69686472: throw Bad(position);
                    case 0x62706363:
                        if (bpccSeen || bits != 255 || box.End - position != containerComponents) throw Bad(position);
                        for (var i = 0; i < containerComponents; i++)
                        {
                            var precision = UnsignedPrecision(Byte(input, ref position, box.End), position);
                            if (i == 0) containerPrecision = precision;
                            else if (precision != containerPrecision) throw Unselected(position);
                        }
                        bpccSeen = true;
                        break;
                    case 0x636F6C72:
                        if (colorFinished) throw Bad(position);
                        if (Byte(input, ref position, box.End) != 1) throw Unselected(position - 1);
                        if (box.End - position != 6) throw Bad(position);
                        if (Byte(input, ref position, box.End) != 0 || Byte(input, ref position, box.End) != 0) throw Bad(position);
                        var color = U32(input, ref position, box.End);
                        var channels = color switch { 16 => 3, 17 => 1, _ => throw Unselected(position - 4) };
                        if (colorSeen && channels != Components) throw Bad(position);
                        Components = channels; colorSeen = true;
                        break;
                    case 0x63646566:
                        if (definitionsSeen) throw Bad(position);
                        ReadChannelDefinitions(ref position, box.End);
                        definitionsSeen = true;
                        break;
                    case 0x70636C72: case 0x636D6170: throw Unselected(position);
                    case 0x72657320:
                        if (resolutionSeen) throw Bad(position);
                        ReadResolution(box, box.ExtendsEof); resolutionSeen = true;
                        break;
                    default: SkipMetadata(box); break;
                }
                position = box.End;
            }
            if (!colorSeen || (bits == 255 && !bpccSeen)) throw Bad(position);
            Precision = containerPrecision;
            if (containerComponents != Components + (HasAlpha ? 1 : 0)) throw Unselected(position);
            if (HasAlpha && !definitionsSeen) throw Bad(position);
            if (HasAlpha && (alphaAssociations & 8) == 0 && alphaAssociations != (1 << Components) - 1)
                throw Unselected(position);
            // With cdef, every selected color association must be defined once.
            if (definitionsSeen)
            {
                for (var i = 0; i < Components; i++) if (channelOrder![i] < 0) throw Bad(position);
            }
            var rowBytes = checked((long)Width * Channels * (Precision <= 8 ? 1 : 2));
            if (rowBytes > budget.Limits.MaxImageRowBytes) throw budget.Limit("MaxImageRowBytes");
        }
        finally { budget.Leave(); }
    }

    private int UnsignedPrecision(int bits, int position)
    {
        var precision = (bits & 127) + 1;
        if (precision > 38) throw Bad(position);
        if ((bits & 128) != 0 || precision > 16) throw Unselected(position);
        return precision;
    }

    private void ReadChannelDefinitions(ref int position, int end)
    {
        var count = U16(input, ref position, end);
        if (count == 0 || end - position != count * 6) throw Bad(position);
        for (var i = 0; i < channelOrder!.Length; i++) channelOrder[i] = -1;
        var colorChannels = 0;
        for (var i = 0; i < count; i++)
        {
            budget.Record();
            var channel = U16(input, ref position, end);
            var type = U16(input, ref position, end);
            var association = U16(input, ref position, end);
            if (channel >= containerComponents) throw Bad(position);
            if (type == 0)
            {
                if (association == 0 || association > 3 || association > containerComponents || channel == alphaChannel) throw Bad(position);
                if (channelOrder[association - 1] >= 0 && channelOrder[association - 1] != channel) throw Bad(position);
                if ((colorChannels & (1 << channel)) != 0 && channelOrder[association - 1] != channel) throw Unselected(position);
                channelOrder[association - 1] = channel;
                colorChannels |= 1 << channel;
            }
            else if (type == 1 && association <= 3)
            {
                if ((colorChannels & (1 << channel)) != 0) throw Bad(position);
                if (alphaChannel >= 0 && alphaChannel != channel) throw Unselected(position);
                var mask = association == 0 ? 8 : 1 << (association - 1);
                alphaChannel = channel; alphaAssociations |= mask;
            }
            else throw Unselected(position);
        }
    }

    private void ReadResolution(Box parent, bool parentReachesEof)
    {
        budget.Enter();
        try
        {
        var position = parent.Start;
        var capture = false; var display = false;
        while (position < parent.End)
        {
            var box = ReadBox(ref position, parent.End, parentReachesEof);
            if (box.Type is not (0x72657363 or 0x72657364)) throw Unselected(position);
            if (box.End - position != 10 || (box.Type == 0x72657363 ? capture : display)) throw Bad(position);
            _ = U16(input, ref position, box.End);
            if (U16(input, ref position, box.End) == 0) throw Bad(position);
            _ = U16(input, ref position, box.End);
            if (U16(input, ref position, box.End) == 0) throw Bad(position);
            _ = Byte(input, ref position, box.End); _ = Byte(input, ref position, box.End);
            if (box.Type == 0x72657363) capture = true; else display = true;
        }
        if (!capture && !display) throw Bad(position);
        }
        finally { budget.Leave(); }
    }

    private void SkipMetadata(Box box)
    {
        if (box.Type is not (0x786D6C20 or 0x75756964 or 0x75696E66 or 0x6A703269 or 0x66726565 or 0x736B6970))
            throw Unselected(box.Start);
        if (box.Type == 0x75756964 && box.End - box.Start < 16) throw Bad(box.Start);
        budget.Work(box.End - box.Start);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        input = default; code = default; tiles = null; mainHeader = null; channelOrder = null;
        nodeUndo = null; blockUndo = null;
        mainHeaderEnds = null;
        if (entered) { entered = false; budget.Leave(); }
        var bytes = held; held = 0;
        budget.Release(bytes);
    }
}
