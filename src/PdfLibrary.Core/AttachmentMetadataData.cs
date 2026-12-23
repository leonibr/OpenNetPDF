namespace PdfLibrary;

// CPU-only metadata rules. Source filename text remains inert original data;
// ValidFileName is an authoring rule, never source-filespec admission policy.
internal static class AttachmentMetadataData
{
    internal static bool ValidFileName(string value, Action<long> work)
    {
        work(1);
        if (value is null || value.Length is < 1 or > 510) return false;
        var scalars = 0;
        for (var at = 0; at < value.Length;)
        {
            work(2);
            if (!ReadScalar(value, ref at, out var scalar) || Excluded(scalar)
                || ++scalars > 255) return false;
        }
        if (value[^1] is '.' or ' ') return false;
        return !Reserved(value.AsSpan(), work);
    }

    internal static bool ValidMediaType(string value, Action<long> work)
    {
        work(1);
        if (value is null || value.Length < 3) return false;
        var slash = -1;
        for (var at = 0; at < value.Length; at++)
        {
            work(1);
            var c = value[at];
            if (c == '/')
            {
                if (slash >= 0 || at == 0 || at == value.Length - 1) return false;
                slash = at;
            }
            else if (c <= 32 || c >= 127
                || c is '(' or ')' or '<' or '>' or '@' or ',' or ';' or ':'
                    or '\\' or '"' or '[' or ']' or '?' or '=') return false;
        }
        return slash >= 0;
    }

    // Exact I36 lexical profile; accepted precision and zone spelling remain
    // untouched. Diagnostic classification belongs to the admitting boundary.
    internal static bool ValidDate(string value, Action<long> work)
    {
        work(1);
        if (value is null || value.Length is < 6 or > 23) return false;
        work(value.Length);
        if (value[0] != 'D' || value[1] != ':') return false;
        for (var index = 2; index < 6; index++)
            if (value[index] is < '0' or > '9') return false;

        var at = 6;
        var component = 0;
        while (at < value.Length && value[at] is >= '0' and <= '9')
        {
            if (component == 5 || at + 1 == value.Length
                || value[at + 1] is < '0' or > '9') return false;
            var number = (value[at] - '0') * 10 + value[at + 1] - '0';
            var valid = component switch
            {
                0 => number is >= 1 and <= 12,
                1 => number is >= 1 and <= 31,
                2 => number <= 23,
                _ => number <= 59
            };
            if (!valid) return false;
            component++;
            at += 2;
        }
        if (at == value.Length) return true;
        if (value[at++] is not ('+' or '-' or 'Z')) return false;
        var remaining = value.Length - at;
        if (remaining == 0) return true;
        if (remaining is not (2 or 3 or 5 or 6)
            || value[at] is < '0' or > '9'
            || value[at + 1] is < '0' or > '9'
            || (value[at] - '0') * 10 + value[at + 1] - '0' > 23) return false;
        if (remaining == 2) return true;
        if (value[at + 2] != '\'') return false;
        if (remaining == 3) return true;
        return value[at + 3] is >= '0' and <= '9'
            && value[at + 4] is >= '0' and <= '9'
            && (value[at + 3] - '0') * 10 + value[at + 4] - '0' <= 59
            && (remaining == 5 || value[at + 5] == '\'');
    }

    // Always creates a separately owned, bounded string. Malformed UTF-16 is
    // rejected, including beyond the truncation boundary; it is not repaired.
    // Caller owns diagnostic translation and the returned storage debit.
    internal static string SuggestFileName(string displayName, Action<long> work,
        Action<long> signedStorage, out long ownedStorage, out long utf8Bytes)
    {
        ownedStorage = utf8Bytes = 0;
        ArgumentNullException.ThrowIfNull(displayName);
        Span<char> candidate = stackalloc char[511];
        var length = 0;
        var scalars = 0;
        for (var at = 0; at < displayName.Length;)
        {
            work(2);
            var start = at;
            if (!ReadScalar(displayName, ref at, out var scalar))
                throw new ArgumentException("Invalid Unicode filename text.", nameof(displayName));
            if (scalars == 255) continue;
            scalars++;
            if (Excluded(scalar)) candidate[length++] = '_';
            else
            {
                candidate[length++] = displayName[start];
                if (at - start == 2) candidate[length++] = displayName[start + 1];
            }
        }
        // Trimming before and after truncation has the same bounded prefix:
        // only trailing characters are removed, never interior characters.
        while (length > 0 && candidate[length - 1] is '.' or ' ')
        { work(1); length--; }
        if (length == 0)
        {
            const string fallback = "attachment.bin";
            work(fallback.Length);
            fallback.AsSpan().CopyTo(candidate);
            length = fallback.Length;
            scalars = fallback.Length;
        }
        if (Reserved(candidate[..length], work))
        {
            // A reserved basename is at most four ASCII characters. Its
            // extension may contain supplementary scalars, so truncate whole
            // scalar values before adding the reserved-name prefix.
            var keep = length;
            var count = 0;
            for (var at = 0; at < length;)
            {
                work(2);
                var start = at++;
                if (char.IsHighSurrogate(candidate[start])) at++;
                if (++count == 255) { keep = start; break; }
            }
            while (keep > 0 && candidate[keep - 1] is '.' or ' ')
            { work(1); keep--; }
            work(keep + 1);
            candidate[..keep].CopyTo(candidate[1..]);
            candidate[0] = '_';
            length = keep + 1;
        }
        long bytes = 0;
        for (var at = 0; at < length; at++)
        {
            work(2);
            var c = candidate[at];
            if (char.IsHighSurrogate(c)) { bytes += 4; at++; }
            else bytes += c < 128 ? 1 : c < 2048 ? 2 : 3;
        }
        var storage = 128L + 2L * length;
        signedStorage(storage);
        var retained = false;
        try
        {
            work(length);
            var result = new string(candidate[..length]);
            ownedStorage = storage;
            utf8Bytes = bytes;
            retained = true;
            return result;
        }
        finally { if (!retained) signedStorage(-storage); }
    }

    private static bool ReadScalar(string text, ref int at, out int scalar)
    {
        scalar = text[at++];
        if (char.IsHighSurrogate((char)scalar))
        {
            if (at == text.Length || !char.IsLowSurrogate(text[at])) return false;
            scalar = char.ConvertToUtf32((char)scalar, text[at++]);
        }
        else if (char.IsLowSurrogate((char)scalar)) return false;
        return true;
    }

    private static bool Excluded(int scalar) => scalar < 32 || scalar is >= 127 and <= 159
        || scalar is '/' or '\\' or ':' or '*' or '?' or '"' or '<' or '>' or '|';

    private static bool Reserved(ReadOnlySpan<char> text, Action<long> work)
    {
        // Only three- and four-character stems can match. No unbounded scan
        // of an extension or allocation/culture-dependent case conversion.
        var end = 0;
        while (end < text.Length && text[end] != '.' && end < 5) { work(1); end++; }
        if (end is not (3 or 4)) return false;
        var a = Upper(text[0]); var b = Upper(text[1]); var c = Upper(text[2]);
        if (end == 3) return a == 'C' && b == 'O' && c == 'N'
            || a == 'P' && b == 'R' && c == 'N'
            || a == 'A' && b == 'U' && c == 'X'
            || a == 'N' && b == 'U' && c == 'L';
        return text[3] is >= '1' and <= '9'
            && (a == 'C' && b == 'O' && c == 'M' || a == 'L' && b == 'P' && c == 'T');
    }

    private static char Upper(char value) => value is >= 'a' and <= 'z' ? (char)(value - 32) : value;
}
