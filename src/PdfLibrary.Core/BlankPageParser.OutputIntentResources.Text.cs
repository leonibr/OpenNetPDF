namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<string?> ReadSourceOutputText(Dictionary dictionary, string key,
        SourceOutputIntentList list, long origin, bool asynchronous, bool required = false)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        if (!TryGet(dictionary, key, out var raw))
        { if (required) throw MalformedColor(origin); return null; }
        var value = asynchronous ? await PatternResolveAsync(raw).ConfigureAwait(false) : PatternResolve(raw);
        if (value is Null && !required) return null;
        if (value is not Text text) throw MalformedColor(origin);
        var bytes = text.Bytes;
        long maximum = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxOutputIntentTextBytes;
        if (bytes.LongLength > maximum - list.EncodedTextBytes) throw budget.Limit("MaxOutputIntentTextBytes", origin);
        list.EncodedTextBytes += bytes.LongLength;
        bool utf16 = bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff;
        bool utf8 = VersionInfo?.EffectiveVersion == new PdfVersion(2, 0)
            && bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf;
        int start = utf16 ? 2 : utf8 ? 3 : 0, units = 0;
        for (int cursor = start; cursor < bytes.Length;)
        {
            int scalar = SourceOutputTextScalar(bytes, ref cursor, utf16, utf8, origin);
            units = checked(units + (scalar > 0xffff ? 2 : 1));
        }
        long decoded = 2L * units;
        if (decoded > maximum - list.DecodedTextBytes) throw budget.Limit("MaxOutputIntentTextBytes", origin);
        list.Reserve(checked(128L + decoded), origin);
        var result = string.Create(units, (Owner: this, Bytes: bytes, Start: start, Utf16: utf16, Utf8: utf8, Origin: origin),
            static (destination, state) =>
            {
                int at = 0;
                for (int cursor = state.Start; cursor < state.Bytes.Length;)
                {
                    int scalar = state.Owner.SourceOutputTextScalar(state.Bytes, ref cursor, state.Utf16, state.Utf8, state.Origin);
                    if (scalar <= 0xffff) destination[at++] = (char)scalar;
                    else
                    {
                        scalar -= 0x10000; destination[at++] = (char)(0xd800 + (scalar >> 10));
                        destination[at++] = (char)(0xdc00 + (scalar & 1023));
                    }
                }
            });
        list.DecodedTextBytes += decoded;
        return result;
    }

    private int SourceOutputTextScalar(byte[] bytes, ref int cursor, bool utf16, bool utf8, long origin)
    {
        budget.Work(1, origin);
        if (!utf16 && !utf8)
        {
            if (!PdfDocEncodingData.TryDecode(bytes[cursor++], out var character)) throw UnsupportedColor(origin);
            return character;
        }
        if (utf16)
        {
            if (cursor > bytes.Length - 2) throw MalformedColor(origin);
            int first = (bytes[cursor] << 8) | bytes[cursor + 1]; cursor += 2;
            if (first is >= 0xdc00 and <= 0xdfff) throw MalformedColor(origin);
            if (first is < 0xd800 or > 0xdbff) return first;
            budget.Work(1, origin);
            if (cursor > bytes.Length - 2) throw MalformedColor(origin);
            int second = (bytes[cursor] << 8) | bytes[cursor + 1]; cursor += 2;
            if (second is < 0xdc00 or > 0xdfff) throw MalformedColor(origin);
            return 0x10000 + ((first - 0xd800) << 10) + second - 0xdc00;
        }
        int leading = bytes[cursor++];
        if (leading < 0x80) return leading;
        int scalar, following, minimum;
        if (leading is >= 0xc2 and <= 0xdf) { scalar = leading & 31; following = 1; minimum = 0x80; }
        else if (leading is >= 0xe0 and <= 0xef) { scalar = leading & 15; following = 2; minimum = 0x800; }
        else if (leading is >= 0xf0 and <= 0xf4) { scalar = leading & 7; following = 3; minimum = 0x10000; }
        else throw MalformedColor(origin);
        for (int i = 0; i < following; i++)
        {
            budget.Work(1, origin);
            if (cursor >= bytes.Length || (bytes[cursor] & 0xc0) != 0x80) throw MalformedColor(origin);
            scalar = (scalar << 6) | (bytes[cursor++] & 63);
        }
        if (scalar < minimum || scalar > 0x10ffff || scalar is >= 0xd800 and <= 0xdfff) throw MalformedColor(origin);
        return scalar;
    }
}
