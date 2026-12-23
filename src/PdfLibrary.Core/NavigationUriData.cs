namespace PdfLibrary;

// RFC 3986 sections 2/3 and RFC 6068 section 2, narrowed by the navigation
// contract's scheme, credential and injection restrictions. Never resolves or
// normalizes a URI. All scans are allocation-free and charge the owner's work.
internal static class NavigationUriData
{
    internal static bool IsValid(string uri, Action<long> work)
    {
        if (uri is null) return false;
        var text = uri.AsSpan();
        for (var i = 0; i < text.Length; i++)
        {
            work(1);
            if (text[i] <= 32 || text[i] >= 127 || text[i] == '\\') return false;
            if (text[i] != '%') continue;
            if (i + 2 >= text.Length) return false;
            var high = Hex(text[i + 1]); var low = Hex(text[i + 2]);
            if (high < 0 || low < 0) return false;
            var value = 16 * high + low;
            if (value is 0 or 10 or 13) return false;
            i += 2;
        }
        if (text.StartsWith("http:", StringComparison.OrdinalIgnoreCase)) return Http(text[5..], work);
        if (text.StartsWith("https:", StringComparison.OrdinalIgnoreCase)) return Http(text[6..], work);
        if (text.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) return Mail(text[7..], work);
        return false;
    }

    private static bool Http(ReadOnlySpan<char> text, Action<long> work)
    {
        if (!text.StartsWith("//", StringComparison.Ordinal)) return false;
        var end = 2;
        while (end < text.Length && text[end] is not ('/' or '?' or '#')) { work(1); end++; }
        if (!Authority(text[2..end], work)) return false;
        var query = false; var fragment = false;
        for (var i = end; i < text.Length; i++)
        {
            work(1); var c = text[i];
            if (c == '#' && !fragment) { fragment = true; continue; }
            if (c == '?' && !fragment) { query = true; continue; }
            if (c == '%') { i += 2; continue; }
            if (Unreserved(c) || SubDelimiter(c) || c is ':' or '@' or '/'
                || (query || fragment) && c == '?') continue;
            return false;
        }
        return true;
    }

    private static bool Authority(ReadOnlySpan<char> text, Action<long> work)
    {
        if (text.IsEmpty) return false;
        var end = 0;
        if (text[0] == '[')
        {
            end = 1;
            while (end < text.Length && text[end] != ']') { work(1); end++; }
            if (end == text.Length || !IpLiteral(text[1..end], work)) return false;
            end++;
        }
        else
        {
            while (end < text.Length && text[end] != ':')
            {
                work(1); var c = text[end];
                if (c == '%')
                {
                    // The same allocation-free escaped-scalar decoder serves
                    // encoded UTF-8 reg-names and mailbox text. It rejects lone
                    // continuations, overlong forms, surrogates and truncation.
                    var escaped = new MailReader(text[end..], work);
                    if (escaped.Read() < 0) return false;
                    end += escaped.Position; continue;
                }
                if (!Unreserved(c) && !SubDelimiter(c)) return false;
                end++;
            }
            if (end == 0) return false;
        }
        if (end == text.Length) return true;
        if (text[end++] != ':') return false;
        // RFC 3986 port = *DIGIT: no invented numeric range or length limit.
        for (; end < text.Length; end++) { work(1); if (!Digit(text[end])) return false; }
        return true;
    }

    private static bool IpLiteral(ReadOnlySpan<char> text, Action<long> work)
    {
        if (text.IsEmpty) return false;
        if (text[0] is 'v' or 'V')
        {
            var at = 1;
            while (at < text.Length && Hex(text[at]) >= 0) { work(1); at++; }
            if (at == 1 || at >= text.Length || text[at++] != '.' || at == text.Length) return false;
            for (; at < text.Length; at++)
            { work(1); if (!Unreserved(text[at]) && !SubDelimiter(text[at]) && text[at] != ':') return false; }
            return true;
        }
        var index = 0; var groups = 0; var compressed = false;
        if (text[0] == ':')
        {
            if (text.Length < 2 || text[1] != ':') return false;
            index = 2; compressed = true;
        }
        while (index < text.Length)
        {
            var start = index;
            while (index < text.Length && text[index] != ':')
            {
                work(1);
                if (text[index] == '.')
                    return groups <= 6 && Ipv4(text[start..], work)
                        && (compressed ? groups + 2 < 8 : groups + 2 == 8);
                if (Hex(text[index]) < 0 || index - start >= 4) return false;
                index++;
            }
            if (index == start || ++groups > 8) return false;
            if (index == text.Length) break;
            index++;
            if (index < text.Length && text[index] == ':')
            {
                if (compressed) return false;
                compressed = true; index++;
            }
            else if (index == text.Length) return false;
        }
        return compressed ? groups < 8 : groups == 8;
    }

    private static bool Ipv4(ReadOnlySpan<char> text, Action<long> work)
    {
        var index = 0;
        for (var part = 0; part < 4; part++)
        {
            var start = index; var value = 0;
            while (index < text.Length && Digit(text[index]))
            {
                work(1); value = value * 10 + text[index++] - '0';
                if (index - start > 3 || value > 255) return false;
            }
            if (index == start || index - start > 1 && text[start] == '0') return false;
            if (part == 3) return index == text.Length;
            if (index == text.Length || text[index++] != '.') return false;
        }
        return false;
    }

    private static bool Mail(ReadOnlySpan<char> text, Action<long> work)
    {
        var end = 0;
        while (end < text.Length && text[end] is not ('?' or '#')) { work(1); end++; }
        if (end != 0)
        {
            var reader = new MailReader(text[..end], work);
            do { if (!Address(ref reader)) return false; }
            while (reader.Take(','));
            if (!reader.End) return false;
        }
        var at = end;
        if (at < text.Length && text[at] == '?')
        {
            at++;
            while (true)
            {
                if (!MailField(text, ref at, '=', work)) return false;
                if (at == text.Length || text[at++] != '=') return false;
                if (!MailField(text, ref at, '&', work)) return false;
                if (at == text.Length || text[at] == '#') break;
                at++;
            }
        }
        if (at < text.Length && text[at] == '#')
        {
            for (at++; at < text.Length; at++)
            {
                work(1); var c = text[at];
                if (c == '%') { at += 2; continue; }
                if (!Unreserved(c) && !SubDelimiter(c) && c is not (':' or '@' or '/' or '?')) return false;
            }
        }
        return at == text.Length;
    }

    private static bool MailField(ReadOnlySpan<char> text, ref int at, char stop, Action<long> work)
    {
        while (at < text.Length && text[at] != stop && text[at] != '#')
        {
            work(1); var c = text[at];
            if (c == '%')
            {
                var reader = new MailReader(text[at..], work);
                if (reader.Read() < 0) return false;
                at += reader.Position; continue;
            }
            if (!Unreserved(c) && c is not ('!' or '$' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or ':' or '@')) return false;
            at++;
        }
        return true;
    }

    private static bool Address(ref MailReader reader)
    {
        if (reader.Take('"'))
        {
            while (true)
            {
                var c = reader.Read();
                if (c < 0) return false;
                if (c == '"') break;
                if (c == '\\') { c = reader.Read(); if (c < 32 || c > 126) return false; }
                else if (c < 33 || c == 127) return false;
            }
        }
        else if (!Atom(ref reader)) return false;
        if (!reader.Take('@')) return false;
        if (reader.Take('['))
        {
            while (true)
            {
                var c = reader.Read();
                if (c == ']') return true;
                if (c < 33 || c > 126 || c is '[' or '\\') return false;
            }
        }
        return Atom(ref reader);
    }

    private static bool Atom(ref MailReader reader)
    {
        var count = 0;
        while (!reader.End)
        {
            var c = reader.Peek();
            if (c == '.') { if (count == 0) return false; reader.Read(); count = 0; continue; }
            if (!(c >= 128 || c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z'
                || c >= '0' && c <= '9' || c is '!' or '#' or '$' or '%' or '&' or '\''
                    or '*' or '+' or '-' or '/' or '=' or '?' or '^' or '_' or '`' or '{' or '|' or '}' or '~')) break;
            reader.Read(); count++;
        }
        return count != 0;
    }

    private ref struct MailReader
    {
        private readonly ReadOnlySpan<char> text;
        private readonly Action<long> work;
        private int position;
        internal MailReader(ReadOnlySpan<char> text, Action<long> work)
        { this.text = text; this.work = work; position = 0; }
        internal int Position => position;
        internal bool End => position == text.Length;
        internal int Peek() { var saved = position; var c = Read(); position = saved; return c; }
        internal bool Take(char wanted)
        {
            // Escaped reserved delimiters are mailbox data, not URI separators.
            if (wanted is '@' or ',' && (End || text[position] != wanted)) return false;
            var saved = position; if (Read() == wanted) return true; position = saved; return false;
        }
        internal int Read()
        {
            if (End) return -1;
            work(1);
            var c = text[position++];
            if (c != '%')
            {
                // RFC 6068 requires these characters percent-encoded within
                // an address, even when the decoded mailbox grammar allows them.
                return (Unreserved(c) || SubDelimiter(c) || c is ':' or '@')
                    && c is not ('&' or ';' or '=') ? c : -2;
            }
            var value = Byte();
            if (value < 128) return value;
            var remaining = value is >= 0xC2 and <= 0xDF ? 1
                : value is >= 0xE0 and <= 0xEF ? 2 : value is >= 0xF0 and <= 0xF4 ? 3 : -1;
            if (remaining < 0) return -2;
            var scalar = value & (0x7F >> (remaining + 1));
            var minimum = remaining == 1 ? 0x80 : remaining == 2 ? 0x800 : 0x10000;
            for (var n = 0; n < remaining; n++)
            {
                work(1);
                if (position >= text.Length || text[position++] != '%') return -2;
                var next = Byte(); if (next < 0x80 || next > 0xBF) return -2;
                scalar = (scalar << 6) | (next & 63);
            }
            return scalar < minimum || scalar > 0x10FFFF || scalar is >= 0xD800 and <= 0xDFFF ? -2 : scalar;
        }
        private int Byte()
        {
            if (position + 1 >= text.Length) { position = text.Length; return -2; }
            var high = Hex(text[position++]); var low = Hex(text[position++]);
            return high < 0 || low < 0 ? -2 : 16 * high + low;
        }
    }

    private static bool Digit(char c) => c is >= '0' and <= '9';
    private static bool Unreserved(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '-' or '.' or '_' or '~';
    private static bool SubDelimiter(char c) => c is '!' or '$' or '&' or '\'' or '(' or ')' or '*' or '+' or ',' or ';' or '=';
    private static int Hex(char c) => c is >= '0' and <= '9' ? c - '0'
        : c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
}
