namespace PdfLibrary;

internal sealed partial class Jpeg2000Decoder
{
    private sealed class Style
    {
        internal int Levels, BlockX, BlockY, Flags, Transform;
        internal byte[] X = null!, Y = null!;
    }
    private sealed class Quantization
    {
        internal int Kind, Guard;
        internal ushort[] Values = null!;
    }
    private readonly record struct Progression(int FirstResolution, int FirstComponent,
        int LastLayer, int LastResolution, int LastComponent, int Order);
    private sealed class Header
    {
        internal Style? DefaultStyle;
        internal Quantization? DefaultQuantization;
        internal Style?[] Styles = null!;
        internal Quantization?[] Quantizations = null!;
        internal int[] Roi = null!;
        internal int Layers, Order, Transform, Flags;
        internal Buffer<Progression> Progressions = null!;
        internal bool HasCod, HasQcd, HasPoc, HasCrg;
        internal int OwnStyles, OwnQuantizations, OwnRoi;
    }
    private sealed class Tile
    {
        internal Header Header = null!;
        internal int Index, Parts, ExpectedParts, SopCount, SortedProgression = -1;
        internal long X0, Y0, X1, Y1;
        internal Buffer<Part> Streams = null!;
        internal Buffer<byte>? PackedHeaders;
        internal Buffer<int>? PackedHeaderEnds;
        internal Component[]? Components;
        internal Packet[]? Packets;
        internal int ProgressionIndex, PacketIndex;
        internal bool TilePoc, Packed, Initialized, Decoded;
        internal long PlaneCharge;
    }
    private readonly record struct Part(int Start, int End, int Progressions, int PackedAvailable,
        int[]? Lengths, int HeaderStart, int HeaderLength);
    private sealed class Buffer<T>
    {
        private readonly Jpeg2000Decoder owner;
        private readonly int elementBytes;
        internal T[] Items = System.Array.Empty<T>();
        internal int Count;
        internal Buffer(Jpeg2000Decoder owner, int elementBytes)
        { this.owner = owner; this.elementBytes = elementBytes; owner.Hold(128); }
        internal void Add(T item)
        {
            if (Count == Items.Length) Grow();
            owner.budget.Work(); Items[Count++] = item;
        }
        private void Grow()
        {
            if (Items.Length == System.Array.MaxLength) throw owner.budget.Limit("MaxImageCodecScratchBytes");
            var capacity = Items.Length == 0 ? 4 : (int)Math.Min(System.Array.MaxLength, (long)Items.Length * 2);
            var replacement = owner.Array<T>(capacity, elementBytes);
            for (var start = 0; start < Count;)
            {
                var count = Math.Min(256, Count - start);
                owner.budget.Work((long)count * elementBytes);
                Items.AsSpan(start, count).CopyTo(replacement.AsSpan(start, count));
                start += count;
            }
            var oldCapacity = Items.Length;
            Items = replacement;
            if (oldCapacity != 0) owner.Refund(32L + (long)oldCapacity * elementBytes);
        }
    }

    private Header NewHeader(Header? parent)
    {
        Hold(256);
        var header = new Header
        {
            Styles = Array<Style?>(containerComponents, 8),
            Quantizations = Array<Quantization?>(containerComponents, 8),
            Roi = Array<int>(containerComponents, 4),
            Progressions = new Buffer<Progression>(this, 24),
        };
        if (parent is null) return header;
        header.DefaultStyle = parent.DefaultStyle; header.DefaultQuantization = parent.DefaultQuantization;
        header.Layers = parent.Layers; header.Order = parent.Order;
        header.Transform = parent.Transform; header.Flags = parent.Flags;
        for (var i = 0; i < containerComponents; i++)
        {
            budget.Work();
            header.Styles[i] = parent.Styles[i]; header.Quantizations[i] = parent.Quantizations[i];
            header.Roi[i] = parent.Roi[i];
        }
        return header;
    }

    private void ReadCodeStream()
    {
        var position = 0;
        if (Marker(ref position, code.Length) != 0xFF4F || Marker(ref position, code.Length) != 0xFF51) throw Bad(position);
        ReadSize(ref position);
        mainHeader = NewHeader(null);
        var packedMain = Array<ReadOnlyMemory<byte>>(256, 16);
        var packedMainCount = 0;
        var mainLengths = Array<ReadOnlyMemory<byte>>(256, 16);
        var mainLengthsCount = 0;
        var tileLengths = new Buffer<(int Tile, uint Length)>(this, 8);
        var tlmFragments = Array<ReadOnlyMemory<byte>>(256, 16); var tlmCount = 0;
        while (PeekMarker(position, code.Length) != 0xFF90)
        {
            var marker = Marker(ref position, code.Length);
            var end = SegmentEnd(ref position, code.Length);
            if (marker == 0xFF60) ReadIndexedBytes(ref position, end, packedMain, ref packedMainCount);
            else if (marker == 0xFF57)
            {
                if ((code.Span[end - 1] & 128) != 0) throw Bad(position);
                ReadIndexedBytes(ref position, end, mainLengths, ref mainLengthsCount);
            }
            else if (marker == 0xFF55)
                ReadIndexedBytes(ref position, end, tlmFragments, ref tlmCount);
            else ReadFunctional(mainHeader, marker, ref position, end, true, true);
            if (position != end) throw Bad(position);
        }
        for (var fragmentIndex = 0; fragmentIndex < tlmCount; fragmentIndex++)
        {
            var fragment = tlmFragments[fragmentIndex]; var fragmentPosition = 0;
            if (fragment.IsEmpty) throw Bad(position);
            {
                var flags = Byte(fragment, ref fragmentPosition, fragment.Length);
                if (fragmentPosition == fragment.Length) throw Bad(position);
                if ((flags & 0x8F) != 0 || (flags & 0x30) == 0x30) throw Bad(position);
                var tileBytes = (flags >> 4) & 3;
                while (fragmentPosition < fragment.Length)
                {
                    var tile = tileBytes == 0 ? tileLengths.Count : tileBytes == 1 ? Byte(fragment, ref fragmentPosition, fragment.Length) : U16(fragment, ref fragmentPosition, fragment.Length);
                    var length = (flags & 0x40) == 0 ? (uint)U16(fragment, ref fragmentPosition, fragment.Length) : U32(fragment, ref fragmentPosition, fragment.Length);
                    if (tile >= tiles!.Length || length < 14) throw Bad(position);
                    tileLengths.Add((tile, length));
                }
            }
        }
        if (!mainHeader.HasCod || !mainHeader.HasQcd) throw Bad(position);
        var packedBytes = JoinIndexed(packedMain, packedMainCount);
        mainHeaderEnds = Array<int>(packedMainCount, 4);
        var packedEnd = 0;
        for (var i = 0; i < packedMainCount; i++)
        { budget.Work(); packedEnd = checked(packedEnd + packedMain[i].Length); mainHeaderEnds[i] = packedEnd; }
        var lengthsBytes = JoinIndexed(mainLengths, mainLengthsCount);
        var packedPosition = 0; var lengthsPosition = 0;
        while (PeekMarker(position, code.Length) == 0xFF90)
        {
            budget.Work();
            if (++tileParts > budget.Limits.MaxJpxTileParts) throw budget.Limit("MaxJpxTileParts");
            var start = position;
            _ = Marker(ref position, code.Length);
            var end = SegmentEnd(ref position, code.Length);
            if (end - position != 8) throw Bad(position);
            var index = U16(code, ref position, end);
            var length = U32(code, ref position, end);
            var partIndex = Byte(code, ref position, end);
            var partCount = Byte(code, ref position, end);
            if (index >= tiles!.Length || (length != 0 && (length < 14 || length > code.Length - start))) throw Bad(position);
            var tile = tiles[index];
            if (tile is null)
            {
                Hold(256);
                tile = new Tile { Index = index, Header = NewHeader(mainHeader), Streams = new Buffer<Part>(this, 32) };
                var tx = index % tilesAcross; var ty = index / tilesAcross;
                tile.X0 = Math.Max(imageX, checked(tileX + tx * tileWidth));
                tile.Y0 = Math.Max(imageY, checked(tileY + ty * tileHeight));
                tile.X1 = Math.Min(imageRight, checked(tileX + (tx + 1L) * tileWidth));
                tile.Y1 = Math.Min(imageBottom, checked(tileY + (ty + 1L) * tileHeight));
                tiles[index] = tile;
            }
            if (partIndex != tile.Parts || (partCount != 0 && (partCount <= partIndex || (tile.ExpectedParts != 0 && tile.ExpectedParts != partCount)))) throw Bad(position);
            if (partCount != 0) tile.ExpectedParts = partCount;
            var partEnd = length == 0 ? code.Length - 2 : checked(start + (int)length);
            if (tileLengths.Count != 0)
            {
                if (tileParts > tileLengths.Count || tileLengths.Items[tileParts - 1].Tile != index || tileLengths.Items[tileParts - 1].Length != partEnd - start) throw Bad(position);
            }
            var ppt = Array<ReadOnlyMemory<byte>>(256, 16); var pptCount = 0;
            var plt = Array<ReadOnlyMemory<byte>>(256, 16); var pltCount = 0;
            var pocInHeader = false;
            while (PeekMarker(position, partEnd) != 0xFF93)
            {
                var marker = Marker(ref position, partEnd);
                end = SegmentEnd(ref position, partEnd);
                if (marker == 0xFF61) ReadIndexedBytes(ref position, end, ppt, ref pptCount);
                else if (marker == 0xFF58)
                {
                    if ((code.Span[end - 1] & 128) != 0) throw Bad(position);
                    ReadIndexedBytes(ref position, end, plt, ref pltCount);
                }
                else
                {
                    if (marker == 0xFF5F)
                    {
                        if (pocInHeader || (tile.Parts != 0 && !tile.TilePoc)) throw Bad(position);
                        pocInHeader = true;
                        if (tile.Parts == 0) tile.TilePoc = true;
                    }
                    ReadFunctional(tile.Header, marker, ref position, end, false, tile.Parts == 0);
                }
                if (position != end) throw Bad(position);
            }
            _ = Marker(ref position, partEnd);
            if (tile.Parts == 0)
            {
                if (!tile.TilePoc && mainHeader.HasPoc)
                    for (var i = 0; i < mainHeader.Progressions.Count; i++) tile.Header.Progressions.Add(mainHeader.Progressions.Items[i]);
                if (tile.Header.Progressions.Count == 0)
                    tile.Header.Progressions.Add(new Progression(0, 0, tile.Header.Layers, 33, containerComponents, tile.Header.Order));
            }
            var packedStart = 0; var packedLength = 0;
            if (packedMainCount != 0)
            {
                if (pptCount != 0) throw Bad(position);
                var wordEnd = NextHeaderBoundary(mainHeaderEnds, mainHeaderEnds.Length, packedPosition, packedBytes.Length);
                if (wordEnd - packedPosition < 4) throw Bad(position);
                var n = U32(packedBytes, ref packedPosition, packedBytes.Length);
                if (packedPosition == wordEnd && n != 0) throw Bad(position);
                if (n > packedBytes.Length - packedPosition) throw Bad(position);
                packedStart = packedPosition; packedLength = (int)n;
                packedPosition += packedLength;
            }
            if (pptCount != 0)
            {
                tile.PackedHeaders ??= new Buffer<byte>(this, 1);
                tile.PackedHeaderEnds ??= new Buffer<int>(this, 4);
                for (var i = 0; i < pptCount; i++)
                {
                    if (ppt[i].IsEmpty) throw Bad(position);
                    for (var j = 0; j < ppt[i].Length; j++) tile.PackedHeaders.Add(ppt[i].Span[j]);
                    tile.PackedHeaderEnds.Add(tile.PackedHeaders.Count);
                }
                tile.Packed = true;
            }
            else if (tile.Parts == 0 && packedMainCount == 0) tile.Packed = false;
            var localLengths = JoinIndexed(plt, pltCount);
            var packetLengths = localLengths.Length == 0 ? null : ReadPacketLengths(localLengths);
            if (mainLengthsCount != 0)
            {
                var n = Byte(lengthsBytes, ref lengthsPosition, lengthsBytes.Length);
                if (n > lengthsBytes.Length - lengthsPosition) throw Bad(position);
                var expected = ReadPacketLengths(lengthsBytes.Slice(lengthsPosition, n));
                lengthsPosition += n;
                if (packetLengths is not null)
                {
                    if (expected.Length != packetLengths.Length) throw Bad(position);
                    for (var i = 0; i < expected.Length; i++) { budget.Work(); if (expected[i] != packetLengths[i]) throw Bad(position); }
                }
                else packetLengths = expected;
            }
            tile.Streams.Add(new Part(position, partEnd, tile.Header.Progressions.Count,
                tile.PackedHeaders?.Count ?? 0, packetLengths, packedStart, packedLength));
            tile.Parts++;
            position = partEnd;
            if (length == 0 && PeekMarker(position, code.Length) != 0xFFD9) throw Bad(position);
        }
        if (Marker(ref position, code.Length) != 0xFFD9 || position != code.Length ||
            packedPosition != packedBytes.Length || lengthsPosition != lengthsBytes.Length ||
            (tileLengths.Count != 0 && tileLengths.Count != tileParts)) throw Bad(position);
        for (var i = 0; i < tiles!.Length; i++)
        {
            budget.Work();
            var tile = tiles[i];
            if (tile is null || (tile.ExpectedParts != 0 && tile.Parts != tile.ExpectedParts)) throw Bad(position);
            InitializeTile(tile);
            ReadPackets(tile, packedBytes, packedMainCount != 0);
        }
    }

    private int Marker(ref int position, int end)
    {
        CountMarker();
        if (Byte(code, ref position, end) != 255) throw Bad(position);
        int second;
        do { second = Byte(code, ref position, end); } while (second == 255);
        if (second < 0x4F) throw Bad(position);
        return 0xFF00 | second;
    }
    private void CountMarker()
    {
        budget.Record();
        if (++markers > budget.Limits.MaxImageMarkers) throw budget.Limit("MaxImageMarkers");
    }
    private int PeekMarker(int position, int end)
    {
        if (position >= end || code.Span[position] != 255) throw Bad(position);
        do { budget.Work(); position++; } while (position < end && code.Span[position] == 255);
        if (position >= end || code.Span[position] < 0x4F) throw Bad(position);
        return 0xFF00 | code.Span[position];
    }
    private int SegmentEnd(ref int position, int enclosingEnd)
    {
        var length = U16(code, ref position, enclosingEnd);
        if (length < 2 || length - 2 > enclosingEnd - position) throw Bad(position);
        return position + length - 2;
    }

    private void ReadSize(ref int position)
    {
        var end = SegmentEnd(ref position, code.Length);
        var capabilities = U16(code, ref position, end);
        // Rsiz profiles do not alter the Part-1 decoding operations. Part-2
        // capability signalling is outside this selected codestream profile.
        if ((capabilities & 0x8000) != 0) throw Unselected(position - 2);
        imageRight = U32(code, ref position, end); imageBottom = U32(code, ref position, end);
        imageX = U32(code, ref position, end); imageY = U32(code, ref position, end);
        tileWidth = U32(code, ref position, end); tileHeight = U32(code, ref position, end);
        tileX = U32(code, ref position, end); tileY = U32(code, ref position, end);
        var components = U16(code, ref position, end);
        if (imageRight <= imageX || imageBottom <= imageY || tileWidth == 0 || tileHeight == 0 ||
            tileX > imageX || tileY > imageY || tileX + tileWidth <= imageX || tileY + tileHeight <= imageY ||
            imageRight - imageX != Width || imageBottom - imageY != Height || components != containerComponents ||
            end - position != 3 * components) throw Bad(position);
        for (var i = 0; i < components; i++)
        {
            if (UnsignedPrecision(Byte(code, ref position, end), position) != Precision) throw Bad(position);
            var x = Byte(code, ref position, end); var y = Byte(code, ref position, end);
            if (x == 0 || y == 0) throw Bad(position);
            if (x != 1 || y != 1) throw Unselected(position);
        }
        var across = (imageRight - tileX + tileWidth - 1) / tileWidth;
        var down = (imageBottom - tileY + tileHeight - 1) / tileHeight;
        if (across * down > 65535) throw Bad(position);
        if (across * down > budget.Limits.MaxJpxTiles) throw budget.Limit("MaxJpxTiles");
        tilesAcross = (int)across; tilesDown = (int)down;
        tiles = Array<Tile>(checked(tilesAcross * tilesDown), 8);
    }

    private void ReadFunctional(Header header, int marker, ref int position, int end, bool main, bool firstPart)
    {
        switch (marker)
        {
            case 0xFF52:
                if (!firstPart || header.HasCod) throw Bad(position);
                header.Flags = Byte(code, ref position, end);
                if ((header.Flags & ~7) != 0) throw Bad(position);
                header.Order = Byte(code, ref position, end);
                header.Layers = U16(code, ref position, end);
                header.Transform = Byte(code, ref position, end);
                if (header.Order > 4 || header.Layers == 0 || header.Transform > 1) throw Bad(position);
                if (header.Layers > budget.Limits.MaxJpxLayers) throw budget.Limit("MaxJpxLayers");
                if (header.Transform != 0 && containerComponents < 3) throw Bad(position);
                header.DefaultStyle = ReadStyle(ref position, end, (header.Flags & 1) != 0);
                if (!main) for (var i = 0; i < containerComponents; i++)
                    if ((header.OwnStyles & (1 << i)) == 0) header.Styles[i] = null;
                header.HasCod = true;
                break;
            case 0xFF53:
                if (!firstPart) throw Bad(position);
                var component = Byte(code, ref position, end);
                if (component >= containerComponents || (header.OwnStyles & (1 << component)) != 0) throw Bad(position);
                header.OwnStyles |= 1 << component;
                var flags = Byte(code, ref position, end);
                if (flags > 1) throw Bad(position);
                header.Styles[component] = ReadStyle(ref position, end, flags != 0);
                break;
            case 0xFF5C:
                if (!firstPart || header.HasQcd) throw Bad(position);
                header.DefaultQuantization = ReadQuantization(ref position, end);
                if (!main) for (var i = 0; i < containerComponents; i++)
                    if ((header.OwnQuantizations & (1 << i)) == 0) header.Quantizations[i] = null;
                header.HasQcd = true;
                break;
            case 0xFF5D:
                if (!firstPart) throw Bad(position);
                component = Byte(code, ref position, end);
                if (component >= containerComponents || (header.OwnQuantizations & (1 << component)) != 0) throw Bad(position);
                header.OwnQuantizations |= 1 << component;
                header.Quantizations[component] = ReadQuantization(ref position, end);
                break;
            case 0xFF5E:
                if (!firstPart) throw Bad(position);
                component = Byte(code, ref position, end);
                if (component >= containerComponents || (header.OwnRoi & (1 << component)) != 0 || Byte(code, ref position, end) != 0) throw Bad(position);
                header.OwnRoi |= 1 << component;
                header.Roi[component] = Byte(code, ref position, end);
                break;
            case 0xFF5F:
                if ((end - position) == 0 || (end - position) % 7 != 0 || (main && header.HasPoc)) throw Bad(position);
                while (position < end)
                {
                    var r0 = Byte(code, ref position, end); var c0 = Byte(code, ref position, end);
                    var layer = U16(code, ref position, end);
                    var r1 = Byte(code, ref position, end); var c1 = Byte(code, ref position, end);
                    var order = Byte(code, ref position, end);
                    if (c1 == 0) c1 = 256;
                    if (r0 > 32 || r1 <= r0 || r1 > 33 || c0 >= containerComponents || c1 <= c0 || c1 > containerComponents || layer == 0 || order > 4) throw Bad(position);
                    header.Progressions.Add(new Progression(r0, c0, layer, r1, c1, order));
                }
                header.HasPoc = true;
                break;
            case 0xFF64:
                var registration = U16(code, ref position, end);
                if (registration > 1) throw Bad(position);
                budget.Work(end - position); position = end;
                break;
            case 0xFF63:
                if (!main || header.HasCrg || end - position != 4 * containerComponents) throw Bad(position);
                // A.9.1 is rendering registration, with no effect on decoded
                // component values. Original encoded bytes retain these facts.
                for (var i = 0; i < containerComponents; i++)
                { _ = U16(code, ref position, end); _ = U16(code, ref position, end); }
                header.HasCrg = true;
                break;
            case >= 0xFF30 and <= 0xFF3F:
                budget.Work(end - position); position = end;
                break;
            default: throw Unselected(position - 4);
        }
    }

    private Style ReadStyle(ref int position, int end, bool precincts)
    {
        Hold(128);
        var style = new Style();
        style.Levels = Byte(code, ref position, end);
        if (style.Levels > 32) throw Bad(position);
        if (style.Levels > budget.Limits.MaxJpxDecompositionLevels) throw budget.Limit("MaxJpxDecompositionLevels");
        style.BlockX = Byte(code, ref position, end) + 2;
        style.BlockY = Byte(code, ref position, end) + 2;
        style.Flags = Byte(code, ref position, end);
        style.Transform = Byte(code, ref position, end);
        if (style.BlockX > 10 || style.BlockY > 10 || style.BlockX + style.BlockY > 12 || (style.Flags & ~63) != 0 || style.Transform > 1) throw Bad(position);
        if (end - position != (precincts ? style.Levels + 1 : 0)) throw Bad(position);
        style.X = Array<byte>(style.Levels + 1, 1); style.Y = Array<byte>(style.Levels + 1, 1);
        for (var i = 0; i <= style.Levels; i++)
        {
            var value = precincts ? Byte(code, ref position, end) : 255;
            style.X[i] = (byte)(value & 15); style.Y[i] = (byte)(value >> 4);
            if (i != 0 && (style.X[i] == 0 || style.Y[i] == 0)) throw Bad(position);
        }
        return style;
    }

    private Quantization ReadQuantization(ref int position, int end)
    {
        Hold(128);
        var flags = Byte(code, ref position, end);
        var kind = flags & 31;
        if (kind > 2) throw Bad(position);
        var unit = kind == 0 ? 1 : 2;
        if ((end - position) % unit != 0 || end == position) throw Bad(position);
        var count = (end - position) / unit;
        if ((kind == 1 && count != 1) || count > 97) throw Bad(position);
        var quant = new Quantization { Kind = kind, Guard = flags >> 5, Values = Array<ushort>(count, 2) };
        for (var i = 0; i < count; i++)
        {
            var value = unit == 1 ? Byte(code, ref position, end) : U16(code, ref position, end);
            if (kind == 0 && (value & 7) != 0) throw Bad(position);
            quant.Values[i] = (ushort)value;
        }
        return quant;
    }

    private void ReadIndexedBytes(ref int position, int end, ReadOnlyMemory<byte>[] fragments, ref int count)
    {
        var index = Byte(code, ref position, end);
        if (!fragments[index].IsEmpty || end == position) throw Bad(position);
        fragments[index] = code.Slice(position, end - position);
        count++;
        budget.Work(end - position); position = end;
    }
    private ReadOnlyMemory<byte> JoinIndexed(ReadOnlyMemory<byte>[] fragments, int count)
    {
        if (count == 0) return ReadOnlyMemory<byte>.Empty;
        var length = 0;
        for (var i = 0; i < count; i++)
        { budget.Work(); if (fragments[i].IsEmpty) throw Bad(); length = checked(length + fragments[i].Length); }
        var result = Array<byte>(length, 1); var offset = 0;
        for (var i = 0; i < count; i++)
        {
            for (var start = 0; start < fragments[i].Length;)
            {
                var size = Math.Min(512, fragments[i].Length - start);
                budget.Work(size);
                fragments[i].Span.Slice(start, size).CopyTo(result.AsSpan(offset + start, size)); start += size;
            }
            offset += fragments[i].Length;
        }
        return result;
    }
    private int[] ReadPacketLengths(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.IsEmpty) return System.Array.Empty<int>();
        var count = 0;
        for (var i = 0; i < bytes.Length; i++) { budget.Work(); if ((bytes.Span[i] & 128) == 0) count++; }
        if (count == 0 || (bytes.Span[^1] & 128) != 0) throw Bad();
        var result = Array<int>(count, 4); var value = 0; var index = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            budget.Work();
            var b = bytes.Span[i];
            if (value > int.MaxValue >> 7) throw Bad();
            value = (value << 7) | (b & 127);
            if ((b & 128) == 0) { result[index++] = value; value = 0; }
        }
        return result;
    }
}
