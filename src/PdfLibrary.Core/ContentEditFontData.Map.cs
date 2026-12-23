namespace PdfLibrary;

internal sealed partial class ContentEditFontData
{
    private void ReadMap()
    {
        ExpectName("CIDInit"); ExpectName("ProcSet"); ExpectWord("findresource"); ExpectWord("begin");
        if (Integer(Next()) <= 0) throw Malformed();
        ExpectWord("dict"); ExpectWord("begin"); ExpectWord("begincmap");
        bool systemInfo = false, mapName = false, mapType = false, writingMode = false;
        bool blocksStarted = false, hasSpaces = false;
        while (true)
        {
            var token = Next();
            if (Word(token, "endcmap"))
            {
                if (!systemInfo || !mapName || !mapType || !hasSpaces) throw Malformed();
                ExpectWord("CMapName"); ExpectWord("currentdict"); ExpectName("CMap");
                ExpectWord("defineresource"); ExpectWord("pop"); ExpectWord("end"); ExpectWord("end");
                if (Next().Kind != TokenKind.End) throw Malformed();
                return;
            }
            if (token.Kind == TokenKind.Name)
            {
                if (blocksStarted) throw Malformed();
                if (Name(token, "CIDSystemInfo"))
                {
                    if (systemInfo) throw Malformed();
                    ReadSystemInfo(); systemInfo = true;
                }
                else if (Name(token, "CMapName"))
                { if (mapName || Next().Kind != TokenKind.Name) throw Malformed(); mapName = true; }
                else if (Name(token, "CMapType"))
                {
                    if (mapType) throw Malformed();
                    if (Integer(Next()) != 2) throw Unsupported();
                    mapType = true;
                }
                else if (Name(token, "WMode"))
                {
                    if (writingMode) throw Malformed();
                    if (Integer(Next()) != 0) throw Unsupported();
                    writingMode = true;
                }
                else throw Unsupported();
                ExpectWord("def"); continue;
            }
            if (token.Kind == TokenKind.Word && token.Length > 0
                && input.Span[token.Start] is >= (byte)'0' and <= (byte)'9')
            {
                long count = Integer(token);
                if (count is < 1 or > 100 || !systemInfo || !mapName || !mapType) throw Malformed();
                var block = Next();
                bool spaces = Word(block, "begincodespacerange");
                bool chars = Word(block, "beginbfchar");
                bool ranges = Word(block, "beginbfrange");
                if (!spaces && !chars && !ranges) throw Unsupported();
                if (!spaces && !hasSpaces) throw Malformed();
                blocksStarted = true;
                for (int i = 0; i < count; i++)
                {
                    Charge(1); int low = ReadCode();
                    if (spaces) { ReadSpace(low, ReadCode()); hasSpaces = true; }
                    else ReadMappings(low, ranges ? ReadCode() : low, ranges);
                }
                ExpectWord(spaces ? "endcodespacerange" : chars ? "endbfchar" : "endbfrange");
                continue;
            }
            if (token.Kind == TokenKind.End || Word(token, "begincmap")
                || Word(token, "end") || Word(token, "CMapName") || Word(token, "currentdict")) throw Malformed();
            throw Unsupported();
        }
    }

    private void ReadSystemInfo()
    {
        if (Next().Kind != TokenKind.DictionaryStart) throw Malformed();
        bool registry = false, ordering = false, supplement = false;
        while (true)
        {
            var key = Next(); if (key.Kind == TokenKind.DictionaryEnd) break;
            if (key.Kind != TokenKind.Name) throw Malformed();
            if (Name(key, "Registry"))
            { if (registry || Next().Kind != TokenKind.String) throw Malformed(); registry = true; }
            else if (Name(key, "Ordering"))
            { if (ordering || Next().Kind != TokenKind.String) throw Malformed(); ordering = true; }
            else if (Name(key, "Supplement"))
            { if (supplement) throw Malformed(); Integer(Next()); supplement = true; }
            else SkipValue(); // Existing ToUnicode admission permits other system-info entries.
        }
        if (!registry || !ordering || !supplement) throw Malformed();
    }

    private void SkipValue()
    {
        // This object syntax has already passed import's bounded value parser.
        // Skip opaque extra metadata without allocating another value tree.
        var token = Next(); int depth = 0;
        if (LooksInteger(token))
        {
            int saved = position;
            if (LooksInteger(Next()) && Word(Next(), "R")) return;
            position = saved;
        }
        do
        {
            if (token.Kind == TokenKind.End) throw Malformed();
            if (token.Kind is TokenKind.ArrayStart or TokenKind.DictionaryStart) depth++;
            else if (token.Kind is TokenKind.ArrayEnd or TokenKind.DictionaryEnd)
            { if (--depth < 0) throw Malformed(); }
            if (depth != 0) token = Next();
        } while (depth != 0);
    }

    private int ReadCode()
    {
        var token = Next();
        if (token.Kind != TokenKind.String || token.DecodedLength != CodeBytes) throw Malformed();
        Span<byte> bytes = stackalloc byte[2]; int saved = position;
        try
        {
            position = token.Start + 1;
            if (ScanString(input.Span[token.Start] == '<', bytes, true) != CodeBytes) throw Malformed();
            return CodeBytes == 1 ? bytes[0] : (bytes[0] << 8) | bytes[1];
        }
        finally { position = saved; }
    }

    private void ReadSpace(int low, int high)
    {
        int firstLow = CodeBytes == 1 ? 0 : low >> 8;
        int firstHigh = CodeBytes == 1 ? 0 : high >> 8;
        int lastLow = low & 255, lastHigh = high & 255;
        if (firstLow > firstHigh || lastLow > lastHigh) throw Malformed();
        // Codespaces are per-byte rectangles, not just an integer interval.
        for (int first = firstLow; first <= firstHigh; first++)
        for (int last = lastLow; last <= lastHigh; last++)
        {
            Charge(1); int code = (first << 8) | last;
            if (covered[code] != 0) throw Malformed();
            covered[code] = 1;
        }
    }

    private void ReadMappings(int low, int high, bool range)
    {
        if (high < low) throw Malformed();
        var token = Next();
        if (token.Kind == TokenKind.ArrayStart)
        {
            if (!range) throw Malformed();
            for (int code = low; code <= high; code++)
            {
                var item = Next(); if (item.Kind != TokenKind.String) throw Malformed();
                byte[]? bytes = ReadBytes(item);
                try { AddMapping(code, ref bytes); }
                finally { ReleaseBytes(ref bytes); }
            }
            if (Next().Kind != TokenKind.ArrayEnd) throw Malformed();
            return;
        }
        if (token.Kind != TokenKind.String) throw Malformed();
        byte[]? scalar = ReadBytes(token);
        try
        {
            if (!range) { AddMapping(low, ref scalar); return; }
            if (scalar.Length == 0 || high - low > 255 - scalar[^1]) throw Malformed();
            // Preserve the selected existing bfrange rule: increment the final
            // byte without carrying into preceding UTF-16 bytes.
            for (int code = low; code <= high; code++)
            {
                Reserve(ArrayStorage(scalar.Length));
                Charge(scalar.Length);
                byte[]? next = new byte[scalar.Length];
                try
                {
                    for (int at = 0; at < scalar.Length; at++) { Charge(1); next[at] = scalar[at]; }
                    next[^1] += (byte)(code - low);
                    AddMapping(code, ref next);
                }
                finally { ReleaseBytes(ref next); }
            }
        }
        finally { ReleaseBytes(ref scalar); }
    }

    private void AddMapping(int code, ref byte[]? bytes)
    {
        Charge(1);
        if (covered[code] == 0 || bytes is null || (bytes.Length & 1) != 0
            || CodeBytes == 1 && bytes.Length > 512) throw Malformed();
        for (int at = 0; at < bytes.Length; at += 2)
        {
            Charge(1); char value = (char)((bytes[at] << 8) | bytes[at + 1]);
            if (char.IsLowSurrogate(value)) throw Malformed();
            if (char.IsHighSurrogate(value))
            {
                Charge(1);
                if (at + 3 >= bytes.Length || !char.IsLowSurrogate((char)((bytes[at + 2] << 8) | bytes[at + 3]))) throw Malformed();
                at += 2;
            }
        }
        bool replacing = map.TryGetValue(code, out var previous);
        if (!replacing) Reserve(128); // Actual balanced-tree node plus alignment.
        map[code] = bytes; bytes = null;
        // Existing CMap parsing gives a later declaration precedence.
        if (previous is not null) ReleaseBytes(ref previous);
    }
}
