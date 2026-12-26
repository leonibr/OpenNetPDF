namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private string SourceNavigationText(SourceNavigationContext context, Value value, bool nameKey = false)
    {
        byte[] bytes = value switch
        {
            Text text => text.Bytes,
            Name name when nameKey => name.Bytes,
            _ => throw NavigationMalformed(context.Origin)
        };
        bool unicode = value is Text && bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff;
        // UTF-8's BOM is not a special marker in PDF 1.x: those bytes retain
        // their PDFDocEncoding meaning. PDF 2.0 text remains a separate profile.
        if (VersionInfo?.EffectiveVersion == new PdfVersion(2, 0) && value is Text
            && bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
            throw NavigationUnsupported(context.Origin);
        int units = 0; long utf8 = 0;
        for (int cursor = unicode ? 2 : 0; cursor < bytes.Length;)
        {
            int scalar = SourceNavigationScalar(context, bytes, ref cursor, unicode);
            if (nameKey && (scalar < 32 || scalar == 127 || scalar is >= 0x80 and <= 0x9f))
                throw NavigationUnsupported(context.Origin);
            units = checked(units + (scalar > 0xffff ? 2 : 1));
            utf8 += scalar < 0x80 ? 1 : scalar < 0x800 ? 2 : scalar < 0x10000 ? 3 : 4;
            if (utf8 > context.Limits.MaxNavigationTextBytes - context.TextBytes)
                throw budget.Limit("MaxNavigationTextBytes", context.Origin);
        }
        context.Reserve(checked(128L + 2L * units), true);
        var result = string.Create(units, (Owner: this, Context: context, Bytes: bytes, Unicode: unicode),
            static (output, state) =>
            {
                int at = 0;
                for (int cursor = state.Unicode ? 2 : 0; cursor < state.Bytes.Length;)
                {
                    int scalar = state.Owner.SourceNavigationScalar(state.Context, state.Bytes, ref cursor, state.Unicode);
                    if (scalar <= 0xffff) output[at++] = (char)scalar;
                    else { scalar -= 0x10000; output[at++] = (char)(0xd800 + (scalar >> 10)); output[at++] = (char)(0xdc00 + (scalar & 1023)); }
                }
            });
        context.TextBytes += utf8;
        return result;
    }

    private int SourceNavigationScalar(SourceNavigationContext context, byte[] bytes, ref int cursor, bool unicode)
    {
        budget.Work(1, context.Origin);
        if (!unicode)
        {
            if (!PdfDocEncodingData.TryDecode(bytes[cursor++], out char character)) throw NavigationUnsupported(context.Origin);
            return character;
        }
        if (cursor > bytes.Length - 2) throw NavigationMalformed(context.Origin);
        int first = bytes[cursor] * 256 + bytes[cursor + 1]; cursor += 2;
        if (first is >= 0xdc00 and <= 0xdfff) throw NavigationMalformed(context.Origin);
        if (first is < 0xd800 or > 0xdbff) return first;
        budget.Work(1, context.Origin);
        if (cursor > bytes.Length - 2) throw NavigationMalformed(context.Origin);
        int second = bytes[cursor] * 256 + bytes[cursor + 1]; cursor += 2;
        if (second is < 0xdc00 or > 0xdfff) throw NavigationMalformed(context.Origin);
        return 0x10000 + ((first - 0xd800) << 10) + second - 0xdc00;
    }
}
