using System.Buffers.Binary;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class OpenTypeFontSample
{
    // Bounded fixture authoring only: not a general font reader, repair API or admission oracle.
    private sealed record FixtureTable(string Tag, byte[] Bytes);
    private static byte[] CollectionFixture(bool cff, bool version2, bool sharedTable, string control, CancellationToken token)
    {
        var faces = new List<FixtureTable>[2];
        for (var face = 0; face < 2; face++)
        {
            token.ThrowIfCancellationRequested();
            var resource = cff ? face == 0 ? "sample-i27-sourcesans-regular.otf" : "sample-i27-sourcesans-bold.otf"
                : face == 0 ? "sample-abeezee.ttf" : "sample-i27-abeezee-italic.ttf";
            var font = ReadAsset(resource, FontLimit, token);
            var count = U16(font, 4);
            if (count is < 1 or > 32) throw new InvalidOperationException("Fixed font table inventory changed.");
            faces[face] = [];
            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                var record = 12 + i * 16;
                var tag = Encoding.ASCII.GetString(font, record, 4);
                var offset = checked((int)U32(font, record + 8)); var length = checked((int)U32(font, record + 12));
                if (offset < 0 || length < 0 || offset > font.Length - length)
                    throw new InvalidOperationException("Fixed font table bounds changed.");
                // Fixture-only Architect permission: omit an inspected empty DSIG header.
                // Production collection admission still refuses selected DSIG tables.
                if (tag == "DSIG")
                {
                    if (length != 8 || U32(font, offset) != 1 || U16(font, offset + 4) != 0 || U16(font, offset + 6) != 0)
                        throw new InvalidOperationException("The fixed fixture no longer has an empty DSIG header.");
                    continue;
                }
                var bytes = font.AsSpan(offset, length).ToArray();
                if (tag == "name") RenameNameRecords(bytes, cff ? "Source" : "ABeeZee", cff ? "AMTest" : "AMGlyph", token);
                if (tag == "CFF ") RenameCffIdentity(bytes, token);
                if (tag == "head") W32(bytes, 8, 0);
                if (tag == "OS/2" && face == 0 && control == "rights") W16(bytes, 8, 2);
                faces[face].Add(new(tag, bytes));
            }
        }
        var header = version2 || control == "dsig" ? 32 : 20;
        var directory0 = header;
        var directory1 = checked(directory0 + 12 + 16 * faces[0].Count);
        var cursor = Align4(checked(directory1 + 12 + 16 * faces[1].Count));
        var offsets = new int[2][] { new int[faces[0].Count], new int[faces[1].Count] };
        var shared = false;
        for (var face = 0; face < 2; face++)
            for (var i = 0; i < faces[face].Count; i++)
            {
                token.ThrowIfCancellationRequested(); var table = faces[face][i];
                if (sharedTable && face == 1 && !shared)
                {
                    var previous = faces[0].FindIndex(t => t.Tag == table.Tag && t.Bytes.AsSpan().SequenceEqual(table.Bytes));
                    if (previous >= 0)
                    { offsets[face][i] = offsets[0][previous]; shared = true; continue; }
                }
                offsets[face][i] = cursor; cursor = Align4(checked(cursor + table.Bytes.Length));
            }
        if (sharedTable && !shared) throw new InvalidOperationException("Fixed faces have no exact shared table.");
        var dsig = cursor;
        if (control == "dsig") cursor = checked(cursor + 8);
        if (cursor > CollectionLimit) throw new InvalidOperationException("Fixed collection exceeds its sample cap.");
        var result = new byte[cursor];
        Encoding.ASCII.GetBytes("ttcf", result); W32(result, 4, header == 32 ? 0x00020000u : 0x00010000u);
        W32(result, 8, 2); W32(result, 12, (uint)directory0); W32(result, 16, (uint)directory1);
        if (control == "dsig")
        { W32(result, 20, 0x44534947); W32(result, 24, 8); W32(result, 28, (uint)dsig); W32(result, dsig, 1); }
        for (var face = 0; face < 2; face++)
        {
            var directory = face == 0 ? directory0 : directory1; var count = faces[face].Count;
            W32(result, directory, cff ? 0x4F54544Fu : 0x00010000u); W16(result, directory + 4, count);
            var power = 1; var selector = 0; while (power * 2 <= count) { power *= 2; selector++; }
            W16(result, directory + 6, power * 16); W16(result, directory + 8, selector); W16(result, directory + 10, count * 16 - power * 16);
            for (var i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested(); var table = faces[face][i]; var record = directory + 12 + i * 16;
                Encoding.ASCII.GetBytes(table.Tag, result.AsSpan(record, 4));
                W32(result, record + 4, Checksum(table.Bytes, token));
                W32(result, record + 8, (uint)offsets[face][i]); W32(result, record + 12, (uint)table.Bytes.Length);
                table.Bytes.CopyTo(result, offsets[face][i]);
            }
        }
        if (control == "bounds") W32(result, directory0 + 12 + 8, checked((uint)result.Length + 4));
        token.ThrowIfCancellationRequested(); return result;
    }
    private static void RenameNameRecords(byte[] table, string original, string replacement, CancellationToken token)
    {
        var count = U16(table, 2); var storage = U16(table, 4);
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var at = 6 + 12 * i; var id = U16(table, at + 6);
            if (id is not (1 or 2 or 3 or 4 or 6 or 16 or 17 or 18 or 21 or 22 or 25)) continue;
            var start = checked(storage + U16(table, at + 10)); var length = U16(table, at + 8);
            var encoding = U16(table, at) is 0 or 3 ? Encoding.BigEndianUnicode : Encoding.ASCII;
            var before = encoding.GetString(table, start, length);
            var after = before.Replace(original, replacement, StringComparison.Ordinal);
            var bytes = encoding.GetBytes(after);
            if (bytes.Length != length) throw new InvalidOperationException("Fixed identity replacement changed record length.");
            bytes.CopyTo(table, start);
        }
    }
    private static void RenameCffIdentity(byte[] cff, CancellationToken token)
    {
        var at = (int)cff[2]; var names = CffIndex(cff, ref at, token); var tops = CffIndex(cff, ref at, token);
        var strings = CffIndex(cff, ref at, token);
        if (names.Count != 1 || tops.Count != 1) throw new InvalidOperationException("Fixed CFF identity inventory changed.");
        ReplaceIdentity(cff, names[0]);
        // Only FullName and FamilyName SIDs are name-bearing fields used by these inputs.
        // Copyright/Notice strings and arbitrary glyph/program bytes are never searched/replaced.
        var end = tops[0].Offset + tops[0].Length; var pos = tops[0].Offset;
        var operands = new List<int>(48);
        while (pos < end)
        {
            token.ThrowIfCancellationRequested();
            var value = cff[pos++];
            if (value is >= 32 and <= 246) operands.Add(value - 139);
            else if (value is >= 247 and <= 250) { operands.Add((value - 247) * 256 + cff[pos++] + 108); }
            else if (value is >= 251 and <= 254) { operands.Add(-(value - 251) * 256 - cff[pos++] - 108); }
            else if (value == 28) { operands.Add(BinaryPrimitives.ReadInt16BigEndian(cff.AsSpan(pos, 2))); pos += 2; }
            else if (value == 29) { operands.Add(BinaryPrimitives.ReadInt32BigEndian(cff.AsSpan(pos, 4))); pos += 4; }
            else if (value == 30)
            { while (true) { var pair = cff[pos++]; if ((pair >> 4) == 15 || (pair & 15) == 15) break; } operands.Add(0); }
            else
            {
                if (value == 12) pos++;
                if ((value is 2 or 3) && operands.Count == 1 && operands[0] >= 391)
                    ReplaceIdentity(cff, strings[operands[0] - 391]);
                operands.Clear();
            }
        }
    }
    private readonly record struct FixtureSpan(int Offset, int Length);
    private static List<FixtureSpan> CffIndex(byte[] bytes, ref int at, CancellationToken token)
    {
        var count = U16(bytes, at); at += 2; var result = new List<FixtureSpan>(count);
        if (count == 0) return result;
        var size = bytes[at++]; if (size is < 1 or > 4) throw new InvalidOperationException("Fixed CFF offset size changed.");
        var baseOffset = checked(at + size * (count + 1)); var previous = 0;
        for (var i = 0; i <= count; i++)
        {
            token.ThrowIfCancellationRequested();
            var current = 0; for (var j = 0; j < size; j++) current = checked(current * 256 + bytes[at++]);
            if (i > 0) result.Add(new(checked(baseOffset + previous - 1), checked(current - previous)));
            previous = current;
        }
        at = checked(baseOffset + previous - 1); return result;
    }
    private static void ReplaceIdentity(byte[] bytes, FixtureSpan span)
    {
        var name = Encoding.ASCII.GetString(bytes, span.Offset, span.Length);
        var renamed = name.Replace("Source", "AMTest", StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(renamed, bytes.AsSpan(span.Offset, span.Length));
    }
    private static uint Checksum(byte[] bytes, CancellationToken token)
    {
        uint sum = 0;
        for (var i = 0; i < bytes.Length; i += 4)
        {
            if ((i & 1023) == 0) token.ThrowIfCancellationRequested(); uint word = 0;
            for (var j = 0; j < 4; j++) word = (word << 8) | (i + j < bytes.Length ? bytes[i + j] : 0u);
            sum = unchecked(sum + word);
        }
        return sum;
    }
    private static int Align4(int value) => checked((value + 3) & ~3);
    private static ushort U16(byte[] bytes, int at) => BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at, 2));
    private static uint U32(byte[] bytes, int at) => BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at, 4));
    private static void W16(byte[] bytes, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at, 2), checked((ushort)value));
    private static void W32(byte[] bytes, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at, 4), value);
}
