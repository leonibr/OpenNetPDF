using System.Buffers.Binary;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private FontMetrics ValidateFontProgram(byte[] program, int length, PdfFontOptions limits,
        CancellationToken token, long started, ref long work, out long retainedMetrics, string operation = "EmbedTrueTypeFont", bool openType = false)
    {
        retainedMetrics = 0;
        CheckBoundary(token, started, options.Deadline, operation);
        const long temporary = 8192;
        if (temporary > options.MaxAccountedStorageBytes - liveStorage)
            throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
        liveStorage += temporary;
        FontValidation? validation = null;
        try
        {
            validation = new FontValidation(this, program, length, limits, token, started, work, operation);
            validation.OpenType = openType;
            validation.Directory();
            var metrics = validation.Metrics();
            if (metrics.IsCff) retainedMetrics = validation.ReserveRetainedMetrics(metrics);
            return metrics;
        }
        finally
        {
            if (validation is not null) work = validation.Work;
            var storage = validation?.Storage ?? 0;
            validation = null;
            liveStorage -= storage - retainedMetrics;
            liveStorage -= temporary;
        }
    }

    private sealed partial class FontValidation(PdfDocumentBuilder owner, byte[] data, int length,
        PdfFontOptions limits, CancellationToken token, long started, long work, string operation,
        Action? importBoundary = null)
    {
        internal ReaderBudget? Extraction;
        private const int ChecksumWords = 64;
        internal Action<long>? ExternalWork;
        internal Action<long>? ExternalStorage;
        private void ChargeValidation(long amount)
        {
            if (ExternalWork is null) owner.ChargeFontWork(amount, ref Work, token, started, operation);
            else
            {
                if (Extraction is not null) Extraction.Work(amount);
                else { importBoundary?.Invoke(); ExternalWork(amount); }
                Work = checked(Work + amount);
            }
        }
        internal bool OpenType;
        internal bool IsCff;
        internal long Work = work;
        internal long Storage;

        internal void Directory()
        {
            IsCff = OpenType && UInt32(0) == 0x4f54544f;
            if (!IsCff && UInt32(0) != 0x00010000)
                throw new PdfException("UnsupportedFeature", operation, featureId: OpenType ? "PDF-013" : "PDF-012", sourceOffset: 0);
            var count = UInt16(4);
            tableCount = count;
            if (count > limits.MaxTables)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxTables", "PDF-080", 4);
            var directoryEnd = 12 + 16 * count;
            if (count == 0 || directoryEnd > length) throw Malformed(4);
            for (var i = 0; i < count; i++)
            {
                var entry = 12 + 16 * i;
                var tag = UInt32(entry);
                var begin = UInt32(entry + 8);
                var bytes = UInt32(entry + 12);
                if (begin < directoryEnd || begin % 4 != 0 || (ulong)begin + bytes > (ulong)length)
                    throw Malformed(entry + 8);
                for (var prior = 0; prior < i; prior++)
                {
                    if (UInt32(12 + 16 * prior) == tag) throw Malformed(entry);
                    var oldBegin = UInt32(20 + 16 * prior);
                    var oldBytes = UInt32(24 + 16 * prior);
                    if (bytes != 0 && oldBytes != 0 && (ulong)begin < (ulong)oldBegin + oldBytes &&
                        (ulong)oldBegin < (ulong)begin + bytes) throw Malformed(entry + 8);
                }
            }
            // Keep the contribution of each complete, aligned table word.
            // Partial words, gaps and directory bytes still need a separate visit.
            bool combine = ExternalWork is not null && count <= 64 && operation is "Render" or "RenderAsync";
            uint contribution = 0;
            var adjustment = 0;
            for (var i = 0; i < count; i++)
            {
                var entry = 12 + 16 * i;
                var head = UInt32(entry) == 0x68656164;
                var begin = (int)UInt32(entry + 8);
                var bytes = (int)UInt32(entry + 12);
                if (head) adjustment = begin + 8;
                uint sum = 0;
                for (var at = 0; at < bytes;)
                {
                    // Keep the head adjustment word on the scalar path.
                    if ((!head || at >= 12) && TryAddWords(begin, bytes, ref at, ref sum)) continue;
                    var word = PaddedWord(begin + at, Math.Min(4, bytes - at));
                    if (combine && bytes - at >= 4) contribution = unchecked(contribution + word);
                    if (head && at == 8) word = 0;
                    sum = unchecked(sum + word);
                    at += 4;
                }
                if (sum != UInt32(entry + 4)) throw Malformed(entry + 4);
            }
            uint whole = contribution;
            for (int next = 0; next < length;)
            {
                int gapEnd = length, resume = length;
                if (combine)
                {
                    for (int i = 0; i < count; i++)
                    {
                        int begin = (int)UInt32(20 + 16 * i);
                        if (begin < next || begin >= gapEnd) continue;
                        int aligned = (int)UInt32(24 + 16 * i) & ~3;
                        if (aligned == 0) continue;
                        gapEnd = begin;
                        resume = begin + aligned;
                    }
                }
                for (int at = next; at < gapEnd;)
                {
                    if (TryAddWords(0, gapEnd, ref at, ref whole)) continue;
                    whole = unchecked(whole + PaddedWord(at, Math.Min(4, gapEnd - at)));
                    at += 4;
                }
                next = resume;
            }
            if (whole != 0xb1b0afba) throw Malformed(adjustment);
            if (IsCff) { CffDirectory(count); return; }
            for (var i = 0; i < count; i++)
            {
                var entry = 12 + 16 * i;
                if (UInt32(entry) is 0x66766172 or 0x67766172 or 0x43464620 or 0x43464632 or
                    0x434f4c52 or 0x43424454 or 0x73626978 or 0x53564720)
                    throw Unsupported(entry);
            }
            Head(count);
            HorizontalMetrics(count);
            Locations(count);
            GlyphHeaders();
            ValidateGraph();
            Cmap(count);
            Names(count);
            Post(count);
            Rights(count);
        }

        private void Post(int count)
        {
            var (begin, bytes) = Table(count, 0x706f7374);
            if (bytes < 4) throw Malformed(begin);
            var version = UInt32(begin);
            if (version is not (0x00020000 or 0x00030000)) throw Unsupported(begin);
            if (bytes < 32) throw Malformed(begin);
            Visit(begin + 4, 28);
            if (version == 0x00030000) return;
            if (bytes < 34) throw Malformed(begin + 32);
            var names = UInt16(begin + 32);
            if (names != glyphCount) throw Malformed(begin + 32);
            if (34 + 2 * names > bytes) throw Malformed(begin + 32);
            var highest = 257;
            for (var i = 0; i < names; i++)
            {
                var index = UInt16(begin + 34 + 2 * i);
                if (index > 32767) throw Malformed(begin + 34 + 2 * i);
                highest = Math.Max(highest, index);
            }
            var cursor = begin + 34 + 2 * names;
            for (var i = 258; i <= highest; i++)
            {
                var size = GlyphByte(ref cursor, begin + bytes);
                if (size > begin + bytes - cursor) throw Malformed(cursor - 1);
                Visit(cursor, size); cursor += size;
            }
        }

        private void Names(int count)
        {
            var (begin, bytes) = Table(count, 0x6e616d65);
            if (bytes < 6) throw Malformed(begin);
            var format = UInt16(begin);
            if (format > 1) throw Unsupported(begin);
            var records = UInt16(begin + 2);
            var strings = UInt16(begin + 4);
            var recordEnd = 6 + 12 * records;
            if (recordEnd > bytes || strings > bytes) throw Malformed(begin + 2);
            var languages = 0;
            if (format == 1)
            {
                if (recordEnd > bytes - 2) throw Malformed(begin + recordEnd);
                languages = UInt16(begin + recordEnd);
                recordEnd += 2;
                if (recordEnd + 4 * languages > bytes) throw Malformed(begin + recordEnd);
                for (var i = 0; i < languages; i++)
                {
                    var entry = begin + recordEnd + 4 * i;
                    var size = UInt16(entry); var offset = UInt16(entry + 2);
                    if (offset + size > bytes - strings || (size & 1) != 0) throw Malformed(entry);
                }
                recordEnd += 4 * languages;
            }
            if (strings < recordEnd) throw Malformed(begin + 4);
            var selected = -1; var selectedLength = 0;
            for (var i = 0; i < records; i++)
            {
                var entry = begin + 6 + 12 * i;
                var platform = UInt16(entry); var encoding = UInt16(entry + 2);
                var language = UInt16(entry + 4); var name = UInt16(entry + 6);
                var size = UInt16(entry + 8); var offset = UInt16(entry + 10);
                if (offset + size > bytes - strings) throw Malformed(entry + 10);
                if (format == 1 && language >= 0x8000 && language - 0x8000 >= languages) throw Malformed(entry + 4);
                if (name != 6 || (platform != 0 && !(platform == 3 && (encoding is 0 or 1 or 10)))) continue;
                if (size == 0 || size > 126 || (size & 1) != 0) throw Malformed(entry + 8);
                var value = begin + strings + offset;
                for (var at = 0; at < size; at += 2)
                {
                    var character = UInt16(value + at);
                    if (character < 33 || character > 126 || character is 91 or 93 or 40 or 41 or 123 or 125 or 60 or 62 or 47 or 37)
                        throw Malformed(value + at);
                    if (selected >= 0 && (size != selectedLength || character != UInt16(selected + at))) throw Malformed(value + at);
                }
                selected = value; selectedLength = size;
            }
            if (selected < 0) throw Unsupported(begin);
        }

        private void Cmap(int count)
        {
            var (begin, bytes) = Table(count, 0x636d6170);
            if (bytes < 4) throw Malformed(begin);
            if (UInt16(begin) != 0) throw Unsupported(begin);
            var records = UInt16(begin + 2);
            if (4 + 8 * records > bytes) throw Malformed(begin + 2);
            var selected = false;
            var firstMapping = -1;
            for (var i = 0; i < records; i++)
            {
                var entry = begin + 4 + 8 * i;
                var platform = UInt16(entry); var encoding = UInt16(entry + 2);
                var offset = UInt32(entry + 4);
                if (offset < 4 + 8 * records || offset > bytes - 2) throw Malformed(entry + 4);
                var table = begin + (int)offset;
                var format = UInt16(table);
                if (platform != 0 && !(platform == 3 && (encoding == 1 || encoding == 10)))
                {
                    OptionalCmapExtent(table, format, bytes - (int)offset, entry + 4);
                    continue;
                }
                if (format != 4) throw Unsupported(table);
                if (bytes - offset < 14) throw Malformed(table);
                var size = UInt16(table + 2);
                if (size < 16 || size > bytes - offset) throw Malformed(table + 2);
                var doubled = UInt16(table + 6);
                if (doubled == 0 || (doubled & 1) != 0) throw Malformed(table + 6);
                var segments = doubled / 2;
                if (16 + 8 * segments > size) throw Malformed(table + 6);
                if (UInt16(table + 14 + 2 * segments) != 0) throw Malformed(table + 14 + 2 * segments);
                var previous = -1;
                for (var segment = 0; segment < segments; segment++)
                {
                    var end = UInt16(table + 14 + 2 * segment);
                    var start = UInt16(table + 16 + 2 * segments + 2 * segment);
                    if (start > end || start <= previous) throw Malformed(table + 16 + 2 * segments + 2 * segment);
                    if (segment == segments - 1 && start != 65535) throw Malformed(table + 16 + 2 * segments + 2 * segment);
                    previous = end;
                    var deltaField = table + 16 + 4 * segments + 2 * segment;
                    var delta = UInt16(deltaField);
                    var rangeField = table + 16 + 6 * segments + 2 * segment;
                    var range = UInt16(rangeField);
                    if ((range & 1) != 0) throw Malformed(rangeField);
                    for (var code = (int)start; code <= end; code++)
                    {
                        ChargeValidation(1);
                        var glyph = (code + delta) & 65535;
                        var glyphField = deltaField;
                        if (range != 0)
                        {
                            glyphField = rangeField + range + 2 * (code - start);
                            if (glyphField < table + 16 + 8 * segments || glyphField > table + size - 2) throw Malformed(rangeField);
                            glyph = UInt16(glyphField);
                            if (glyph != 0) glyph = (glyph + delta) & 65535;
                        }
                        if (glyph >= glyphCount) throw Malformed(glyphField);
                    }
                }
                if (previous != 65535) throw Malformed(table + 14 + 2 * (segments - 1));
                if (firstMapping >= 0 && firstMapping != table) CompareMappings(firstMapping, table);
                firstMapping = table;
                unicodeMap = table;
                selected = true;
            }
            if (!selected) throw Unsupported(begin);
        }

        private void OptionalCmapExtent(int table, int format, int remaining, int offsetField)
        {
            int header; uint size;
            switch (format)
            {
                case 0: case 2: case 4: case 6:
                    header = 6;
                    if (remaining < header) throw Malformed(offsetField);
                    size = UInt16(table + 2);
                    break;
                case 8: case 10: case 12: case 13:
                    header = 12;
                    if (remaining < header) throw Malformed(offsetField);
                    size = UInt32(table + 4);
                    break;
                case 14:
                    header = 10;
                    if (remaining < header) throw Malformed(offsetField);
                    size = UInt32(table + 2);
                    break;
                default: throw Unsupported(table);
            }
            if (size < header || size > remaining) throw Malformed(offsetField);
        }

        private void CompareMappings(int first, int second)
        {
            CompareMappingDomain(first, second);
            CompareMappingDomain(second, first);
        }

        private void CompareMappingDomain(int domain, int other)
        {
            var segments = UInt16(domain + 6) / 2;
            for (var i = 0; i < segments; i++)
            {
                var start = UInt16(domain + 16 + 2 * segments + 2 * i);
                var end = UInt16(domain + 14 + 2 * i);
                for (var code = (int)start; code <= end; code++)
                {
                    ChargeValidation(1);
                    if (MappedGlyph(domain, code) != MappedGlyph(other, code)) throw Malformed(other);
                }
            }
        }

        private int MappedGlyph(int table, int code)
        {
            var segments = UInt16(table + 6) / 2;
            var low = 0; var high = segments - 1;
            while (low <= high)
            {
                ChargeValidation(1);
                var i = low + (high - low) / 2;
                var end = UInt16(table + 14 + 2 * i);
                var start = UInt16(table + 16 + 2 * segments + 2 * i);
                if (code < start) { high = i - 1; continue; }
                if (code > end) { low = i + 1; continue; }
                var delta = UInt16(table + 16 + 4 * segments + 2 * i);
                var field = table + 16 + 6 * segments + 2 * i;
                var range = UInt16(field);
                if (range == 0) return (code + delta) & 65535;
                var glyph = UInt16(field + range + 2 * (code - start));
                return glyph == 0 ? 0 : (glyph + delta) & 65535;
            }
            return 0;
        }

        private int tableCount, unicodeMap;
        private int glyphCount;
        private int maxpBegin;
        private int maxSimplePoints;
        private int maxSimpleContours;
        private int maxComponentElements;
        private int maxCompositePoints, maxCompositeContours, maxComponentDepth, maxInstructions;
        private int locaFormat;
        private int[]? glyphOffsets;
        private int glyfBegin;
        private int[]? edgeStarts, edgeChildren, edgeFields;
        private int edgeCount;
        private byte[]? graphColors;
        private int[]? graphNodes, graphNext;
        private int[]? expandedPoints, expandedContours, expandedDepth;

        private void AddEdge(int child, int field)
        {
            var capacity = edgeChildren?.Length ?? 0;
            if (edgeCount == capacity)
            {
                var nextCapacity = capacity == 0 ? 8 : checked(capacity * 2);
                Reserve(32L * nextCapacity);
                ChargeValidation(2L * nextCapacity);
                var children = new int[nextCapacity];
                var fields = new int[nextCapacity];
                for (var at = 0; at < edgeCount; at++)
                {
                    ChargeValidation(2);
                    children[at] = edgeChildren![at]; fields[at] = edgeFields![at];
                }
                edgeChildren = children; edgeFields = fields;
                Storage -= 32L * capacity; owner.liveStorage -= 32L * capacity;
                owner.importOperation?.ChangeStorage(-32L * capacity);
            }
            ChargeValidation(2);
            edgeChildren![edgeCount] = child; edgeFields![edgeCount++] = field;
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
                            }
                            expandedPoints![node] = points; expandedContours![node] = contours; expandedDepth![node] = nesting;
                        }
                        graphColors[node] = 2; depth--; continue;
                    }
                    graphNext[depth]++;
                    var child = edgeChildren![edge];
                    if (graphColors[child] == 1) throw Malformed(edgeFields![edge]);
                    if (graphColors[child] == 2) continue;
                    depth++;
                    graphNodes[depth] = child; graphNext[depth] = edgeStarts[child]; graphColors[child] = 1;
                }
            }
        }

        private void GlyphHeaders()
        {
            for (var gid = 0; gid < glyphCount; gid++)
            {
                CheckBoundary(token, started, owner.options.Deadline, operation);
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
                CheckBoundary(token, started, owner.options.Deadline, operation);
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
            var storage = 128L * points;
            Reserve(storage);
            byte[]? flags = null;
            try
            {
                CheckBoundary(token, started, owner.options.Deadline, operation);
                ChargeValidation(points);
                flags = new byte[points];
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
                foreach (var flag in flags)
                {
                    CheckBoundary(token, started, owner.options.Deadline, operation);
                    ChargeValidation(1);
                    coordinateBytes += (flag & 2) != 0 ? 1 : (flag & 16) != 0 ? 0 : 2;
                    coordinateBytes += (flag & 4) != 0 ? 1 : (flag & 32) != 0 ? 0 : 2;
                }
                if (coordinateBytes > end - cursor) throw Malformed(cursor);
                var x = CoordinateAxis(flags, true, ref cursor, end);
                var y = CoordinateAxis(flags, false, ref cursor, end);
                if (x.Min != unchecked((short)UInt16(begin + 2))) throw Malformed(begin + 2);
                if (y.Min != unchecked((short)UInt16(begin + 4))) throw Malformed(begin + 4);
                if (x.Max != unchecked((short)UInt16(begin + 6))) throw Malformed(begin + 6);
                if (y.Max != unchecked((short)UInt16(begin + 8))) throw Malformed(begin + 8);
            }
            finally
            {
                flags = null;
                Storage -= storage;
                owner.liveStorage -= storage;
                owner.importOperation?.ChangeStorage(-storage);
            }
        }

        private (int Min, int Max) CoordinateAxis(byte[] flags, bool x, ref int cursor, int end)
        {
            var value = 0; var minimum = int.MaxValue; var maximum = int.MinValue;
            var shortBit = x ? 2 : 4; var sameBit = x ? 16 : 32;
            foreach (var flag in flags)
            {
                CheckBoundary(token, started, owner.options.Deadline, operation);
                ChargeValidation(1);
                var delta = 0;
                if ((flag & shortBit) != 0)
                {
                    delta = GlyphByte(ref cursor, end);
                    if ((flag & sameBit) == 0) delta = -delta;
                }
                else if ((flag & sameBit) == 0)
                {
                    if (end - cursor < 2) throw Malformed(cursor);
                    delta = unchecked((short)UInt16(cursor)); cursor += 2;
                }
                value = checked(value + delta);
                minimum = Math.Min(minimum, value); maximum = Math.Max(maximum, value);
            }
            return (minimum, maximum);
        }

        private byte GlyphByte(ref int cursor, int end)
        {
            Visit(cursor, 1);
            if (cursor >= end) throw Malformed(cursor);
            return data[cursor++];
        }

        private void Locations(int count)
        {
            var (loca, locaBytes) = Table(count, 0x6c6f6361);
            var (glyf, glyfBytes) = Table(count, 0x676c7966);
            var width = locaFormat == 0 ? 2 : 4;
            if (locaBytes < (glyphCount + 1) * width) throw Malformed(loca);
            Reserve(128L * glyphCount + 64L * count);
            CheckBoundary(token, started, owner.options.Deadline, operation);
            ChargeValidation(glyphCount + 1);
            glyphOffsets = new int[glyphCount + 1];
            ChargeValidation(7L * glyphCount + 1);
            edgeStarts = new int[glyphCount + 1];
            graphColors = new byte[glyphCount];
            graphNodes = new int[glyphCount];
            graphNext = new int[glyphCount];
            expandedPoints = new int[glyphCount];
            expandedContours = new int[glyphCount];
            expandedDepth = new int[glyphCount];
            uint previous = 0;
            for (var i = 0; i <= glyphCount; i++)
            {
                var at = loca + width * i;
                var current = width == 2 ? 2u * UInt16(at) : UInt32(at);
                if (current < previous || current > glyfBytes) throw Malformed(at);
                glyphOffsets[i] = (int)current;
                previous = current;
            }
            glyfBegin = glyf;
        }

        internal long ReserveRetainedMetrics(FontMetrics metrics)
        {
            long amount = ArrayStorage(95, 8);
            foreach (var name in metrics.CffNames!) { ChargeValidation(1); amount += ArrayStorage(name.Length); }
            Reserve(amount); return amount;
        }

        private void Reserve(long amount)
        {
            CheckBoundary(token, started, owner.options.Deadline, operation);
            owner.importOperation?.Check();
            if (amount > owner.options.MaxAccountedStorageBytes - owner.liveStorage)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxAccountedStorageBytes", "PDF-080");
            owner.importOperation?.PreflightStorage(amount);
            ExternalStorage?.Invoke(amount);
            owner.importOperation?.ChangeStorage(amount);
            owner.liveStorage += amount;
            Storage += amount;
        }

        private void HorizontalMetrics(int count)
        {
            var (maxp, maxpBytes) = Table(count, 0x6d617870);
            if (maxpBytes < 6) throw Malformed(maxp);
            if (UInt32(maxp) != 0x00010000) throw Unsupported(maxp);
            if (maxpBytes < 32) throw Malformed(maxp);
            glyphCount = UInt16(maxp + 4);
            maxpBegin = maxp;
            maxSimplePoints = UInt16(maxp + 6);
            maxSimpleContours = UInt16(maxp + 8);
            maxComponentElements = UInt16(maxp + 28);
            maxCompositePoints = UInt16(maxp + 10);
            maxCompositeContours = UInt16(maxp + 12);
            maxComponentDepth = UInt16(maxp + 30);
            maxInstructions = UInt16(maxp + 26);
            if (glyphCount == 0) throw Malformed(maxp + 4);
            if (glyphCount > limits.MaxGlyphs)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxGlyphs", "PDF-080", maxp + 4);
            var zones = UInt16(maxp + 14);
            if (zones is not (1 or 2)) throw Malformed(maxp + 14);
            var (hhea, hheaBytes) = Table(count, 0x68686561);
            if (hheaBytes < 36) throw Malformed(hhea);
            if (UInt32(hhea) != 0x00010000) throw Unsupported(hhea);
            if (UInt16(hhea + 32) != 0) throw Unsupported(hhea + 32);
            for (var at = 24; at <= 30; at += 2)
                if (UInt16(hhea + at) != 0) throw Malformed(hhea + at);
            var metrics = UInt16(hhea + 34);
            if (metrics == 0 || metrics > glyphCount) throw Malformed(hhea + 34);
            var (hmtx, hmtxBytes) = Table(count, 0x686d7478);
            if (hmtxBytes < 4 * metrics + 2 * (glyphCount - metrics)) throw Malformed(hmtx);
        }

        private void Head(int count)
        {
            var (begin, bytes) = Table(count, 0x68656164);
            if (bytes < 54) throw Malformed(begin);
            if (UInt32(begin) != 0x00010000) throw Unsupported(begin);
            if (UInt32(begin + 12) != 0x5f0f3cf5) throw Malformed(begin + 12);
            OrderedBox(begin + 36);
            var units = UInt16(begin + 18);
            if (units is < 16 or > 16384) throw Malformed(begin + 18);
            var loca = UInt16(begin + 50);
            if (loca > 1) throw Malformed(begin + 50);
            locaFormat = loca;
            if (UInt16(begin + 52) != 0) throw Unsupported(begin + 52);
        }

        private (int Begin, int Bytes) Table(int count, uint wanted)
        {
            for (var i = 0; i < count; i++)
            {
                var entry = 12 + 16 * i;
                if (UInt32(entry) == wanted) return ((int)UInt32(entry + 8), (int)UInt32(entry + 12));
            }
            throw Malformed(12);
        }

        private void OrderedBox(int begin)
        {
            var xMin = unchecked((short)UInt16(begin));
            var yMin = unchecked((short)UInt16(begin + 2));
            var xMax = unchecked((short)UInt16(begin + 4));
            var yMax = unchecked((short)UInt16(begin + 6));
            if (xMin > xMax) throw Malformed(begin);
            if (yMin > yMax) throw Malformed(begin + 2);
        }

        private void Rights(int count)
        {
            for (var i = 0; i < count; i++)
            {
                var entry = 12 + 16 * i;
                if (UInt32(entry) != 0x4f532f32) continue;
                var begin = (int)UInt32(entry + 8);
                var bytes = (int)UInt32(entry + 12);
                if (bytes < 2) throw Malformed(begin);
                var version = UInt16(begin);
                if (version > 5) throw Unsupported(begin);
                var minimum = version switch { 0 => 78, 1 => 86, 5 => 100, _ => 96 };
                if (bytes < minimum) throw Malformed(begin);
                var flags = UInt16(begin + 8);
                var permissions = flags & 14;
                if ((flags & 1) != 0 || (version >= 2 && (flags & ~0x030e) != 0) ||
                    (version >= 3 && permissions != 0 && (permissions & (permissions - 1)) != 0))
                    throw Malformed(begin + 8);
                if (permissions != 0 || (version >= 2 && (flags & 0x0200) != 0))
                    throw Unsupported(begin + 8);
                return;
            }
            throw Malformed(12);
        }

        // Both checksum passes visit validated ranges of the owned array.
        // Charge every byte, reverting to individual words near a work limit.
        private bool TryAddWords(int begin, int size, ref int at, ref uint sum)
        {
            if (Extraction is null || size - at < 4) return false;
            int bytes = Math.Min(ChecksumWords, (size - at) / 4) * 4;
            if (!Extraction.TryWorkWithinLimits(bytes, null)) return false;
            Work = checked(Work + bytes);
            for (int end = at + bytes; at < end; at += 4)
                sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(begin + at, 4)));
            return true;
        }

        private uint PaddedWord(int at, int bytes)
        {
            Visit(at, bytes);
            uint value = 0;
            for (var i = 0; i < 4; i++) value = (value << 8) | (i < bytes ? data[at + i] : 0u);
            return value;
        }

        private ushort UInt16(int at)
        {
            Visit(at, 2);
            return (ushort)((data[at] << 8) | data[at + 1]);
        }

        private uint UInt32(int at)
        {
            Visit(at, 4);
            return (uint)((data[at] << 24) | (data[at + 1] << 16) | (data[at + 2] << 8) | data[at + 3]);
        }

        private void Visit(int at, int bytes)
        {
            // Extraction charges the reader directly. Its token is the same
            // and its deadline starts earlier with an equal or shorter limit.
            if (Extraction is null)
            {
                importBoundary?.Invoke();
                CheckBoundary(token, started, owner.options.Deadline, operation);
            }
            ChargeValidation(bytes);
            if (at < 0 || at > length - bytes) throw Malformed(at);
        }

        private PdfException Malformed(int at) => new("MalformedInput", operation, featureId: OpenType ? "PDF-013" : "PDF-012", sourceOffset: at);
        private PdfException Unsupported(int at) => new("UnsupportedFeature", operation, featureId: OpenType ? "PDF-013" : "PDF-012", sourceOffset: at);
    }
}
