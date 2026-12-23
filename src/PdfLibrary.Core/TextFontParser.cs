namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private int mappingEntries;
    private long mappingCodeUnits;
    private sealed class UnicodeTextMapCache(Reference reference, int codeBytes, int entryCount,
        long codeUnits, SortedDictionary<int, byte[]> map, Dictionary font, Dictionary scope,
        UnicodeTextMapCache? next)
    {
        internal Reference? Reference = reference;
        internal readonly int CodeBytes = codeBytes, EntryCount = entryCount;
        internal readonly long CodeUnits = codeUnits;
        internal SortedDictionary<int, byte[]>? Map = map;
        internal Dictionary? Font = font, Scope = scope;
        internal UnicodeTextMapCache? Next = next;
    }
    private UnicodeTextMapCache? unicodeTextMaps;

    private SortedDictionary<int, byte[]>? FindUnicodeTextMap(Reference reference, int codeBytes,
        Dictionary? font, Dictionary? scope,
        SortedDictionary<int, byte[]>? expectedMap = null)
    {
        if (codeBytes != 2 || font is null || !CanReuseUnicodeFontMetadata(scope)) return null;
        budget.Check();
        for (var cached = unicodeTextMaps; cached is not null; cached = cached.Next)
        {
            budget.Work(1);
            if (ReferenceEquals(cached.Font, font) && ReferenceEquals(cached.Scope, scope)
                && cached.CodeBytes == codeBytes && cached.Reference is { } identity
                && identity.Object == reference.Object && identity.Generation == reference.Generation)
            {
                if (expectedMap is not null && !ReferenceEquals(expectedMap, cached.Map)) return null;
                if (cached.EntryCount > extractionLimits.MaxCMapEntries - mappingEntries)
                    throw budget.Limit("MaxCMapEntries");
                if (cached.CodeUnits > extractionLimits.MaxCMapCodeUnits - mappingCodeUnits)
                    throw budget.Limit("MaxCMapCodeUnits");
                mappingEntries += cached.EntryCount;
                mappingCodeUnits += cached.CodeUnits;
                return cached.Map;
            }
        }
        return null;
    }

    private void CacheUnicodeTextMap(Reference reference, int codeBytes, int entryCount,
        long codeUnits, SortedDictionary<int, byte[]> map, Dictionary font, Dictionary? scope)
    {
        if (codeBytes != 2 || !CanReuseUnicodeFontMetadata(scope)) return;
        budget.Check();
        for (var cached = unicodeTextMaps; cached is not null; cached = cached.Next)
        {
            budget.Work(1);
            if (ReferenceEquals(cached.Font, font) && ReferenceEquals(cached.Scope, scope)
                && ReferenceEquals(cached.Map, map)) return;
        }
        // Five references40, scalar fields16, header/alignment32 and head8.
        budget.Storage(96);
        unicodeTextMaps = new(reference, codeBytes, entryCount, codeUnits, map, font, scope!, unicodeTextMaps);
    }

    private void ClearUnicodeTextMaps()
    {
        while (unicodeTextMaps is { } cached)
        {
            unicodeTextMaps = cached.Next;
            cached.Next = null;
            cached.Reference = null;
            cached.Font = cached.Scope = null;
            cached.Map = null;
        }
        // Borrowers have already been dropped. Terminal storage restoration owns
        // these held charges; do not mutate maps borrowed during interpretation.
    }
    private Dictionary FindTextFont(Name name)
    {
        if (textResources is null || !TryGet(textResources, "Font", out var value)) throw budget.Malformed();
        var fonts = RequireDictionary(ResolveTextValue(value));
        budget.Work(1);
        if (!fonts.Items.TryGetValue(name.Bytes, out var font)) throw budget.Malformed();
        var selected = RequireDictionary(ResolveTextValue(font));
        RecordAssetFontSelection(selected, font);
        RecordRedactionFontSelection(selected, font, name.Bytes);
        return selected;
    }

    private sealed record TextFont(int CodeBytes, int First, Array? Widths, double DefaultWidth,
        SortedDictionary<int, double>? CidWidths, double Ascent, double Descent, SortedDictionary<int, byte[]> Map,
        UnicodeCidFont? Unicode = null);

    private TextFont ReadSimpleTextFont(Dictionary font, Dictionary? scope = null)
    {
        if (FindCompleteUnicodeTextFont(font, scope) is { } cached) return cached;
        if (!TryGet(font, "Subtype", out var subtype) || subtype is not Name name) throw budget.Malformed();
        if (Matches(name.Bytes, "Type0")) return ReadIdentityTextFont(font, scope);
        if (!Matches(name.Bytes, "TrueType") && !Matches(name.Bytes, "Type1")) throw UnsupportedText();
        if (!TryGet(font, "Widths", out var widthsValue) || !TryGet(font, "FontDescriptor", out var descriptorValue)
            || !TryGet(font, "ToUnicode", out var cmapValue) || !TryGet(font, "FirstChar", out _) || !TryGet(font, "LastChar", out _)) throw UnsupportedText();
        var first = RequiredInteger(font, "FirstChar");
        var last = RequiredInteger(font, "LastChar");
        if (first < 0 || last > 255 || last < first) throw budget.Malformed();
        var widths = ResolveTextValue(widthsValue) as Array ?? throw budget.Malformed();
        if (widths.Items.Count != last - first + 1) throw budget.Malformed();
        foreach (var width in widths.Items) { budget.Work(1); if (width is not Number) throw budget.Malformed(); }
        var descriptor = RequireDictionary(ResolveTextValue(descriptorValue));
        var ascent = TextMetric(descriptor, "Ascent");
        var descent = TextMetric(descriptor, "Descent");
        if (cmapValue is not Reference reference) throw budget.Malformed();
        var map = ReadSimpleUnicodeMap(reference, 1);
        if (Matches(name.Bytes, "Type1")) ValidateReadCffFont(font, descriptor, widths, map);
        budget.Storage(256);
        var result = new TextFont(1, (int)first, widths, 0, null, ascent, descent, map);
        CacheCompleteUnicodeTextFont(font, scope, result);
        return result;
    }

    private TextFont ReadIdentityTextFont(Dictionary font, Dictionary? scope)
    {
        if (!TryGet(font, "Encoding", out var encoding)) throw UnsupportedText();
        if (ResolveTextValue(encoding) is not Name encodingName) throw budget.Malformed();
        if (!Matches(encodingName.Bytes, "Identity-H")) throw UnsupportedText();
        if (!TryGet(font, "DescendantFonts", out var descendantsValue) || !TryGet(font, "ToUnicode", out var cmapValue)) throw UnsupportedText();
        if (ResolveTextValue(descendantsValue) is not Array { Items.Count: 1 } descendants) throw budget.Malformed();
        var descendant = RequireDictionary(ResolveTextValue(descendants.Items[0]));
        if (!TryGet(descendant, "Subtype", out var subtype) || subtype is not Name subtypeName) throw budget.Malformed();
        if (!Matches(subtypeName.Bytes, "CIDFontType2")) throw UnsupportedText();
        if (!TryGet(descendant, "FontDescriptor", out var descriptorValue)) throw UnsupportedText();
        var descriptor = RequireDictionary(ResolveTextValue(descriptorValue));
        var ascent = TextMetric(descriptor, "Ascent"); var descent = TextMetric(descriptor, "Descent");
        var defaultWidth = TryGet(descendant, "DW", out var defaultValue) ? ResolveTextValue(defaultValue) is Number width ? width.Real : throw budget.Malformed() : 1000;
        budget.Storage(256);
        var widths = new SortedDictionary<int, double>(TextCodeComparer());
        if (TryGet(descendant, "W", out var widthValue))
        {
            if (ResolveTextValue(widthValue) is not Array values) throw budget.Malformed();
            for (var i = 0; i < values.Items.Count;)
            {
                budget.Work(1);
                if (values.Items[i++] is not Number { Integer: >= 0 and <= 65535 } first || i == values.Items.Count) throw budget.Malformed();
                var code = (int)first.Integer.Value;
                var specification = ResolveTextValue(values.Items[i++]);
                if (specification is Array listed)
                {
                    if (listed.Items.Count == 0 || listed.Items.Count > 65536 - code) throw budget.Malformed();
                    foreach (var item in listed.Items)
                    {
                        budget.Work(1);
                        if (ResolveTextValue(item) is not Number number) throw budget.Malformed();
                        budget.Storage(128); widths[code++] = number.Real;
                    }
                }
                else
                {
                    if (specification is not Number { Integer: >= 0 and <= 65535 } last || last.Integer < code || i == values.Items.Count
                        || ResolveTextValue(values.Items[i++]) is not Number number) throw budget.Malformed();
                    for (; code <= last.Integer; code++) { budget.Work(1); budget.Storage(128); widths[code] = number.Real; }
                }
            }
        }
        if (cmapValue is not Reference reference) throw budget.Malformed();
        var entriesBefore = mappingEntries;
        var codeUnitsBefore = mappingCodeUnits;
        var map = ReadSimpleUnicodeMap(reference, 2, font, scope);
        var unicode = ReadUnicodeCidFont(font, descendant, descriptor, widths, defaultWidth, map, scope);
        if (unicode is not null) CacheUnicodeTextMap(reference, 2, mappingEntries - entriesBefore,
            mappingCodeUnits - codeUnitsBefore, map, font, scope);
        budget.Storage(256);
        return new(2, 0, null, defaultWidth, widths, ascent, descent, map, unicode);
    }

    private double TextMetric(Dictionary dictionary, string key)
    {
        budget.Work(1);
        if (!TryGet(dictionary, key, out var value)) throw UnsupportedText();
        if (ResolveTextValue(value) is not Number number) throw budget.Malformed();
        return number.Real;
    }

    private SortedDictionary<int, byte[]> ReadSimpleUnicodeMap(Reference reference, int codeBytes,
        Dictionary? font = null, Dictionary? scope = null)
    {
        if (FindUnicodeTextMap(reference, codeBytes, font, scope) is { } cached) return cached;
        budget.Storage(512);
        var map = new SortedDictionary<int, byte[]>(TextCodeComparer());
        var spaces = new SortedDictionary<int, int>(TextCodeComparer());
        var begun = false;
        var ended = false;
        ReadRawMappingStream(reference, () =>
        {
            ObjectExpect("/CIDInit"); ObjectExpect("/ProcSet");
            ObjectExpect("findresource"); ObjectExpect("begin");
            if (ReadValue(0) is not Number { Integer: > 0 }) throw budget.Malformed();
            ObjectExpect("dict"); ObjectExpect("begin"); ObjectExpect("begincmap");
            begun = true;
            var systemInfo = false; var mapName = false; var mapType = false; var writingMode = false;
            var blocksStarted = false;
            while (true)
            {
                var token = ObjectNext();
                if (token.Text.Length == 0) break;
                budget.Work(1, token.Offset);
                if (token.Text == "begincmap") { if (begun) throw budget.Malformed(token.Offset); begun = true; continue; }
                if (token.Text == "endcmap")
                {
                    if (!systemInfo || !mapName || !mapType || spaces.Count == 0) throw budget.Malformed(token.Offset);
                    ended = true;
                    ObjectExpect("CMapName"); ObjectExpect("currentdict"); ObjectExpect("/CMap");
                    ObjectExpect("defineresource"); ObjectExpect("pop"); ObjectExpect("end"); ObjectExpect("end");
                    if (ObjectNext().Text.Length != 0) throw budget.Malformed(token.Offset);
                    break;
                }
                if (token.Text == "usecmap") throw UnsupportedText(token.Offset);
                if (token.Text.StartsWith('/') || token.Text is "<<" or "(" or "<")
                {
                    ObjectPush(token); var value = ReadValue(0);
                    if (value is not Name key || blocksStarted) throw budget.Malformed(token.Offset);
                    var declaration = ReadValue(0);
                    if (Matches(key.Bytes, "CIDSystemInfo"))
                    {
                        if (systemInfo || declaration is not Dictionary info
                            || !TryGet(info, "Registry", out var registry) || registry is not Text
                            || !TryGet(info, "Ordering", out var ordering) || ordering is not Text
                            || !TryGet(info, "Supplement", out var supplement) || supplement is not Number { Integer: not null }) throw budget.Malformed(token.Offset);
                        systemInfo = true;
                    }
                    else if (Matches(key.Bytes, "CMapName"))
                    {
                        if (mapName || declaration is not Name) throw budget.Malformed(token.Offset);
                        mapName = true;
                    }
                    else if (Matches(key.Bytes, "CMapType"))
                    {
                        if (mapType || declaration is not Number { Integer: { } type }) throw budget.Malformed(token.Offset);
                        if (type != 2) throw UnsupportedText(token.Offset);
                        mapType = true;
                    }
                    else if (Matches(key.Bytes, "WMode"))
                    {
                        if (writingMode || declaration is not Number { Integer: { } mode }) throw budget.Malformed(token.Offset);
                        if (mode != 0) throw UnsupportedText(token.Offset);
                        writingMode = true;
                    }
                    else throw UnsupportedText(token.Offset);
                    ObjectExpect("def");
                    continue;
                }
                if (token.Text[0] is >= '0' and <= '9')
                {
                    var count = ReadNumber(token);
                    var block = ObjectPeek();
                    if (block.Text is not ("begincodespacerange" or "beginbfchar" or "beginbfrange")) throw UnsupportedText(token.Offset);
                    if (!begun || ended || count.Integer is not (>= 1 and <= 100)) throw budget.Malformed(token.Offset);
                    if (!systemInfo || !mapName || !mapType || (block.Text != "begincodespacerange" && spaces.Count == 0)) throw budget.Malformed(token.Offset);
                    blocksStarted = true;
                    ObjectNext();
                    for (var i = 0; i < count.Integer; i++)
                    {
                        budget.Work(1, token.Offset);
                        var source = ReadCode(token.Offset);
                        if (block.Text == "begincodespacerange")
                        {
                            var high = ReadCode(token.Offset);
                            budget.Work(codeBytes, token.Offset);
                            for (var shift = 0; shift < codeBytes * 8; shift += 8)
                                if (((source >> shift) & 255) > ((high >> shift) & 255)) throw budget.Malformed(token.Offset);
                            foreach (var prior in spaces)
                            {
                                budget.Work(codeBytes, token.Offset);
                                var overlap = true;
                                for (var shift = 0; shift < codeBytes * 8; shift += 8)
                                    overlap &= Math.Max((source >> shift) & 255, (prior.Key >> shift) & 255) <= Math.Min((high >> shift) & 255, (prior.Value >> shift) & 255);
                                if (overlap) throw budget.Malformed(token.Offset);
                            }
                            if (spaces.Count >= budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", token.Offset);
                            budget.Storage(128, token.Offset); spaces.Add(source, high);
                        }
                        else
                        {
                            var high = block.Text == "beginbfrange" ? ReadCode(token.Offset) : source;
                            if (high < source) throw budget.Malformed(token.Offset);
                            var destination = ReadValue(0);
                            if (destination is Array array && (block.Text != "beginbfrange" || array.Items.Count != high - source + 1)) throw budget.Malformed(token.Offset);
                            if (destination is not Text and not Array) throw budget.Malformed(token.Offset);
                            if (destination is Text scalar && block.Text == "beginbfrange"
                                && (scalar.Bytes.Length == 0 || high - source > 255 - scalar.Bytes[^1])) throw budget.Malformed(token.Offset);
                            for (var code = source; code <= high; code++)
                            {
                                budget.Work(1, token.Offset);
                                var bytes = destination is Array listed ? listed.Items[code - source] is Text text ? text.Bytes : throw budget.Malformed(token.Offset) : ((Text)destination).Bytes;
                                if (block.Text == "beginbfrange" && destination is Text)
                                {
                                    budget.Storage(32L + bytes.Length, token.Offset);
                                    var next = new byte[bytes.Length];
                                    for (var at = 0; at < bytes.Length; at++) { budget.Work(1, token.Offset); next[at] = bytes[at]; }
                                    next[^1] += (byte)(code - source); bytes = next;
                                }
                                AddMapping(code, bytes, token.Offset);
                            }
                        }
                    }
                    ObjectExpect(block.Text switch { "beginbfchar" => "endbfchar", "beginbfrange" => "endbfrange", _ => "endcodespacerange" });
                    continue;
                }
                if (token.Text is "end" or "CMapName" or "currentdict") throw budget.Malformed(token.Offset);
                throw UnsupportedText(token.Offset);
            }
            if (!begun || !ended || spaces.Count == 0) throw budget.Malformed();
        });
        return map;

        int ReadCode(long offset)
        {
            var value = ReadValue(0) as Text ?? throw budget.Malformed(offset);
            if (value.Bytes.Length != codeBytes) throw budget.Malformed(offset);
            budget.Work(codeBytes, offset);
            return codeBytes == 1 ? value.Bytes[0] : (value.Bytes[0] << 8) | value.Bytes[1];
        }

        void AddMapping(int code, byte[] bytes, long offset)
            => AddTextMapping(map, spaces, codeBytes, code, bytes, offset);
    }

    private void AddTextMapping(SortedDictionary<int, byte[]> map, SortedDictionary<int, int> spaces,
        int codeBytes, int code, byte[] bytes, long offset)
    {
            var inside = false;
            foreach (var range in spaces)
            {
                budget.Work(codeBytes, offset);
                var included = true;
                for (var shift = 0; shift < codeBytes * 8; shift += 8)
                    included &= ((code >> shift) & 255) >= ((range.Key >> shift) & 255) && ((code >> shift) & 255) <= ((range.Value >> shift) & 255);
                inside |= included;
            }
            if (!inside) throw budget.Malformed(offset);
            if (mappingEntries >= extractionLimits.MaxCMapEntries) throw budget.Limit("MaxCMapEntries", offset);
            mappingEntries++;
            if ((codeBytes == 1 && bytes.Length > 512) || bytes.Length % 2 != 0) throw budget.Malformed(offset);
            if (bytes.Length / 2 > extractionLimits.MaxCMapCodeUnits - mappingCodeUnits) throw budget.Limit("MaxCMapCodeUnits", offset);
            mappingCodeUnits += bytes.Length / 2;
            for (var at = 0; at < bytes.Length; at += 2)
            {
                budget.Work(1, offset);
                var ch = (char)((bytes[at] << 8) | bytes[at + 1]);
                if (char.IsLowSurrogate(ch)) throw budget.Malformed(offset);
                if (char.IsHighSurrogate(ch))
                {
                    budget.Work(1, offset);
                    if (at + 3 >= bytes.Length || !char.IsLowSurrogate((char)((bytes[at + 2] << 8) | bytes[at + 3]))) throw budget.Malformed(offset);
                    at += 2;
                }
            }
            budget.Storage(128, offset); map[code] = bytes;
    }

    private IComparer<int> TextCodeComparer()
        => Comparer<int>.Create((left, right) => { budget.Work(1); return left.CompareTo(right); });

}
