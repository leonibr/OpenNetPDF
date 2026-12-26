namespace OpenNetPdf;

internal sealed partial class UnicodeTrueTypeSubsetEngine
{
    private static string? ReplacementName(int id, string tagged) => id switch
    { 1 or 16 => "LibrarySubset", 2 or 17 => "Regular", 3 or 6 => tagged, 4 => "LibrarySubset-Regular", _ => null };

    private bool UnicodeName(int at) => U16(at) == 0 || U16(at) == 3 && U16(at + 2) is 0 or 1 or 10;

    private void ValidateUtf16(int begin, int bytes)
    {
        if ((bytes & 1) != 0) throw Bad(begin);
        for (var i = 0; i < bytes; i += 2)
        {
            var c = U16(begin + i);
            if (c is >= 0xdc00 and <= 0xdfff) throw Bad(begin + i);
            if (c is >= 0xd800 and <= 0xdbff)
            { i += 2; if (i >= bytes || U16(begin + i) is < 0xdc00 or > 0xdfff) throw Bad(begin + i); }
        }
    }

    private void ValidateNames(bool subset = true)
    {
        var t = SourceTable(0x6e616d65); var begin = t.Begin;
        Extent(begin, 6, begin, t.Length); var format = U16(begin); if (format > 1) Refuse(begin);
        var n = U16(begin + 2); var strings = U16(begin + 4); nameHeader = 6 + 12 * n;
        Extent(begin, nameHeader, begin, t.Length); nameLanguages = 0;
        if (format == 1)
        {
            Extent(begin + nameHeader, 2, begin, t.Length); nameLanguages = U16(begin + nameHeader);
            nameHeader = checked(nameHeader + 2 + 4 * nameLanguages); Extent(begin, nameHeader, begin, t.Length);
        }
        if (strings < nameHeader || strings > t.Length) throw Bad(begin + 4);
        var hasIdentity = false;
        for (var i = 0; i < n; i++)
        {
            var p = begin + 6 + 12 * i; var bytes = U16(p + 8); var off = U16(p + 10); var id = U16(p + 6);
            Extent(begin + strings + off, bytes, begin, t.Length);
            var unicode = UnicodeName(p);
            if (unicode) ValidateUtf16(begin + strings + off, bytes);
            var lang = U16(p + 4);
            if (format == 1 && lang >= 0x8000 && lang - 0x8000 >= nameLanguages) throw Bad(p + 4);
            if (subset && ReplacementName(id, subsetName) is not null && !unicode && !(U16(p) == 1 && U16(p + 2) == 0)) Refuse(p);
            if (id == 6 && unicode)
            {
                if (bytes == 0 || bytes > 126) throw Bad(p + 8);
                for (var j = 0; j < bytes; j += 2)
                {
                    var c = U16(begin + strings + off + j);
                    if (c < 33 || c > 126 || c is 91 or 93 or 40 or 41 or 123 or 125 or 60 or 62 or 47 or 37) throw Bad(p);
                }
                hasIdentity = true;
            }
        }
        if (!hasIdentity) Refuse(begin);
        for (var i = 0; i < nameLanguages; i++)
        {
            var p = begin + 8 + 12 * n + 4 * i; var bytes = U16(p); var off = U16(p + 2);
            Extent(begin + strings + off, bytes, begin, t.Length); ValidateUtf16(begin + strings + off, bytes);
        }
    }

    private int NameSize()
    {
        var begin = SourceTable(0x6e616d65).Begin; var count = U16(begin + 2); var size = nameHeader;
        for (var i = 0; i < count; i++)
        {
            var p = begin + 6 + 12 * i; var value = ReplacementName(U16(p + 6), subsetName);
            size = checked(size + (value is null ? U16(p + 8) : value.Length * (UnicodeName(p) ? 2 : 1)));
        }
        for (var i = 0; i < nameLanguages; i++) size = checked(size + U16(begin + 8 + 12 * count + 4 * i));
        if (nameHeader > 65535 || size - nameHeader > 65535) Refuse(begin);
        return size;
    }

    private void WriteNames(int output)
    {
        var begin = SourceTable(0x6e616d65).Begin; var count = U16(begin + 2); var strings = U16(begin + 4); var used = 0;
        Copy(begin, output, nameHeader); FontW16(candidate!, output + 4, nameHeader);
        for (var i = 0; i < count; i++)
        {
            var p = begin + 6 + 12 * i; var target = output + 6 + 12 * i; var value = ReplacementName(U16(p + 6), subsetName);
            var unicode = UnicodeName(p); var bytes = value is null ? U16(p + 8) : value.Length * (unicode ? 2 : 1);
            FontW16(candidate!, target + 8, bytes); FontW16(candidate!, target + 10, used);
            if (value is null) Copy(begin + strings + U16(p + 10), output + nameHeader + used, bytes);
            else
            {
                for (var j = 0; j < value.Length; j++)
                {
                    Charge(2);
                    if (unicode) FontW16(candidate!, output + nameHeader + used + 2 * j, value[j]);
                    else candidate![output + nameHeader + used + j] = (byte)value[j];
                }
            }
            used += bytes;
        }
        for (var i = 0; i < nameLanguages; i++)
        {
            var p = begin + 8 + 12 * count + 4 * i; var bytes = U16(p);
            FontW16(candidate!, output + 8 + 12 * count + 4 * i + 2, used);
            Copy(begin + strings + U16(p + 2), output + nameHeader + used, bytes); used += bytes;
        }
    }
}
