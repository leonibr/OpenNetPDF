namespace OpenNetPdf;

internal sealed partial class Jpeg2000Decoder
{
    private sealed class Component
    {
        internal Style Style = null!;
        internal Quantization Quantization = null!;
        internal int Roi;
        internal Resolution[] Resolutions = null!;
        internal FixedInteger[]? Integers;
        internal double[]? Reals;
    }
    private sealed class Resolution
    {
        internal int Index;
        internal Precinct[] Precincts = null!;
    }
    private sealed class Precinct
    {
        internal long X, Y;
        internal Group[] Groups = null!;
    }
    private sealed class Band
    {
        internal int Orientation, Bits, Exponent, Mantissa, StorageX, StorageY;
        internal long X0, Y0, X1, Y1;
        internal double Step;
    }
    private sealed class Group
    {
        internal Band Band = null!;
        internal Block[] Blocks = null!;
        internal TagTree Inclusion = null!, ZeroPlanes = null!;
    }
    private sealed class Block
    {
        internal int Width, Height, X, Y, Passes, ZeroPlanes;
        internal long LBlock = 3;
        internal bool Included;
        internal Band Band = null!;
        internal Buffer<CodeSegment> Segments = null!;
    }
    private sealed class CodeSegment
    {
        internal int FirstPass, Passes, Length;
        internal bool Truncated;
        internal Buffer<ReadOnlyMemory<byte>> Pieces = null!;
    }
    private struct Packet
    {
        internal Precinct Precinct;
        internal int Component, Resolution, Layer;
        internal bool Visited;
    }
    private readonly record struct Contribution(CodeSegment? Segment, long Length);

    private static long Ceil(long value, long divisor) => value >= 0 ? (value + divisor - 1) / divisor : value / divisor;

    private void InitializeTile(Tile tile)
    {
        if (tile.Initialized) return;
        for (var p = 0; p < tile.Header.Progressions.Count; p++)
        { budget.Work(); if (tile.Header.Progressions.Items[p].LastLayer > tile.Header.Layers) throw Bad(); }
        tile.Components = Array<Component>(containerComponents, 8);
        long packetCount = 0;
        for (var c = 0; c < containerComponents; c++)
        {
            budget.Work(); Hold(128);
            var component = new Component
            {
                Style = tile.Header.Styles[c] ?? tile.Header.DefaultStyle ?? throw Bad(),
                Quantization = tile.Header.Quantizations[c] ?? tile.Header.DefaultQuantization ?? throw Bad(),
                Roi = tile.Header.Roi[c],
            };
            tile.Components[c] = component;
            var style = component.Style; var quant = component.Quantization;
            if (style.Transform == 1 && quant.Kind != 0) throw Bad();
            if (quant.Kind != 1 && quant.Values.Length < 1 + 3 * style.Levels) throw Bad();
            component.Resolutions = Array<Resolution>(style.Levels + 1, 8);
            for (var r = 0; r <= style.Levels; r++)
            {
                budget.Work(); Hold(64);
                var level = style.Levels - r;
                var scale = 1L << level;
                var rx0 = Ceil(tile.X0, scale); var ry0 = Ceil(tile.Y0, scale);
                var rx1 = Ceil(tile.X1, scale); var ry1 = Ceil(tile.Y1, scale);
                var pw = 1L << style.X[r]; var ph = 1L << style.Y[r];
                var firstX = rx0 / pw; var firstY = ry0 / ph;
                var across = rx1 == rx0 ? 0 : Ceil(rx1, pw) - firstX;
                var down = ry1 == ry0 ? 0 : Ceil(ry1, ph) - firstY;
                var count = checked(across * down);
                if (count > int.MaxValue) throw budget.Limit("MaxImageCodecScratchBytes");
                var resolution = new Resolution { Index = r, Precincts = Array<Precinct>((int)count, 8) };
                component.Resolutions[r] = resolution;
                packetCount = checked(packetCount + count * tile.Header.Layers);
                var bands = Array<Band>(r == 0 ? 1 : 3, 8);
                for (var b = 0; b < bands.Length; b++)
                    bands[b] = MakeBand(tile, component, r, r == 0 ? 0 : b + 1);
                for (var p = 0; p < count; p++)
                {
                    budget.Work(); Hold(96);
                    var px = firstX + p % across; var py = firstY + p / across;
                    var precinct = new Precinct
                    {
                        X = Math.Max(tile.X0, checked(px * pw * scale)),
                        Y = Math.Max(tile.Y0, checked(py * ph * scale)),
                        Groups = Array<Group>(bands.Length, 8),
                    };
                    resolution.Precincts[p] = precinct;
                    for (var b = 0; b < bands.Length; b++)
                    {
                        var band = bands[b];
                        var bw = r == 0 ? pw : pw / 2; var bh = r == 0 ? ph : ph / 2;
                        var x0 = Math.Max(band.X0, px * bw); var y0 = Math.Max(band.Y0, py * bh);
                        var x1 = Math.Min(band.X1, (px + 1) * bw); var y1 = Math.Min(band.Y1, (py + 1) * bh);
                        var cbw = 1L << Math.Min(style.BlockX, style.X[r] - (r == 0 ? 0 : 1));
                        var cbh = 1L << Math.Min(style.BlockY, style.Y[r] - (r == 0 ? 0 : 1));
                        var bx0 = x0 / cbw; var by0 = y0 / cbh;
                        var nx = x1 <= x0 ? 0 : (int)(Ceil(x1, cbw) - bx0);
                        var ny = y1 <= y0 ? 0 : (int)(Ceil(y1, cbh) - by0);
                        var blocks = checked(nx * ny);
                        if (blocks > budget.Limits.MaxJpxCodeBlocks - codeBlocks) throw budget.Limit("MaxJpxCodeBlocks");
                        codeBlocks += blocks;
                        Hold(128);
                        var group = new Group
                        {
                            Band = band, Blocks = Array<Block>(blocks, 8),
                            Inclusion = NewTagTree(nx, ny), ZeroPlanes = NewTagTree(nx, ny),
                        };
                        precinct.Groups[b] = group;
                        for (var k = 0; k < blocks; k++)
                        {
                            budget.Work(); Hold(192);
                            var bx = bx0 + k % nx; var by = by0 + k / nx;
                            var blockX = Math.Max(x0, bx * cbw); var blockY = Math.Max(y0, by * cbh);
                            group.Blocks[k] = new Block
                            {
                                Width = (int)(Math.Min(x1, (bx + 1) * cbw) - blockX),
                                Height = (int)(Math.Min(y1, (by + 1) * cbh) - blockY),
                                X = checked(band.StorageX + (int)(blockX - band.X0)),
                                Y = checked(band.StorageY + (int)(blockY - band.Y0)),
                                Band = band, Segments = new Buffer<CodeSegment>(this, 8),
                            };
                        }
                    }
                }
            }
        }
        if (tile.Header.Transform != 0)
        {
            if (Components != 3 || channelOrder![0] != 0 || channelOrder[1] != 1 || channelOrder[2] != 2 ||
                (HasAlpha && alphaChannel < 3)) throw Bad();
            var transform = tile.Components[0].Style.Transform;
            for (var c = 1; c < 3; c++)
                if (tile.Components[c].Style.Transform != transform) throw Bad();
        }
        if (packetCount > int.MaxValue) throw budget.Limit("MaxImageCodecScratchBytes");
        tile.Packets = Array<Packet>((int)packetCount, 32);
        var index = 0;
        for (var c = 0; c < containerComponents; c++)
            foreach (var resolution in tile.Components[c].Resolutions)
                foreach (var precinct in resolution.Precincts)
                    for (var layer = 0; layer < tile.Header.Layers; layer++)
                    {
                        budget.Work();
                        tile.Packets[index++] = new Packet { Precinct = precinct, Component = c, Resolution = resolution.Index, Layer = layer };
                    }
        tile.Initialized = true;
    }

    private Band MakeBand(Tile tile, Component component, int resolution, int orientation)
    {
        Hold(128);
        var style = component.Style;
        var level = style.Levels - resolution + (resolution == 0 ? 0 : 1);
        var scale = 1L << level;
        var ox = orientation & 1; var oy = orientation >> 1;
        var half = level == 0 ? 0 : scale / 2;
        var bandIndex = resolution == 0 ? 0 : 1 + (resolution - 1) * 3 + orientation - 1;
        var quant = component.Quantization;
        var value = quant.Values[quant.Kind == 1 ? 0 : bandIndex];
        var exponent = quant.Kind == 0 ? value >> 3 : value >> 11;
        var mantissa = quant.Kind == 0 ? 0 : value & 2047;
        if (quant.Kind == 1 && resolution != 0) exponent -= resolution - 1;
        var bits = exponent + quant.Guard - 1;
        if (bits < 0 || bits > 37) throw Bad();
        var outputScale = resolution == 0 ? scale : scale / 2;
        var lowWidth = resolution == 0 ? 0 : Ceil(tile.X1, scale) - Ceil(tile.X0, scale);
        var lowHeight = resolution == 0 ? 0 : Ceil(tile.Y1, scale) - Ceil(tile.Y0, scale);
        return new Band
        {
            Orientation = orientation, Bits = bits, Exponent = exponent, Mantissa = mantissa,
            X0 = Ceil(tile.X0 - half * ox, scale), X1 = Ceil(tile.X1 - half * ox, scale),
            Y0 = Ceil(tile.Y0 - half * oy, scale), Y1 = Ceil(tile.Y1 - half * oy, scale),
            StorageX = ox == 0 ? 0 : (int)lowWidth, StorageY = oy == 0 ? 0 : (int)lowHeight,
            Step = style.Transform == 1 ? 1 : Math.ScaleB(1 + mantissa / 2048.0,
                Precision + (orientation == 0 ? 0 : orientation == 3 ? 2 : 1) - exponent),
        };
    }

    private sealed class TagTree
    {
        internal int[] Values = null!, Low = null!, Widths = null!, Heights = null!, Offsets = null!;
        internal int Levels;
    }
    private TagTree NewTagTree(int width, int height)
    {
        Hold(128);
        var tree = new TagTree
        {
            Widths = Array<int>(16, 4), Heights = Array<int>(16, 4), Offsets = Array<int>(16, 4),
        };
        var nodes = 0;
        while (width != 0 && height != 0)
        {
            budget.Work();
            if (tree.Levels == 16) throw Bad();
            tree.Widths[tree.Levels] = width; tree.Heights[tree.Levels] = height; tree.Offsets[tree.Levels] = nodes;
            nodes = checked(nodes + width * height); tree.Levels++;
            if (width == 1 && height == 1) break;
            width = (width + 1) / 2; height = (height + 1) / 2;
        }
        tree.Values = Array<int>(nodes, 4); tree.Low = Array<int>(nodes, 4);
        for (var start = 0; start < nodes;)
        {
            var length = Math.Min(256, nodes - start); budget.Work(length);
            tree.Values.AsSpan(start, length).Fill(int.MaxValue); start += length;
        }
        return tree;
    }

    private bool DecodeTree(TagTree tree, int leaf, int threshold, ref HeaderBits bits)
    {
        if (tree.Levels == 0) throw Bad();
        var x = leaf % tree.Widths[0]; var y = leaf / tree.Widths[0];
        var low = 0;
        for (var level = tree.Levels - 1; level >= 0; level--)
        {
            budget.Work();
            var node = tree.Offsets[level] + (y >> level) * tree.Widths[level] + (x >> level);
            if (tree.Low[node] < low) { RememberNode(tree, node); tree.Low[node] = low; }
            while (tree.Low[node] < threshold && tree.Low[node] < tree.Values[node])
            {
                RememberNode(tree, node);
                if (bits.Bit() != 0) tree.Values[node] = tree.Low[node];
                else tree.Low[node]++;
            }
            low = tree.Low[node];
        }
        return tree.Values[leaf] < threshold;
    }

    private struct HeaderBits
    {
        private readonly Jpeg2000Decoder owner;
        internal readonly ReadOnlyMemory<byte> Data;
        internal int Position, End;
        private readonly bool packed;
        private int value, remaining;
        private bool previousFf;
        internal HeaderBits(Jpeg2000Decoder owner, ReadOnlyMemory<byte> data, int position, int end, bool packed)
        { this.owner = owner; Data = data; Position = position; End = end; this.packed = packed; value = remaining = 0; previousFf = false; }
        internal int Byte()
        {
            if (Position >= End) throw owner.HeaderEnd(packed, Position);
            return owner.Byte(Data, ref Position, End);
        }
        internal int Bit()
        {
            owner.budget.Work();
            if (remaining == 0)
            {
                value = Byte();
                remaining = previousFf ? 7 : 8;
                if (previousFf && (value & 128) != 0) throw owner.Bad(Position);
                previousFf = value == 255;
            }
            return (value >> --remaining) & 1;
        }
        internal int Bits(long count)
        {
            if (count < 0) throw owner.Bad(Position);
            // Redundant leading zero length bits are legal (B.10.7). Their
            // integer field width is not itself an unsupported codec variant.
            while (count > 31)
            { if (Bit() != 0) throw owner.Bad(Position); count--; }
            var result = 0;
            while (count-- != 0) result = (result << 1) | Bit();
            return result;
        }
        internal void Finish()
        {
            if (previousFf)
            {
                value = Byte();
                if ((value & 128) != 0) throw owner.Bad(Position);
            }
            remaining = 0; previousFf = false;
        }
        internal long Length(long count)
        {
            var result = 0L;
            while (count-- != 0)
            {
                var bit = Bit();
                result = result > (long.MaxValue >> 1) ? long.MaxValue : (result << 1) | (uint)bit;
            }
            return result;
        }
    }

    private void ReadPackets(Tile tile, ReadOnlyMemory<byte> packedMain, bool hasPackedMain)
    {
        var contributions = new Buffer<Contribution>(this, 16);
        nodeUndo ??= new Buffer<NodeUndo>(this, 24);
        blockUndo ??= new Buffer<BlockUndo>(this, 40);
        var packedPosition = 0;
        var bodyTruncated = false;
        for (var p = 0; p < tile.Streams.Count; p++)
        {
            var part = tile.Streams.Items[p];
            var finalPart = p == tile.Streams.Count - 1;
            var position = part.Start;
            var headerPosition = hasPackedMain ? part.HeaderStart : packedPosition;
            var headerEnd = hasPackedMain ? checked(part.HeaderStart + part.HeaderLength) : part.PackedAvailable;
            var packed = hasPackedMain || tile.Packed;
            var headerData = hasPackedMain ? packedMain : tile.PackedHeaders is not null
                ? new ReadOnlyMemory<byte>(tile.PackedHeaders.Items, 0, tile.PackedHeaders.Count) : code;
            var lengthIndex = 0;
            while (position < part.End || (hasPackedMain && headerPosition < headerEnd) ||
                (tile.Packed && finalPart && headerPosition < headerEnd) ||
                (part.Lengths is not null && lengthIndex < part.Lengths.Length))
            {
                budget.Work();
                if (++packets > budget.Limits.MaxJpxPackets) throw budget.Limit("MaxJpxPackets");
                budget.Record();
                var packetStart = position;
                var headerStart = headerPosition;
                var omitted = bodyTruncated;
                var packetIndex = -1;
                var headerComplete = false;
                var headerTruncated = false;
                var tailException = false;
                nodeUndo.Count = 0; blockUndo.Count = 0;
                journalHeader = finalPart && !omitted;
                try
                {
                    if (!packed) ReadSop(tile, ref position, part.End, false);
                    packetIndex = NextPacket(tile, part.Progressions);
                    if (packetIndex < 0) throw Bad(position);
                    var packet = tile.Packets![packetIndex];
                    var component = tile.Components![packet.Component];
                    var boundary = !packed ? part.End : hasPackedMain
                        ? NextHeaderBoundary(mainHeaderEnds!, mainHeaderEnds!.Length, headerPosition, headerEnd)
                        : NextHeaderBoundary(tile.PackedHeaderEnds!.Items, tile.PackedHeaderEnds.Count, headerPosition, headerEnd);
                    var bits = new HeaderBits(this, packed ? headerData : code,
                        packed ? headerPosition : position, boundary, packed);
                    contributions.Count = 0;
                    if (bits.Bit() != 0)
                    {
                        foreach (var group in packet.Precinct.Groups)
                            for (var k = 0; k < group.Blocks.Length; k++)
                            {
                                budget.Work();
                                var block = group.Blocks[k];
                                RememberBlock(block);
                                var included = block.Included ? bits.Bit() != 0 : DecodeTree(group.Inclusion, k, packet.Layer + 1, ref bits);
                                if (!included) continue;
                                if (!block.Included)
                                {
                                    var maximum = checked(block.Band.Bits + component.Roi);
                                    var zeros = 0;
                                    while (!DecodeTree(group.ZeroPlanes, k, zeros + 1, ref bits))
                                    { if (++zeros >= maximum) throw Bad(bits.Position); }
                                    block.ZeroPlanes = zeros; block.Included = true;
                                }
                                var passes = ReadPassCount(ref bits);
                                var bitPlanes = block.Band.Bits + component.Roi - block.ZeroPlanes;
                                if (passes > 3 * bitPlanes - 2 - block.Passes) throw Bad(bits.Position);
                                while (bits.Bit() != 0) block.LBlock = checked(block.LBlock + 1);
                                while (passes != 0)
                                {
                                    var added = Math.Min(SegmentLimit(block.Passes, component.Style.Flags), passes);
                                    var length = bits.Length(checked(block.LBlock + Log2(added)));
                                    CodeSegment? segment = null;
                                    if (!omitted)
                                    {
                                        if (block.Segments.Count != 0 && block.Segments.Items[block.Segments.Count - 1].Passes <
                                            SegmentLimit(block.Segments.Items[block.Segments.Count - 1].FirstPass, component.Style.Flags))
                                            segment = block.Segments.Items[block.Segments.Count - 1];
                                        else
                                        {
                                            Hold(128);
                                            segment = new CodeSegment { FirstPass = block.Passes, Pieces = new Buffer<ReadOnlyMemory<byte>>(this, 16) };
                                            block.Segments.Add(segment);
                                        }
                                        segment.Passes += added;
                                    }
                                    contributions.Add(new Contribution(segment, length));
                                    block.Passes += added; passes -= added;
                                }
                            }
                    }
                    bits.Finish();
                    if ((tile.Header.Flags & 4) != 0)
                    {
                        if (bits.Byte() != 255 || bits.Byte() != 0x92) throw Bad(bits.Position);
                        CountMarker();
                    }
                    headerComplete = true;
                    journalHeader = false;
                    if (packed) headerPosition = bits.Position; else position = bits.Position;
                    if (packed && !omitted)
                    {
                        var emptyBody = true;
                        for (var i = 0; i < contributions.Count; i++)
                        { budget.Work(); if (contributions.Items[i].Length != 0) emptyBody = false; }
                        ReadSop(tile, ref position, part.End, emptyBody);
                        if (!emptyBody && position == part.End && position == packetStart)
                        {
                            // Packed headers for wholly omitted packets may
                            // remain after a body-tail truncation. Their parsed
                            // state advances, but no absent codeword is created.
                            if (!finalPart) throw Bad(position);
                            for (var i = 0; i < contributions.Count; i++)
                            {
                                budget.Work();
                                contributions.Items[i] = new Contribution(null, contributions.Items[i].Length);
                            }
                            RestoreCodeSegments();
                            omitted = true; bodyTruncated = true;
                        }
                    }
                    for (var i = 0; i < contributions.Count; i++)
                    {
                        budget.Work();
                        var contribution = contributions.Items[i];
                        if (omitted) continue; // Validate headers, never invent absent codewords.
                        var available = part.End - position;
                        var actual = contribution.Length > available ? available : (int)contribution.Length;
                        var shortened = actual < contribution.Length;
                        if (shortened)
                        {
                            if (!finalPart) throw Bad(position);
                            bodyTruncated = true;
                            contribution.Segment!.Truncated = true;
                        }
                        if (actual != 0)
                        {
                            if (!shortened && code.Span[position + actual - 1] == 255) throw Bad(position);
                            contribution.Segment!.Pieces.Add(code.Slice(position, actual));
                            contribution.Segment.Length = checked(contribution.Segment.Length + actual);
                        }
                        position += actual;
                    }
                }
                catch (PacketHeaderEnd tail)
                {
                    journalHeader = false;
                    // PPM/PPT marker payloads must end on complete packet headers.
                    // Only an inline packet/header or body SOP prefix may be cut.
                    if (!finalPart || tail.Packed || tail.Position != part.End) throw Bad(tail.Position);
                    for (var i = 0; i < contributions.Count; i++)
                    { budget.Work(); contributions.Items[i] = default; }
                    contributions.Count = 0;
                    if (packed)
                    {
                        if (!headerComplete) throw Bad(tail.Position);
                        RestoreCodeSegments();
                    }
                    else
                    {
                        RollbackHeader();
                        packetIndex = -1;
                    }
                    position = part.End;
                    bodyTruncated = true; headerTruncated = true;
                    tailException = true;
                }
                finally { journalHeader = false; }
                if (tailException) Refund(256);
                var physicalLength = position - packetStart;
                if (part.Lengths is not null)
                {
                    if (lengthIndex < part.Lengths.Length)
                    { if (physicalLength != part.Lengths[lengthIndex++]) throw Bad(position); }
                    else if (!omitted || physicalLength != 0) throw Bad(position);
                }
                if (!headerTruncated && physicalLength == 0 && (!packed || headerPosition == headerStart)) throw Bad(position);
                if (packetIndex >= 0)
                { tile.Packets![packetIndex].Visited = true; tile.SopCount++; }
                if (headerTruncated && !packed) break;
            }
            if (position != part.End || (hasPackedMain && headerPosition != headerEnd) ||
                (part.Lengths is not null && lengthIndex != part.Lengths.Length)) throw Bad(position);
            packedPosition = headerPosition;
        }
        if (tile.Packed && packedPosition != tile.PackedHeaders!.Count) throw Bad();
    }

    private void ReadSop(Tile tile, ref int position, int end, bool emptyPackedBody)
    {
        if (position >= end || code.Span[position] != 255) return;
        if (position + 1 == end)
        {
            if ((tile.Header.Flags & 2) != 0) throw HeaderEnd(false, end);
            return;
        }
        if (code.Span[position + 1] != 0x91) return;
        if ((tile.Header.Flags & 2) == 0) throw Bad(position);
        var probe = position + 2;
        ReadOnlySpan<byte> expected = [0, 4, (byte)(tile.SopCount >> 8), (byte)tile.SopCount];
        for (var i = 0; i < expected.Length; i++)
        {
            if (probe == end) { CountMarker(); throw HeaderEnd(false, end); }
            var value = Byte(code, ref probe, end);
            if (value == expected[i]) continue;
            if (i >= 2 && emptyPackedBody) return;
            throw Bad(probe - 1);
        }
        CountMarker(); position = probe;
    }

    private int ReadPassCount(ref HeaderBits bits)
    {
        if (bits.Bit() == 0) return 1;
        if (bits.Bit() == 0) return 2;
        var value = bits.Bits(2);
        if (value != 3) return value + 3;
        value = bits.Bits(5);
        return value == 31 ? bits.Bits(7) + 37 : value + 6;
    }
    private static int Log2(int value)
    { var result = 0; while ((value >>= 1) != 0) result++; return result; }
    private static int SegmentLimit(int firstPass, int flags)
    {
        if ((flags & 4) != 0) return 1;
        if ((flags & 1) == 0) return int.MaxValue;
        if (firstPass < 10) return 10 - firstPass;
        return firstPass % 3 == 1 ? 2 : 1;
    }

    private int NextPacket(Tile tile, int availableProgressions)
    {
        while (tile.ProgressionIndex < availableProgressions)
        {
            if (tile.SortedProgression != tile.ProgressionIndex)
            {
                SortPackets(tile, tile.Header.Progressions.Items[tile.ProgressionIndex].Order);
                tile.SortedProgression = tile.ProgressionIndex;
            }
            var volume = tile.Header.Progressions.Items[tile.ProgressionIndex];
            while (tile.PacketIndex < tile.Packets!.Length)
            {
                budget.Work();
                var index = tile.PacketIndex++;
                var packet = tile.Packets[index];
                if (!packet.Visited && packet.Layer < volume.LastLayer && packet.Resolution >= volume.FirstResolution &&
                    packet.Resolution < volume.LastResolution && packet.Component >= volume.FirstComponent && packet.Component < volume.LastComponent)
                    return index;
            }
            tile.ProgressionIndex++;
        }
        return -1;
    }

    private int ComparePacket(Packet left, Packet right, int order)
    {
        budget.Work();
        int compare;
        switch (order)
        {
            case 0:
                if ((compare = left.Layer.CompareTo(right.Layer)) != 0) return compare;
                if ((compare = left.Resolution.CompareTo(right.Resolution)) != 0) return compare;
                if ((compare = left.Component.CompareTo(right.Component)) != 0) return compare;
                break;
            case 1:
                if ((compare = left.Resolution.CompareTo(right.Resolution)) != 0) return compare;
                if ((compare = left.Layer.CompareTo(right.Layer)) != 0) return compare;
                if ((compare = left.Component.CompareTo(right.Component)) != 0) return compare;
                break;
            case 2:
                if ((compare = left.Resolution.CompareTo(right.Resolution)) != 0) return compare;
                break;
            case 4:
                if ((compare = left.Component.CompareTo(right.Component)) != 0) return compare;
                break;
        }
        if ((compare = left.Precinct.Y.CompareTo(right.Precinct.Y)) != 0) return compare;
        if ((compare = left.Precinct.X.CompareTo(right.Precinct.X)) != 0) return compare;
        if ((compare = left.Component.CompareTo(right.Component)) != 0) return compare;
        if ((compare = left.Resolution.CompareTo(right.Resolution)) != 0) return compare;
        return left.Layer.CompareTo(right.Layer);
    }
    private void SortPackets(Tile tile, int order)
    {
        // Iterative heapsort needs no unaccounted comparer or recursion stack.
        var values = tile.Packets!;
        for (var root = values.Length / 2 - 1; root >= 0; root--) Sift(values, root, values.Length, order);
        for (var end = values.Length - 1; end > 0; end--)
        {
            budget.Work(); (values[0], values[end]) = (values[end], values[0]);
            Sift(values, 0, end, order);
        }
        tile.PacketIndex = 0;
    }
    private void Sift(Packet[] values, int root, int count, int order)
    {
        while (root < count / 2)
        {
            budget.Work();
            var child = root * 2 + 1;
            if (child + 1 < count && ComparePacket(values[child], values[child + 1], order) < 0) child++;
            if (ComparePacket(values[root], values[child], order) >= 0) return;
            (values[root], values[child]) = (values[child], values[root]); root = child;
        }
    }
}
