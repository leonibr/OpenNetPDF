namespace OpenNetPdf;

internal sealed partial class ContentEditFontData
{
    private enum TokenKind { End, Word, Name, String, ArrayStart, ArrayEnd, DictionaryStart, DictionaryEnd }
    private readonly record struct Token(TokenKind Kind, int Start, int Length, int DecodedLength = 0);

    private Token Next()
    {
        while (position < input.Length)
        {
            int value = Peek();
            if (White(value)) { Take(); continue; }
            if (value != '%') break;
            while (position < input.Length && Peek() is not (10 or 13)) Take();
        }
        if (position == input.Length) return default;
        int start = position, first = Take();
        if (first == '[') return new(TokenKind.ArrayStart, start, 1);
        if (first == ']') return new(TokenKind.ArrayEnd, start, 1);
        if (first is '<' or '>')
        {
            if (position < input.Length && Peek() == first)
            { Take(); return new(first == '<' ? TokenKind.DictionaryStart : TokenKind.DictionaryEnd, start, 2); }
            if (first == '>') throw Malformed();
            int count = ScanString(true, default, false);
            return new(TokenKind.String, start, position - start, count);
        }
        if (first == '(')
        {
            int count = ScanString(false, default, false);
            return new(TokenKind.String, start, position - start, count);
        }
        if (first is ')' or '{' or '}') throw Malformed();
        while (position < input.Length && !White(Peek()) && !Delimiter(Peek())) Take();
        return new(first == '/' ? TokenKind.Name : TokenKind.Word, start, position - start);
    }

    private byte[] ReadBytes(Token token)
    {
        if (token.Kind != TokenKind.String) throw Malformed();
        Reserve(ArrayStorage(token.DecodedLength));
        Charge(token.DecodedLength);
        var bytes = new byte[token.DecodedLength];
        int saved = position;
        try
        {
            position = token.Start + 1;
            int count = ScanString(input.Span[token.Start] == '<', bytes, true);
            if (count != bytes.Length || position != token.Start + token.Length) throw Malformed();
            return bytes;
        }
        finally { position = saved; }
    }

    private int ScanString(bool hex, Span<byte> destination, bool write)
    {
        int count = 0;
        if (hex)
        {
            int high = -1;
            while (position < input.Length)
            {
                int value = Take();
                if (value == '>')
                {
                    if (high >= 0) { if (write) destination[count] = (byte)(high << 4); count++; }
                    return count;
                }
                if (White(value)) continue;
                int digit = Hex(value);
                if (digit < 0) throw Malformed();
                if (high < 0) high = digit;
                else { if (write) destination[count] = (byte)((high << 4) | digit); count++; high = -1; }
            }
        }
        else
        {
            int depth = 1;
            while (position < input.Length)
            {
                int value = Take();
                if (value == '(') depth++;
                else if (value == ')') { if (--depth == 0) return count; }
                else if (value == '\\')
                {
                    value = Take();
                    if (value is 10 or 13)
                    {
                        if (value == 13 && position < input.Length && Peek() == 10) Take();
                        continue;
                    }
                    if (value is >= '0' and <= '7')
                    {
                        int octal = value - '0';
                        for (int i = 1; i < 3 && position < input.Length; i++)
                        {
                            int next = Peek(); if (next is not (>= '0' and <= '7')) break;
                            octal = octal * 8 + Take() - '0';
                        }
                        value = octal & 255;
                    }
                    else value = value switch { 'n' => 10, 'r' => 13, 't' => 9, 'b' => 8, 'f' => 12, _ => value };
                }
                else if (value == 13)
                {
                    if (position < input.Length && Peek() == 10) Take();
                    value = 10;
                }
                if (write) destination[count] = (byte)value;
                count++;
            }
        }
        throw Malformed();
    }

    private int Peek() { Charge(1); return input.Span[position]; }
    private int Take()
    {
        Charge(1); if (position >= input.Length) throw Malformed();
        return input.Span[position++];
    }
    private static bool White(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
    private static bool Delimiter(int value) => value is '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%';
    private static int Hex(int value) => value is >= '0' and <= '9' ? value - '0'
        : value is >= 'A' and <= 'F' ? value - 'A' + 10 : value is >= 'a' and <= 'f' ? value - 'a' + 10 : -1;

    private bool Word(Token token, string text)
        => token.Kind == TokenKind.Word && Equal(input.Span.Slice(token.Start, token.Length), text);

    private bool Name(Token token, string text)
    {
        if (token.Kind != TokenKind.Name) return false;
        int at = token.Start + 1, end = token.Start + token.Length, written = 0;
        bool equal = true;
        while (at < end)
        {
            Charge(1); int value = input.Span[at++];
            if (value == '#')
            {
                if (end - at < 2) throw Malformed();
                Charge(2); int high = Hex(input.Span[at++]), low = Hex(input.Span[at++]);
                if (high < 0 || low < 0) throw Malformed();
                value = (high << 4) | low;
            }
            if (value == 0) throw Malformed();
            equal &= written < text.Length && value == text[written]; written++;
        }
        return equal && written == text.Length;
    }

    private long Integer(Token token)
    {
        if (token.Kind != TokenKind.Word || token.Length == 0) throw Malformed();
        int at = token.Start, end = token.Start + token.Length;
        bool negative = input.Span[at] == '-';
        if (input.Span[at] is (byte)'+' or (byte)'-') at++;
        if (at == end) throw Malformed();
        // PDF's lexical integer profile has no decimal point/exponent. Handle the
        // negative long endpoint without overflowing an intermediate signed value.
        ulong value = 0, maximum = negative ? 9223372036854775808UL : long.MaxValue;
        for (; at < end; at++)
        {
            Charge(1); int digit = input.Span[at] - '0';
            if (digit is < 0 or > 9 || value > (maximum - (uint)digit) / 10UL) throw Malformed();
            value = value * 10 + (uint)digit;
        }
        return negative ? value == 9223372036854775808UL ? long.MinValue : -(long)value : (long)value;
    }

    private bool LooksInteger(Token token)
    {
        if (token.Kind != TokenKind.Word || token.Length == 0) return false;
        int at = token.Start, end = at + token.Length;
        if (input.Span[at] is (byte)'+' or (byte)'-') at++;
        if (at == end) return false;
        for (; at < end; at++)
        { Charge(1); if (input.Span[at] is < (byte)'0' or > (byte)'9') return false; }
        return true;
    }

    private void ExpectWord(string word) { if (!Word(Next(), word)) throw Malformed(); }
    private void ExpectName(string name) { if (!Name(Next(), name)) throw Malformed(); }
}
