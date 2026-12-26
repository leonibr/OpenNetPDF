namespace OpenNetPdf;

// One preparation owns its indexes; the immutable pinned source literals are
// accounted for by a temporary table floor. No mutable global Unicode cache.
internal sealed class Unicode32Tables : IDisposable
{
    private readonly PdfSecurityWork work;
    private long storage;
    private int[] decompositions = [], scalars = [], combining = [], compositeValues = [], exclusions = [];
    private long[] compositeKeys = [];
    private int[][] ranges = [];
    private int compositeCount;

    private Unicode32Tables(PdfSecurityWork work) { this.work = work; }
    internal static Unicode32Tables Create(PdfSecurityWork work)
    {
        PdfSecurityPassword.Charge(work, 1); work.Reserve(256);
        Unicode32Tables tables;
        try { tables = new Unicode32Tables(work) { storage = 256 }; }
        catch { work.Release(256); throw; }
        try { tables.Load(); return tables; }
        catch { tables.Dispose(); throw; }
    }
    private void Reserve(long amount) { work.Reserve(amount); storage = checked(storage + amount); }
    private int[] Integers(int count)
    {
        Reserve(64L + 4L * count); PdfSecurityPassword.Charge(work, count);
        return new int[count];
    }
    private void Load()
    {
        Reserve(Unicode32RawData.StorageBytes);
        int entries = 0, scalarCount = 0, classes = 0, pairs = 0, at = 0;
        string source = Unicode32RawData.UnicodeData;
        while (at < source.Length)
        {
            var line = Line(source, ref at);
            if (Decimal(Field(line, 3)) != 0) classes++;
            var mapping = Mapping(Field(line, 5));
            int count = MappingCount(mapping);
            if (count != 0) { entries++; scalarCount = checked(scalarCount + count); }
            if (count == 2 && !Field(line, 5).StartsWith("<")) pairs++;
        }
        decompositions = Integers(checked(3 * entries)); scalars = Integers(scalarCount);
        combining = Integers(checked(2 * classes)); compositeValues = Integers(pairs);
        Reserve(64L + 8L * pairs); PdfSecurityPassword.Charge(work, pairs); compositeKeys = new long[pairs];
        int di = 0, si = 0, ci = 0; at = 0;
        while (at < source.Length)
        {
            var line = Line(source, ref at); int cp = Hex(Field(line, 0));
            int cc = Decimal(Field(line, 3));
            if (cc != 0) { combining[ci++] = cp; combining[ci++] = cc; }
            var mapping = Mapping(Field(line, 5)); int count = MappingCount(mapping);
            if (count == 0) continue;
            decompositions[di++] = cp; decompositions[di++] = si; decompositions[di++] = count;
            while (!mapping.IsEmpty) scalars[si++] = Hex(Token(ref mapping));
        }
        string excludedSource = Unicode32RawData.CompositionExclusions;
        at = 0; int excludedCount = 0;
        while (at < excludedSource.Length)
        {
            var line = Line(excludedSource, ref at); if (!line.IsEmpty && line[0] != '#') excludedCount++;
        }
        exclusions = Integers(excludedCount); at = 0; int excludedIndex = 0;
        while (at < excludedSource.Length)
        {
            var line = Line(excludedSource, ref at); if (line.IsEmpty || line[0] == '#') continue;
            int end = line.IndexOf('#'); if (end >= 0) line = line[..end].Trim();
            exclusions[excludedIndex++] = Hex(line);
        }
        at = 0;
        while (at < source.Length)
        {
            var line = Line(source, ref at); var raw = Field(line, 5);
            if (raw.IsEmpty || raw[0] == '<' || MappingCount(raw) != 2) continue;
            int cp = Hex(Field(line, 0)), first = Hex(Token(ref raw)), second = Hex(Token(ref raw));
            if (CombiningClass(first) != 0 || Excluded(cp)) continue;
            compositeKeys[compositeCount] = ((long)first << 21) | (uint)second;
            compositeValues[compositeCount++] = cp;
        }
        SortComposites();
        Reserve(192); ranges = new int[14][];
        ranges[0] = Range("A.1"); ranges[1] = Range("B.1"); ranges[2] = Range("C.1.2");
        ranges[3] = Range("C.2.1"); ranges[4] = Range("C.2.2"); ranges[5] = Range("C.3");
        ranges[6] = Range("C.4"); ranges[7] = Range("C.5"); ranges[8] = Range("C.6");
        ranges[9] = Range("C.7"); ranges[10] = Range("C.8"); ranges[11] = Range("C.9");
        ranges[12] = Range("D.1"); ranges[13] = Range("D.2");
    }

    internal bool Nothing(int cp) => Contains(ranges[1], cp);
    internal bool Space(int cp) => Contains(ranges[2], cp);
    internal bool RandAl(int cp) => Contains(ranges[12], cp);
    internal bool L(int cp) => Contains(ranges[13], cp);
    internal bool Prohibited(int cp)
    {
        if (Contains(ranges[0], cp)) return true;
        for (int i = 2; i <= 11; i++) if (Contains(ranges[i], cp)) return true;
        return false;
    }
    private bool Contains(int[] table, int cp)
    {
        int low = 0, high = table.Length / 2 - 1;
        while (low <= high)
        {
            PdfSecurityPassword.Charge(work, 1); int middle = low + (high - low) / 2;
            if (cp < table[2 * middle]) high = middle - 1;
            else if (cp > table[2 * middle + 1]) low = middle + 1; else return true;
        }
        return false;
    }
    internal int CombiningClass(int cp)
    {
        int low = 0, high = combining.Length / 2 - 1;
        while (low <= high)
        {
            PdfSecurityPassword.Charge(work, 1); int middle = low + (high - low) / 2, candidate = combining[2 * middle];
            if (cp < candidate) high = middle - 1; else if (cp > candidate) low = middle + 1; else return combining[2 * middle + 1];
        }
        return 0;
    }
    internal ReadOnlySpan<int> Decomposition(int cp)
    {
        int low = 0, high = decompositions.Length / 3 - 1;
        while (low <= high)
        {
            PdfSecurityPassword.Charge(work, 1); int middle = low + (high - low) / 2, candidate = decompositions[3 * middle];
            if (cp < candidate) high = middle - 1; else if (cp > candidate) low = middle + 1;
            else return scalars.AsSpan(decompositions[3 * middle + 1], decompositions[3 * middle + 2]);
        }
        return [];
    }
    internal int Compose(int first, int second)
    {
        PdfSecurityPassword.Charge(work, 1);
        if (first is >= 0x1100 and < 0x1113 && second is >= 0x1161 and < 0x1176)
            return 0xAC00 + ((first - 0x1100) * 21 + second - 0x1161) * 28;
        if (first is >= 0xAC00 and < 0xD7A4 && (first - 0xAC00) % 28 == 0 && second is > 0x11A7 and < 0x11C3)
            return first + second - 0x11A7;
        long key = ((long)first << 21) | (uint)second; int low = 0, high = compositeCount - 1;
        while (low <= high)
        {
            PdfSecurityPassword.Charge(work, 1); int middle = low + (high - low) / 2;
            if (key < compositeKeys[middle]) high = middle - 1;
            else if (key > compositeKeys[middle]) low = middle + 1; else return compositeValues[middle];
        }
        return -1;
    }

    private ReadOnlySpan<char> Line(string source, ref int at)
    {
        int start = at;
        while (at < source.Length && source[at] != '\n') { PdfSecurityPassword.Charge(work, 1); at++; }
        int end = at; if (at < source.Length) at++;
        return source.AsSpan(start, end - start).Trim();
    }
    private ReadOnlySpan<char> Field(ReadOnlySpan<char> line, int field)
    {
        for (int i = 0; i < field; i++)
        {
            int end = line.IndexOf(';'); if (end < 0) throw new InvalidOperationException("Invalid pinned Unicode data.");
            PdfSecurityPassword.Charge(work, end + 1L); line = line[(end + 1)..];
        }
        int stop = line.IndexOf(';'); return stop < 0 ? line : line[..stop];
    }
    private ReadOnlySpan<char> Mapping(ReadOnlySpan<char> value)
    {
        if (!value.IsEmpty && value[0] == '<')
        {
            int end = value.IndexOf('>'); if (end < 0) throw new InvalidOperationException("Invalid pinned Unicode mapping.");
            PdfSecurityPassword.Charge(work, end + 1L); value = value[(end + 1)..].Trim();
        }
        return value;
    }
    private int MappingCount(ReadOnlySpan<char> value)
    { int count = 0; while (!value.IsEmpty) { Token(ref value); count++; } return count; }
    private ReadOnlySpan<char> Token(ref ReadOnlySpan<char> value)
    {
        value = value.Trim(); int end = value.IndexOf(' '); if (end < 0) end = value.Length;
        PdfSecurityPassword.Charge(work, end + 1L); var token = value[..end]; value = value[end..].Trim(); return token;
    }
    private int Hex(ReadOnlySpan<char> value)
    {
        int result = 0;
        foreach (char c in value)
        {
            PdfSecurityPassword.Charge(work, 1); int digit = c is >= '0' and <= '9' ? c - '0' : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
            if (digit < 0) throw new InvalidOperationException("Invalid pinned Unicode scalar."); result = checked(result * 16 + digit);
        }
        return result;
    }
    private int Decimal(ReadOnlySpan<char> value)
    {
        int result = 0;
        foreach (char c in value) { PdfSecurityPassword.Charge(work, 1); if (c is < '0' or > '9') throw new InvalidOperationException("Invalid pinned Unicode class."); result = checked(result * 10 + c - '0'); }
        return result;
    }
    private bool Excluded(int cp)
    {
        foreach (int excluded in exclusions) { PdfSecurityPassword.Charge(work, 1); if (cp == excluded) return true; }
        return false;
    }
    private int[] Range(string name)
    {
        Reserve(256); string start = "----- Start Table " + name + " -----", end = "----- End Table " + name + " -----";
        string source = Unicode32RawData.StringPrepRanges;
        int first = Find(source, start, 0), last = Find(source, end, first + start.Length);
        int at = first + start.Length, count = 0;
        while (at < last) if (RangeLine(Line(source, ref at), out _, out _)) count++;
        var result = Integers(checked(2 * count)); at = first + start.Length; int index = 0;
        while (at < last) if (RangeLine(Line(source, ref at), out int low, out int high)) { result[index++] = low; result[index++] = high; }
        return result;
    }
    private int Find(string source, string token, int start)
    {
        for (int i = start; i <= source.Length - token.Length; i++)
        {
            PdfSecurityPassword.Charge(work, 1); if (source[i] != token[0]) continue;
            int j = 1; while (j < token.Length && source[i + j] == token[j]) { PdfSecurityPassword.Charge(work, 1); j++; }
            if (j == token.Length) return i;
        }
        throw new InvalidOperationException("Missing pinned stringprep table.");
    }
    private bool RangeLine(ReadOnlySpan<char> line, out int low, out int high)
    {
        low = high = 0; int length = 0;
        while (length < line.Length && (line[length] is >= '0' and <= '9' or >= 'A' and <= 'F')) { PdfSecurityPassword.Charge(work, 1); length++; }
        if (length < 4 || length > 6) return false;
        low = Hex(line[..length]); high = low;
        if (length < line.Length && line[length] == '-')
        {
            var tail = line[(length + 1)..]; int n = 0;
            while (n < tail.Length && (tail[n] is >= '0' and <= '9' or >= 'A' and <= 'F')) { PdfSecurityPassword.Charge(work, 1); n++; }
            high = Hex(tail[..n]);
        }
        return true;
    }
    private void SortComposites()
    {
        for (int i = compositeCount / 2 - 1; i >= 0; i--) Sift(i, compositeCount);
        for (int end = compositeCount - 1; end > 0; end--) { Swap(0, end); Sift(0, end); }
    }
    private void Sift(int root, int count)
    {
        while (root < count / 2)
        {
            PdfSecurityPassword.Charge(work, 4); int child = root * 2 + 1;
            if (child + 1 < count && compositeKeys[child] < compositeKeys[child + 1]) child++;
            if (compositeKeys[root] >= compositeKeys[child]) return; Swap(root, child); root = child;
        }
    }
    private void Swap(int a, int b)
    {
        PdfSecurityPassword.Charge(work, 4);
        (compositeKeys[a], compositeKeys[b]) = (compositeKeys[b], compositeKeys[a]);
        (compositeValues[a], compositeValues[b]) = (compositeValues[b], compositeValues[a]);
    }
    public void Dispose()
    {
        decompositions = scalars = combining = compositeValues = exclusions = []; compositeKeys = []; ranges = [];
        long owned = storage; storage = 0; if (owned != 0) work.Release(owned);
    }
}
