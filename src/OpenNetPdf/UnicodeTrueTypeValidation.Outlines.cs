using System.Buffers.Binary;

namespace OpenNetPdf;

internal sealed partial class UnicodeTrueTypeValidation
{
    private void AddEdge(int child, int field)
    {
        if (edgeCount >= limits.MaxSubsetEdges) Limit("MaxSubsetEdges");
        var capacity = edgeChildren?.Length ?? 0;
        if (edgeCount == capacity)
        {
            var nextCapacity = (int)Math.Min(Math.Min(limits.MaxSubsetEdges, Array.MaxLength), Math.Max(8L, 2L * capacity));
            if (nextCapacity <= capacity) Limit("MaxSubsetEdges");
            var nextChildren = Integers(nextCapacity); var nextFields = Integers(nextCapacity);
            for (var i = 0; i < edgeCount; i++)
            { ChargeValidation(2); nextChildren[i] = edgeChildren![i]; nextFields[i] = edgeFields![i]; }
            edgeChildren = nextChildren; edgeFields = nextFields;
            if (capacity != 0) Release(2 * ArrayStorage(capacity, 4));
        }
        ChargeValidation(2); edgeChildren![edgeCount] = child; edgeFields![edgeCount++] = field;
    }
        private void ValidateGraph()
        {
            for (var root = 0; root < glyphCount; root++)
            {
                ChargeValidation(1);
                if (graphColors![root] != 0) continue;
                var depth = 0;
                graphNodes![0] = root; graphNext![0] = edgeStarts![root]; graphColors[root] = 1;
                while (depth >= 0)
                {
                    ChargeValidation(1);
                    var node = graphNodes[depth];
                    var edge = graphNext[depth];
                    if (edge == edgeStarts[node + 1])
                    {
                        if (edgeStarts[node] != edgeStarts[node + 1])
                        {
                            var points = 0; var contours = 0; var nesting = 0;
                            for (var at = edgeStarts[node]; at < edgeStarts[node + 1]; at++)
                            {
                                ChargeValidation(1);
                                var member = edgeChildren![at];
                                var record = edgeFields![at] - 2;
                                var componentFlags = UInt16(record);
                                if ((componentFlags & 2) == 0)
                                {
                                    var args = record + 4;
                                    var argCursor = args;
                                    var spanEnd = glyfBegin + glyphOffsets![node + 1];
                                    var parentPoint = (componentFlags & 1) != 0 ? GlyphWord(ref argCursor, spanEnd) : GlyphByte(ref argCursor, spanEnd);
                                    var childPointField = argCursor;
                                    var childPoint = (componentFlags & 1) != 0 ? GlyphWord(ref argCursor, spanEnd) : GlyphByte(ref argCursor, spanEnd);
                                    if (parentPoint >= points + 4) throw Malformed(args);
                                    if (childPoint >= expandedPoints![member] + 4) throw Malformed(childPointField);
                                }
                                if (expandedPoints![member] > maxCompositePoints - points) throw Malformed(maxpBegin + 10);
                                if (expandedContours![member] > maxCompositeContours - contours) throw Malformed(maxpBegin + 12);
                                points += expandedPoints[member]; contours += expandedContours[member];
                                nesting = Math.Max(nesting, expandedDepth![member] + 1);
                                if (nesting > maxComponentDepth) throw Malformed(maxpBegin + 30);
                                if (nesting > limits.MaxSubsetDepth) Limit("MaxSubsetDepth");
                            }
                            expandedPoints![node] = points; expandedContours![node] = contours; expandedDepth![node] = nesting;
                        }
                        graphColors[node] = 2; depth--; continue;
                    }
                    graphNext[depth]++;
                    var child = edgeChildren![edge];
                    if (graphColors[child] == 1) throw Malformed(edgeFields![edge]);
                    if (graphColors[child] == 2) continue;
                    if (depth + 1 > limits.MaxSubsetDepth) Limit("MaxSubsetDepth");
                    depth++;
                    graphNodes[depth] = child; graphNext[depth] = edgeStarts[child]; graphColors[child] = 1;
                }
            }
        }

        private void GlyphHeaders()
        {
            for (var gid = 0; gid < glyphCount; gid++)
            {
                checkpoint();
                ChargeValidation(1);
                edgeStarts![gid] = edgeCount;
                var begin = glyfBegin + glyphOffsets![gid];
                var end = glyfBegin + glyphOffsets[gid + 1];
                if (begin == end) continue;
                if (end - begin < 10) throw Malformed(begin);
                OrderedBox(begin + 2);
                var contours = unchecked((short)UInt16(begin));
                if (contours < 0) { Components(begin, end); continue; }
                if (contours > maxSimpleContours) throw Malformed(maxpBegin + 8);
                var cursor = begin + 10;
                if (contours == 0 && cursor == end) continue;
                if (2 * contours + 2 > end - cursor) throw Malformed(cursor);
                var previous = -1;
                for (var i = 0; i < contours; i++)
                {
                    var point = UInt16(cursor); cursor += 2;
                    if (point <= previous || point == 65535) throw Malformed(cursor - 2);
                    previous = point;
                }
                if (previous + 1 > maxSimplePoints) throw Malformed(maxpBegin + 6);
                expandedPoints![gid] = previous + 1; expandedContours![gid] = contours;
                var instructionField = cursor;
                var instructions = UInt16(cursor); cursor += 2;
                if (instructions > end - cursor) throw Malformed(instructionField);
                if (instructions > maxInstructions) throw Malformed(maxpBegin + 26);
                for (var at = 0; at < instructions; at += 1024)
                    Visit(cursor + at, Math.Min(1024, instructions - at));
                cursor += instructions;
                SimpleFlags(previous + 1, begin, ref cursor, end);
            }
            edgeStarts![glyphCount] = edgeCount;
        }

        private void Components(int begin, int end)
        {
            var cursor = begin + 10;
            var count = 0;
            ushort flags;
            var instructions = false;
            do
            {
                checkpoint();
                ChargeValidation(1);
                var flagField = cursor;
                flags = GlyphWord(ref cursor, end);
                var shapes = flags & 0x00c8;
                if ((flags & 0xe010) != 0 || (shapes != 0 && (shapes & (shapes - 1)) != 0) ||
                    (flags & 0x1800) == 0x1800) throw Malformed(flagField);
                var childField = cursor;
                var child = GlyphWord(ref cursor, end);
                if (child >= glyphCount) throw Malformed(childField);
                if ((flags & 2) == 0 && count == 0) throw Malformed(flagField);
                if (++count > maxComponentElements) throw Malformed(maxpBegin + 28);
                AddEdge(child, childField);
                if ((flags & 1) != 0) { GlyphWord(ref cursor, end); GlyphWord(ref cursor, end); }
                else { GlyphByte(ref cursor, end); GlyphByte(ref cursor, end); }
                var transforms = shapes == 8 ? 1 : shapes == 64 ? 2 : shapes == 128 ? 4 : 0;
                for (var i = 0; i < transforms; i++) GlyphWord(ref cursor, end);
                instructions |= (flags & 0x0100) != 0;
            }
            while ((flags & 32) != 0);
            if (instructions)
            {
                var field = cursor;
                var bytes = GlyphWord(ref cursor, end);
                if (bytes > end - cursor) throw Malformed(field);
                if (bytes > maxInstructions) throw Malformed(maxpBegin + 26);
                for (var at = 0; at < bytes; at += 1024) Visit(cursor + at, Math.Min(1024, bytes - at));
            }
        }

        private ushort GlyphWord(ref int cursor, int end)
        {
            Visit(cursor, 2);
            if (end - cursor < 2) throw Malformed(cursor);
            var value = (ushort)((data[cursor] << 8) | data[cursor + 1]); cursor += 2;
            return value;
        }

        private void SimpleFlags(int points, int begin, ref int cursor, int end)
        {
            if (points == 0) return;
            var storage = ArrayStorage(points);
            Reserve(storage);
            byte[]? flags = null;
            Exception? primary = null;
            try
            {
                checkpoint();
                ChargeValidation(points);
                checkpoint(); flags = new byte[points];
                var count = 0;
                while (count < points)
                {
                    var field = cursor;
                    var flag = GlyphByte(ref cursor, end);
                    if ((flag & 0x80) != 0) throw Malformed(field);
                    var repeat = 0;
                    if ((flag & 8) != 0)
                    {
                        var repeatField = cursor;
                        repeat = GlyphByte(ref cursor, end);
                        if (repeat >= points - count) throw Malformed(repeatField);
                    }
                    ChargeValidation(repeat + 1);
                    for (var i = 0; i <= repeat; i++) flags[count++] = flag;
                }
                var coordinateBytes = 0;
                for (var start = 0; start < flags.Length; start += 128)
                {
                    var chunk = flags.AsSpan(start, Math.Min(128, flags.Length - start));
                    ChargeValidation(chunk.Length);
                    coordinateBytes += CoordinateBytes(chunk, 2, 16) + CoordinateBytes(chunk, 4, 32);
                }
                if (coordinateBytes > end - cursor) throw Malformed(cursor);
                var x = CoordinateAxis(flags, true, ref cursor, end);
                var y = CoordinateAxis(flags, false, ref cursor, end);
                if (x.Min != unchecked((short)UInt16(begin + 2))) throw Malformed(begin + 2);
                if (y.Min != unchecked((short)UInt16(begin + 4))) throw Malformed(begin + 4);
                if (x.Max != unchecked((short)UInt16(begin + 6))) throw Malformed(begin + 6);
                if (y.Max != unchecked((short)UInt16(begin + 8))) throw Malformed(begin + 8);
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                flags = null;
                ReleaseScratch(storage, primary);
            }
        }

        private (int Min, int Max) CoordinateAxis(byte[] flags, bool x, ref int cursor, int end)
        {
            var value = 0; var minimum = int.MaxValue; var maximum = int.MinValue;
            var shortBit = x ? 2 : 4; var sameBit = x ? 16 : 32;
            for (var start = 0; start < flags.Length; start += 128)
            {
                var chunk = flags.AsSpan(start, Math.Min(128, flags.Length - start));
                ChargeValidation(chunk.Length);
                int bytes = CoordinateBytes(chunk, shortBit, sameBit);
                if (bytes > end - cursor) throw Malformed(cursor);
                Visit(cursor, bytes);
                foreach (var flag in chunk)
                {
                    var delta = 0;
                    if ((flag & shortBit) != 0)
                    {
                        delta = data[cursor++];
                        if ((flag & sameBit) == 0) delta = -delta;
                    }
                    else if ((flag & sameBit) == 0)
                    {
                        delta = BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(cursor));
                        cursor += 2;
                    }
                    value = checked(value + delta);
                    minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
                }
            }
            return (minimum, maximum);
        }

        private static int CoordinateBytes(ReadOnlySpan<byte> flags, int shortBit, int sameBit)
        {
            int bytes = 0;
            foreach (var flag in flags)
                bytes += (flag & shortBit) != 0 ? 1 : (flag & sameBit) != 0 ? 0 : 2;
            return bytes;
        }

        private byte GlyphByte(ref int cursor, int end)
        {
            Visit(cursor, 1);
            if (cursor >= end) throw Malformed(cursor);
            return data[cursor++];
        }

}
