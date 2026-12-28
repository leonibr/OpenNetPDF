namespace OpenNetPdf;

// Forward-only cursor: offsets are relative to the caller's current position.
// The outer importer owns stream cleanup and must finish it before committing.
internal sealed class FdfFormDataInput
{
    private readonly Stream source;
    private readonly FormDataImportBudget budget;
    private readonly bool asynchronous;
    private readonly byte[] buffer;
    private int cursor, count;
    private bool ended;
    internal long Position { get; private set; }
    internal long BytesRead { get; private set; }

    internal FdfFormDataInput(Stream source, FormDataImportBudget budget, bool asynchronous)
    { this.source = source; this.budget = budget; this.asynchronous = asynchronous; buffer = budget.Array<byte>(4096, 1); }

    internal async ValueTask<int> Peek()
    {
        budget.Check();
        if (cursor < count) return buffer[cursor];
        if (ended) return -1;
        int request = (int)Math.Min(buffer.Length, budget.MaxInputBytes - BytesRead);
        // One probe byte establishes overflow without draining the source.
        if (request == 0) request = 1;
        int read = asynchronous
            ? await source.ReadAsync(buffer.AsMemory(0, request), budget.Token).ConfigureAwait(false)
            : source.Read(buffer, 0, request);
        budget.Check();
        BytesRead += read;
        if (BytesRead > budget.MaxInputBytes) throw budget.Limit("MaxInputBytes");
        cursor = 0; count = read; ended = read == 0;
        return ended ? -1 : buffer[0];
    }
    internal async ValueTask<int> Take()
    { int value = await Peek().ConfigureAwait(false); if (value >= 0) { budget.Work(); cursor++; Position++; } return value; }
}

internal enum FdfTokenKind { End, Eof, Name, Text, Number, Word, ArrayStart, ArrayEnd, DictionaryStart, DictionaryEnd }
internal sealed class FdfToken(FdfTokenKind kind, long offset, byte[]? bytes = null)
{
    internal readonly FdfTokenKind Kind = kind;
    internal readonly long Offset = offset;
    internal readonly byte[] Bytes = bytes ?? [];
}

internal sealed class FdfFormDataLexer
{
    private readonly FdfFormDataInput input;
    private readonly FormDataImportBudget budget;
    private readonly FdfToken?[] pending;
    private int pendingCount;
    internal FdfFormDataLexer(FdfFormDataInput input, FormDataImportBudget budget)
    { this.input = input; this.budget = budget; pending = budget.Array<FdfToken?>(3); }
    internal void Push(FdfToken token)
    { if (pendingCount == pending.Length) throw new InvalidOperationException(); pending[pendingCount++] = token; }
    internal async ValueTask ReadHeader()
    {
        const string prefix = "%FDF-";
        budget.Node(); budget.Lexical(8); budget.Text(8);
        foreach (char value in prefix) if (await input.Take().ConfigureAwait(false) != value) throw budget.Malformed(0);
        int major = await input.Take().ConfigureAwait(false);
        if (major is < '0' or > '9' || await input.Take().ConfigureAwait(false) != '.') throw budget.Malformed(0);
        int minor = await input.Take().ConfigureAwait(false);
        if (minor is < '0' or > '9') throw budget.Malformed(0);
        if (major != '1' || minor is < '2' or > '7') throw budget.Unsupported(0);
        int next = await input.Take().ConfigureAwait(false);
        if (next is not (10 or 13)) throw budget.Malformed(input.Position);
        if (next == 13 && await input.Peek().ConfigureAwait(false) == 10) await input.Take().ConfigureAwait(false);
    }
    internal async ValueTask<FdfToken> Next()
    {
        if (pendingCount != 0) { var token = pending[--pendingCount]!; pending[pendingCount] = null; return token; }
        while (true)
        {
            int b = await input.Peek().ConfigureAwait(false);
            if (White(b)) { await input.Take().ConfigureAwait(false); continue; }
            long offset = input.Position;
            if (b < 0) return Token(FdfTokenKind.End, offset);
            if (b == '%')
            {
                var comment = NewBytes(); long raw = 0;
                do { budget.Lexical(++raw); budget.Byte(comment, (byte)await input.Take().ConfigureAwait(false)); b = await input.Peek().ConfigureAwait(false); } while (b >= 0 && b is not (10 or 13));
                budget.Node();
                long textBytes = 0; foreach (var item in comment) { budget.Work(); textBytes += item < 128 ? 1 : 2; } budget.Text(textBytes);
                if (comment.Count == 5 && comment[0] == '%' && comment[1] == '%' && comment[2] == 'E' && comment[3] == 'O' && comment[4] == 'F') return Token(FdfTokenKind.Eof, offset);
                continue;
            }
            await input.Take().ConfigureAwait(false);
            if (b == '[') return Token(FdfTokenKind.ArrayStart, offset);
            if (b == ']') return Token(FdfTokenKind.ArrayEnd, offset);
            if (b == '<')
            {
                if (await input.Peek().ConfigureAwait(false) == '<') { await input.Take().ConfigureAwait(false); return Token(FdfTokenKind.DictionaryStart, offset); }
                return await HexText(offset).ConfigureAwait(false);
            }
            if (b == '>')
            { if (await input.Take().ConfigureAwait(false) != '>') throw budget.Malformed(offset); return Token(FdfTokenKind.DictionaryEnd, offset); }
            if (b == '(') return await LiteralText(offset).ConfigureAwait(false);
            if (b == '/') return await Atom(offset, true, -1).ConfigureAwait(false);
            if (Delimiter(b)) throw budget.Malformed(offset);
            return await Atom(offset, false, b).ConfigureAwait(false);
        }
    }
    private List<byte> NewBytes() { budget.Reserve(64); return []; }
    private FdfToken Token(FdfTokenKind kind, long offset, byte[]? bytes = null)
    { budget.Lexical(input.Position - offset); budget.Node(); budget.Reserve(64); return new(kind, offset, bytes); }
    private async ValueTask<FdfToken> Atom(long offset, bool name, int first)
    {
        var bytes = NewBytes(); long raw = name ? 1 : 0;
        if (first >= 0) { budget.Lexical(++raw); budget.Byte(bytes, (byte)first); }
        while (true)
        {
            int b = await input.Peek().ConfigureAwait(false);
            if (b < 0 || White(b) || Delimiter(b)) break;
            await input.Take().ConfigureAwait(false); budget.Lexical(++raw);
            if (name && b == '#')
            {
                int hi = await input.Take().ConfigureAwait(false), lo = await input.Take().ConfigureAwait(false);
                budget.Lexical(raw += 2);
                if (Hex(hi) < 0 || Hex(lo) < 0) throw budget.Malformed(offset);
                b = Hex(hi) * 16 + Hex(lo);
            }
            if (name && b == 0) throw budget.Malformed(offset);
            budget.Byte(bytes, (byte)b);
        }
        var result = budget.Finish(bytes, 1);
        return Token(name ? FdfTokenKind.Name : Number(result) ? FdfTokenKind.Number : FdfTokenKind.Word, offset, result);
    }
    private async ValueTask<FdfToken> HexText(long offset)
    {
        var bytes = NewBytes(); int high = -1; long raw = 1;
        while (true)
        {
            int b = await input.Take().ConfigureAwait(false); budget.Lexical(++raw);
            if (b < 0) throw budget.Malformed(offset);
            if (b == '>') break;
            if (White(b)) continue;
            int nibble = Hex(b); if (nibble < 0) throw budget.Malformed(offset);
            if (high < 0) high = nibble; else { budget.Byte(bytes, (byte)(high * 16 + nibble)); high = -1; }
        }
        if (high >= 0) budget.Byte(bytes, (byte)(high * 16));
        return Token(FdfTokenKind.Text, offset, budget.Finish(bytes, 1));
    }
    private async ValueTask<FdfToken> LiteralText(long offset)
    {
        var bytes = NewBytes(); long raw = 1, depth = 1;
        while (true)
        {
            int b = await input.Take().ConfigureAwait(false); budget.Lexical(++raw);
            if (b < 0) throw budget.Malformed(offset);
            if (b == '(') { budget.Depth(++depth); }
            if (b == ')') depth--;
            if (b == ')' && depth == 0) break;
            if (b == '\\')
            {
                b = await input.Take().ConfigureAwait(false); budget.Lexical(++raw);
                if (b < 0) throw budget.Malformed(offset);
                if (b is 10 or 13)
                { if (b == 13 && await input.Peek().ConfigureAwait(false) == 10) { await input.Take().ConfigureAwait(false); budget.Lexical(++raw); } continue; }
                if (b is >= '0' and <= '7')
                {
                    int value = b - '0';
                    for (int i = 0; i < 2; i++) { int next = await input.Peek().ConfigureAwait(false); if (next is < '0' or > '7') break; await input.Take().ConfigureAwait(false); budget.Lexical(++raw); value = value * 8 + next - '0'; }
                    b = value & 255;
                }
                else b = b switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => b };
            }
            else if (b == 13)
            { b = 10; if (await input.Peek().ConfigureAwait(false) == 10) { await input.Take().ConfigureAwait(false); budget.Lexical(++raw); } }
            budget.Byte(bytes, (byte)b);
        }
        return Token(FdfTokenKind.Text, offset, budget.Finish(bytes, 1));
    }
    internal static bool White(int b) => b is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(int b) => b is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
    private static int Hex(int b) => b is >= '0' and <= '9' ? b - '0' : b is >= 'A' and <= 'F' ? b - 'A' + 10 : b is >= 'a' and <= 'f' ? b - 'a' + 10 : -1;
    private bool Number(byte[] bytes)
    {
        bool digit = false, dot = false;
        for (int i = 0; i < bytes.Length; i++)
        { budget.Work(); byte b = bytes[i]; if (i == 0 && b is (byte)'+' or (byte)'-') continue; if (b == '.' && !dot) { dot = true; continue; } if (b is < (byte)'0' or > (byte)'9') return false; digit = true; }
        return digit;
    }
}
