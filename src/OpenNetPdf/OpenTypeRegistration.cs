using System.Buffers.Binary;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfFont EmbedOpenTypeFont(Stream source, PdfFontOptions? options = null,
        CancellationToken cancellationToken = default)
        => RegisterFont(source, options, cancellationToken, true, operation: "EmbedOpenTypeFont");

    public Task<PdfFont> EmbedOpenTypeFontAsync(Stream source, PdfFontOptions? options = null,
        CancellationToken cancellationToken = default)
        => RegisterFontAsync(source, options, cancellationToken, true, operation: "EmbedOpenTypeFontAsync");

    public PdfFont EmbedOpenTypeCollectionFont(Stream source, int faceIndex,
        PdfFontCollectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        var snapshot = SnapshotCollectionOptions(faceIndex, options);
        return RegisterFont(source, snapshot.FontOptions, cancellationToken, true, faceIndex, snapshot,
            "EmbedOpenTypeCollectionFont");
    }

    public Task<PdfFont> EmbedOpenTypeCollectionFontAsync(Stream source, int faceIndex,
        PdfFontCollectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        var snapshot = SnapshotCollectionOptions(faceIndex, options);
        return RegisterFontAsync(source, snapshot.FontOptions, cancellationToken, true, faceIndex, snapshot,
            "EmbedOpenTypeCollectionFontAsync");
    }

    private static PdfFontCollectionOptions SnapshotCollectionOptions(int faceIndex, PdfFontCollectionOptions? value)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(faceIndex);
        value ??= new();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value.MaxFaces);
        ArgumentNullException.ThrowIfNull(value.FontOptions);
        return new() { MaxInputBytes = value.MaxInputBytes, MaxFaces = value.MaxFaces,
            FontOptions = SnapshotFontOptions(value.FontOptions) };
    }

    private readonly record struct CollectionRecord(uint Tag, uint Checksum, int Begin, int Length, int Face);

    private static byte[] ExtractCollectionFont(byte[] source, int length, int faceIndex,
        PdfFontCollectionOptions limits, Action<long> charge, Action<long> reserve, Action<long> release,
        string operation)
    {
        var incomingCharge = charge;
        charge = amount => { for (long at = 0; at < amount; at += 1024) incomingCharge(Math.Min(1024, amount - at)); };
        PdfException Bad(int at) => new("MalformedInput", operation, featureId: "PDF-013", sourceOffset: at);
        PdfException Unsupported(int at) => new("UnsupportedFeature", operation, featureId: "PDF-013", sourceOffset: at);
        PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        uint U32(int at)
        {
            charge(4); if (at < 0 || at > length - 4) throw Bad(at);
            return BinaryPrimitives.ReadUInt32BigEndian(source.AsSpan(at, 4));
        }
        int U16(int at)
        {
            charge(2); if (at < 0 || at > length - 2) throw Bad(at);
            return BinaryPrimitives.ReadUInt16BigEndian(source.AsSpan(at, 2));
        }
        if (U32(0) != 0x74746366) throw Unsupported(0);
        var version = U32(4);
        if (version is not (0x10000 or 0x20000)) throw Unsupported(4);
        var count = U32(8);
        if (count == 0) throw Bad(8);
        if (count > limits.MaxFaces) throw Limit("MaxFaces");
        var headerEnd = 12L + 4L * count + (version == 0x20000 ? 12 : 0);
        if (headerEnd > length) throw Bad(8);
        if (faceIndex >= count) throw new ArgumentOutOfRangeException(nameof(faceIndex));
        if (version == 0x20000)
        {
            var dsig = 12 + 4 * (int)count;
            if (U32(dsig) != 0 || U32(dsig + 4) != 0 || U32(dsig + 8) != 0) throw Unsupported(dsig);
        }
        var maxRecords = (long)count * limits.FontOptions.MaxTables;
        if (maxRecords > Array.MaxLength) throw Limit("MaxTables");
        var temporary = ArrayStorage((int)maxRecords, 24) + ArrayStorage((int)count, 8);
        reserve(temporary);
        byte[]? result = null; long resultStorage = 0;
        try
        {
            charge(maxRecords + count);
            var records = new CollectionRecord[(int)maxRecords];
            var directories = new (int Begin, int End)[(int)count];
            var used = 0; var selectedStart = 0; var selectedCount = 0; uint flavor = 0;
            for (var face = 0; face < count; face++)
            {
                var offset = U32(12 + 4 * face);
                if (offset < headerEnd || offset > length - 12 || offset % 4 != 0) throw Bad(12 + 4 * face);
                var at = (int)offset;
                var tables = U16(at + 4);
                if (tables == 0 || tables > 4095) throw Bad(at + 4);
                if (tables > limits.FontOptions.MaxTables) throw Limit("MaxTables");
                var directoryPower = 1; var directorySelector = 0;
                while (directoryPower * 2 <= tables) { charge(1); directoryPower *= 2; directorySelector++; }
                if (U16(at + 6) != 16 * directoryPower || U16(at + 8) != directorySelector || U16(at + 10) != 16 * tables - 16 * directoryPower) throw Bad(at + 6);
                var end = (long)at + 12L + 16L * tables;
                if (end > length) throw Bad(at + 4);
                for (var prior = 0; prior < face; prior++)
                { charge(1); if (at < directories[prior].End && directories[prior].Begin < end) throw Unsupported(at); }
                directories[face] = (at, (int)end);
                if (face == faceIndex) { selectedStart = used; selectedCount = tables; flavor = U32(at); }
                for (var table = 0; table < tables; table++)
                {
                    var entry = at + 12 + 16 * table;
                    var tag = U32(entry); var checksum = U32(entry + 4);
                    var begin = U32(entry + 8); var bytes = U32(entry + 12);
                    if (begin % 4 != 0 || (ulong)begin + bytes > (ulong)length || begin < headerEnd) throw Bad(entry + 8);
                    for (var prior = 0; prior < used; prior++)
                    {
                        charge(1); var old = records[prior];
                        if (old.Face == face && old.Tag == tag) throw Bad(entry);
                        if (bytes != 0 && old.Length != 0 && begin < (long)old.Begin + old.Length && (ulong)old.Begin < (ulong)begin + bytes &&
                            !(old.Begin == begin && old.Length == bytes && old.Tag == tag && old.Checksum == checksum)) throw Unsupported(entry + 8);
                    }
                    records[used++] = new(tag, checksum, (int)begin, (int)bytes, face);
                }
            }
            for (var i = 0; i < used; i++)
                for (var face = 0; face < count; face++)
                { charge(1); var r = records[i]; if (r.Length != 0 && r.Begin < directories[face].End && directories[face].Begin < (long)r.Begin + r.Length) throw Unsupported(r.Begin); }
            if (flavor is not (0x10000 or 0x4f54544f)) throw Unsupported(directories[faceIndex].Begin);
            long outputLength = 12 + 16L * selectedCount;
            for (var i = 0; i < selectedCount; i++)
            {
                charge(1); var record = records[selectedStart + i];
                if (record.Tag == 0x44534947) throw Unsupported(record.Begin);
                if (!KnownOpenTypeTable(record.Tag, flavor == 0x4f54544f)) throw Unsupported(record.Begin);
                outputLength = checked(outputLength + ((record.Length + 3L) & ~3L));
            }
            if (outputLength > limits.FontOptions.MaxInputBytes || outputLength > Array.MaxLength) throw Limit("MaxInputBytes");
            var candidateStorage = ArrayStorage((int)outputLength); reserve(candidateStorage); resultStorage = candidateStorage;
            charge(outputLength); result = new byte[(int)outputLength];
            void W32(int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(result.AsSpan(at, 4), value);
            void W16(int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(at, 2), checked((ushort)value));
            W32(0, flavor); W16(4, selectedCount);
            var power = 1; var selector = 0; while (power * 2 <= selectedCount) { charge(1); power *= 2; selector++; }
            W16(6, power * 16); W16(8, selector); W16(10, selectedCount * 16 - power * 16);
            var target = 12 + 16 * selectedCount; var adjustment = -1;
            for (var i = 0; i < selectedCount; i++)
            {
                var record = records[selectedStart + i]; var entry = 12 + 16 * i;
                W32(entry, record.Tag); W32(entry + 8, (uint)target); W32(entry + 12, (uint)record.Length);
                for (var at = 0; at < record.Length; at += 1024)
                { var n = Math.Min(1024, record.Length - at); charge(n); source.AsSpan(record.Begin + at, n).CopyTo(result.AsSpan(target + at)); }
                var head = record.Tag == 0x68656164;
                if (head) { if (record.Length < 12) throw Bad(record.Begin); adjustment = target + 8; W32(adjustment, 0); }
                uint checksum = 0;
                for (var at = 0; at < record.Length; at += 4)
                {
                    charge(4); uint word = 0;
                    for (var b = 0; b < 4; b++) word = (word << 8) | (at + b < record.Length ? result[target + at + b] : 0u);
                    checksum = unchecked(checksum + word);
                }
                if (checksum != record.Checksum) throw Bad(record.Begin);
                W32(entry + 4, checksum); target += (record.Length + 3) & ~3;
            }
            if (adjustment < 0) throw Bad(directories[faceIndex].Begin);
            uint total = 0;
            for (var at = 0; at < result.Length; at += 4) { charge(4); total = unchecked(total + BinaryPrimitives.ReadUInt32BigEndian(result.AsSpan(at, 4))); }
            W32(adjustment, unchecked(0xb1b0afba - total));
            var completed = result; result = null; resultStorage = 0; return completed;
        }
        finally { result = null; release(temporary + resultStorage); }
    }

    private static bool KnownOpenTypeTable(uint tag, bool cff) => tag is
        0x68656164 or 0x68686561 or 0x686d7478 or 0x6d617870 or 0x4f532f32 or 0x6e616d65 or
        0x636d6170 or 0x706f7374 or 0x42415345 or 0x47444546 or 0x47504f53 or 0x47535542 or
        0x6b65726e or 0x53544154 or 0x564f5247 or 0x76686561 or 0x766d7478 or 0x67617370 ||
        (cff ? tag == 0x43464620 : tag is 0x676c7966 or 0x6c6f6361 or 0x63767420 or 0x6670676d or 0x70726570);
}
