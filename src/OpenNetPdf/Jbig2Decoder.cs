namespace OpenNetPdf;

// Embedded organisation only (ITU T.88 clauses 6..8 and Annex D.3).
// Bitmaps internally use the JBIG2 convention: 1 foreground/black, 0 white.
internal sealed partial class Jbig2Decoder : IImageRowDecoder
{
    private readonly ImageCodecBudget budget;
    private Segment?[] segments = [];
    private int[] order = [];
    private HuffmanTable?[] standardTables = [];
    private int count, row, pageFlags, maximumStripeSize;
    private long stripeEnd = -1, paintedEnd = -1;
    private long storage, bitmapPixels, symbolSlots;
    private Bitmap? page;
    private bool disposed, pageSeen, striped;
    public int Width => page?.Width ?? inspectionWidth;
    public int Height => page?.Height ?? inspectionHeight;
    public int Components => 1;
    public int Precision => 1;
    public bool HasAlpha => false;

    private Jbig2Decoder(ImageCodecBudget budget) { this.budget = budget; }

    internal static Jbig2Decoder Open(ReadOnlyMemory<byte> data,
        ReadOnlyMemory<byte> globals, ImageCodecBudget budget,bool inspectOnly=false)
    {
        budget.Check();
        if ((long)data.Length + globals.Length > budget.Limits.MaxImageEncodedBytes)
            throw budget.Limit("MaxImageEncodedBytes");
        // Cursor/transient readers and the largest nested bounded stack frames
        // (35 Huffman lines plus two 256-entry canonical-code histograms).
        budget.Reserve(8192);
        Jbig2Decoder? decoder = null;
        try
        {
            budget.Work(256);
            decoder = new(budget) { storage = 8192 };
            var capacity = (int)Math.Min(budget.Limits.MaxJbig2Segments, ((long)data.Length + globals.Length) / 11);
            decoder.ReserveArray(capacity, 8); decoder.segments = new Segment?[capacity];
            decoder.order = decoder.Ints(capacity);
            decoder.Headers(globals, true); decoder.Headers(data, false);
            if(inspectOnly)decoder.InspectSegments();else decoder.DecodeSegments();
            if (!decoder.pageSeen) throw budget.Malformed();
            return decoder;
        }
        catch (Exception primary)
        {
            try { if (decoder is null) budget.Release(8192); else decoder.Dispose(); }
            catch (Exception) { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
            throw;
        }
    }

    public bool ReadRow(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this); budget.Check();
        if (destination.Length != Width) throw new ArgumentException("A complete JBIG2 row is required.", nameof(destination));
        if (row == Height) return false;
        for (var x = 0; x < Width; x++)
        {
            budget.Work(2); var value = (byte)(1 - page!.Get(x, row));
            budget.Produced(1); destination[x] = value;
        }
        row++; return true;
    }

    public void Complete()
    {
        ObjectDisposedException.ThrowIf(disposed, this); budget.Check();
        if (row != Height) throw new InvalidOperationException("Read every JBIG2 row before completing the cursor.");
    }

    public void Dispose()
    {
        if (disposed) return; disposed = true;
        page = null; segments = []; order = []; standardTables = [];
        var charge = storage; storage = 0; budget.Release(charge);
    }

    private void Headers(ReadOnlyMemory<byte> data, bool globals)
    {
        var reader = new DataReader(data, budget);
        ReadOnlySpan<byte> signature = [151,74,66,50,13,10,26,10];
        if (data.Length >= 8 && data.Span[..8].SequenceEqual(signature))
            throw budget.Unsupported(0);
        while (reader.Remaining != 0)
        {
            if (reader.Remaining < 11) throw budget.Malformed(reader.At);
            budget.Record();
            if (count >= budget.Limits.MaxJbig2Segments || count == segments.Length)
                throw budget.Limit("MaxJbig2Segments", reader.At);
            var origin = reader.At; var number = reader.U32(); var flags = reader.Byte();
            var type = flags & 63;
            if (type is not (0 or 4 or 6 or 7 or 16 or 20 or 22 or 23 or 36 or 38 or 39 or 40 or 42 or 43 or 48 or 49 or 50 or 51 or 52 or 53 or 62))
                throw budget.Malformed(origin);
            var first = reader.Byte(); var refs = first >> 5;
            if (refs is 5 or 6) throw budget.Malformed(origin);
            byte[] retain;
            if (refs == 7)
            {
                var all = ((uint)first << 24) | ((uint)reader.Byte() << 16) | ((uint)reader.Byte() << 8) | (byte)reader.Byte();
                var longCount = all & 0x1FFFFFFF;
                if (longCount <= 4) throw budget.Malformed(origin);
                if (longCount > budget.Limits.MaxJbig2Segments) throw budget.Limit("MaxJbig2Segments", origin);
                refs = (int)longCount; retain = Bytes((refs + 8) / 8);
                for (var i = 0; i < retain.Length; i++) retain[i] = (byte)reader.Byte();
                if (((refs + 1) & 7) != 0 && (retain[^1] >> ((refs + 1) & 7)) != 0) throw budget.Malformed(origin);
            }
            else
            {
                if ((first & 31) >> (refs + 1) != 0) throw budget.Malformed(origin);
                retain = Bytes(1); retain[0] = (byte)(first & 31);
            }
            var references = Ints(refs);
            var referenceIds = UInts(refs);
            for (var i = 0; i < refs; i++)
            {
                referenceIds[i] = number <= 256 ? (uint)reader.Byte() : number <= 65536 ? (uint)reader.U16() : reader.U32();
                if (referenceIds[i] >= number) throw budget.Malformed(origin);
            }
            var association = (flags & 64) == 0 ? (uint)reader.Byte() : reader.U32();
            if (association > 1) throw budget.Unsupported(origin);
            if (globals ? association != 0 : association != 1) throw budget.Malformed(origin);
            if (type is 49 or 51) throw budget.Malformed(origin); // ISO 32000-1 7.4.7 excludes EOP/EOF.
            if ((IsRegion(type) || type is 48 or 49 or 50) && association == 0) throw budget.Malformed(origin);
            if (type == 51 && association != 0) throw budget.Malformed(origin);
            var length = reader.U32();
            if (length == uint.MaxValue)
            { if (type == 38) throw budget.Unsupported(origin); throw budget.Malformed(origin); }
            if (length > reader.Remaining) throw budget.Malformed(origin);
            Reserve(256); budget.Work(128);
            var segment = new Segment
            {
                Number = number, Type = type, Page = association, DeferredNonRetain = (flags & 128) != 0,
                Retain = retain, References = references, ReferenceIds = referenceIds,
                DataOrigin = reader.At, Data = reader.Take((int)length), Origin = origin
            };
            var insert = count;
            while (insert > 0)
            {
                budget.Work(1); var previous = segments[order[insert - 1]]!;
                if (previous.Number == number) throw budget.Malformed(origin);
                if (previous.Number < number) break;
                order[insert] = order[insert - 1]; insert--;
            }
            order[insert] = count; segments[count++] = segment;
        }
    }

    private void DecodeSegments()
    {
        for (var ordinal = 0; ordinal < count; ordinal++)
        {
            budget.Work(1); var segment = segments[order[ordinal]]!;
            var depth = 1;
            for (var i = 0; i < segment.ReferenceIds.Length; i++)
            {
                var position = Find(segment.ReferenceIds[i], ordinal);
                if (position < 0) throw budget.Malformed(segment.Origin);
                var referred = segments[position]!;
                if (!referred.Retained || (referred.Page != 0 && referred.Page != segment.Page)) throw budget.Malformed(segment.Origin);
                if (referred.DeferredNonRetain && segment.Type != 62) throw budget.Malformed(segment.Origin);
                var alreadyReferred = false;
                for (var j = 0; j < i; j++)
                {
                    budget.Work();
                    if (segment.References[j] != position) continue;
                    if (RetainBit(segment, j + 1) != RetainBit(segment, i + 1)) throw budget.Malformed(segment.Origin);
                    alreadyReferred = true;
                }
                segment.References[i] = position; depth = Math.Max(depth, referred.Depth + 1);
                if (!alreadyReferred && segment.Type != 62 && IsIntermediate(referred.Type) && ++referred.RegionReferences > 1)
                    throw budget.Malformed(segment.Origin);
            }
            if (depth > budget.Limits.MaxImageCodecDepth) throw budget.Limit("MaxImageCodecDepth", segment.Origin);
            segment.Depth = depth; ValidateReferences(segment);
            if (segment.Page == 1 && !pageSeen && segment.Type != 48) throw budget.Malformed(segment.Origin);
            var reader = new DataReader(segment.Data, budget, segment.DataOrigin);
            switch (segment.Type)
            {
                case 48: PageInformation(reader); break;
                case 50: EndStripe(reader); break;
                case 52: Profiles(reader); break;
                case 62: throw budget.Unsupported(segment.Origin);
                case 0: SymbolDictionary(segment, reader); break;
                case 16: PatternDictionary(segment, reader); break;
                case 53: CodeTable(segment, reader); break;
                default: Region(segment, reader); break;
            }
            segment.Retained = RetainBit(segment, 0);
            for (var i = 0; i < segment.References.Length; i++)
            {
                budget.Work(1); var referred = segments[segment.References[i]]!;
                referred.Retained = RetainBit(segment, i + 1);
                if (!referred.Retained) ReleaseSegment(referred);
            }
            if (!segment.Retained) ReleaseSegment(segment);
        }
        for (var i = 0; i < count; i++)
        {
            budget.Work(1);
            if (IsIntermediate(segments[i]!.Type) && !segments[i]!.RegionConsumed) throw budget.Malformed(segments[i]!.Origin);
        }
    }

    private void ValidateReferences(Segment segment)
    {
        var n = segment.References.Length; var tables = 0;
        for (var i = 0; i < n; i++)
        {
            budget.Work(1); var type = segments[segment.References[i]]!.Type;
            var allowed = segment.Type switch
            {
                0 or 4 or 6 or 7 => type is 0 or 53,
                20 or 22 or 23 => type == 16,
                40 or 42 or 43 => IsIntermediate(type),
                62 => true,
                _ => false
            };
            if (!allowed) throw budget.Malformed(segment.Origin);
            if (type == 53) tables++;
        }
        if ((segment.Type is 20 or 22 or 23 or 40 && n != 1)
            || (segment.Type is 42 or 43 && n > 1) || tables > (segment.Type == 0 ? 4 : 8)) throw budget.Malformed(segment.Origin);
    }

    private void PageInformation(DataReader reader)
    {
        if (pageSeen || reader.Remaining != 19) throw budget.Malformed(reader.At);
        var width = reader.U32(); var height = reader.U32(); reader.U32(); reader.U32();
        pageFlags = reader.Byte(); var striping = reader.U16();
        if (height == uint.MaxValue) throw budget.Unsupported(reader.At);
        striped = (striping & 32768) != 0; maximumStripeSize = striping & 32767;
        if ((pageFlags & 128) != 0) throw budget.Malformed(reader.At);
        page = NewBitmap(width, height, false);
        if ((pageFlags & 4) != 0) Fill(page, 1);
        pageSeen = true;
    }

    private void EndStripe(DataReader reader)
    {
        if (!striped || reader.Remaining != 4) throw budget.Malformed(reader.At);
        var end = reader.U32();
        if (end >= Height || end <= stripeEnd || end < paintedEnd
            || (long)end - Math.Max(stripeEnd, 0) > maximumStripeSize) throw budget.Malformed(reader.At);
        stripeEnd = end;
    }

    private void Profiles(DataReader reader)
    {
        var profiles = reader.U32();
        if (profiles > (uint)(reader.Remaining / 4) || profiles * 4 != reader.Remaining) throw budget.Malformed(reader.At);
        while (reader.Remaining != 0) { budget.Record(); reader.U32(); }
    }

    private int Find(uint id, int upper)
    {
        var low = 0;
        while (low < upper)
        {
            budget.Work(1); var middle = low + (upper - low) / 2;
            var value = segments[order[middle]]!.Number;
            if (value < id) low = middle + 1; else upper = middle;
        }
        return low < count && segments[order[low]]!.Number == id ? order[low] : -1;
    }
    private bool RetainBit(Segment segment, int bit) => (segment.Retain[bit >> 3] & (1 << (bit & 7))) != 0;
    private static bool IsIntermediate(int type) => type is 4 or 20 or 36 or 40;
    private static bool IsRegion(int type) => IsIntermediate(type) || type is 6 or 7 or 22 or 23 or 38 or 39 or 42 or 43;

    private void Reserve(long bytes) { budget.Reserve(bytes); storage = checked(storage + bytes); }
    private void ReserveArray(int count, int bytes)
    {
        if (count < 0 || count > Array.MaxLength) throw budget.Limit("MaxImageCodecScratchBytes");
        Reserve(checked(32L + (long)count * bytes)); budget.Work(checked((long)count * bytes));
    }
    private byte[] Bytes(int count) { ReserveArray(count, 1); return new byte[count]; }
    private int[] Ints(int count) { ReserveArray(count, 4); return new int[count]; }
    private uint[] UInts(int count) { ReserveArray(count, 4); return new uint[count]; }
    private void Release(long bytes) { storage -= bytes; budget.Release(bytes); }

    private sealed class Segment
    {
        internal uint Number, Page;
        internal int Type, Origin, DataOrigin, Depth, RegionReferences;
        internal bool Retained, DeferredNonRetain, RegionConsumed;
        internal byte[] Retain = [];
        internal int[] References = [];
        internal uint[] ReferenceIds = [];
        internal ReadOnlyMemory<byte> Data;
        internal Bitmap? Bitmap;
        internal Bitmap?[] Symbols = [];
        internal HuffmanTable? Table;
        internal byte[] GenericContexts = [], RefinementContexts = [];
        internal long X, Y;
        internal int Operator, PatternWidth, PatternHeight;
        internal int DictionaryFlags;
        internal int[] Adaptive = [];
    }

    private sealed class DataReader(ReadOnlyMemory<byte> data, ImageCodecBudget budget, int origin = 0)
    {
        private int position;
        internal int At => origin + position;
        internal int Remaining => data.Length - position;
        internal int Byte() { budget.Work(); if (position >= data.Length) throw budget.Malformed(At); return data.Span[position++]; }
        internal int SignedByte() => unchecked((sbyte)Byte());
        internal int U16() => (Byte() << 8) | Byte();
        internal uint U32() => ((uint)U16() << 16) | (uint)U16();
        internal int I32() => unchecked((int)U32());
        internal ReadOnlyMemory<byte> Take(int count)
        { if (count < 0 || count > Remaining) throw budget.Malformed(At); var result = data.Slice(position, count); position += count; return result; }
    }
}
