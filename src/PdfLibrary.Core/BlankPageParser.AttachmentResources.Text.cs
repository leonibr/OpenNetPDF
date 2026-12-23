namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private string AttachmentText(SourceAttachmentContext context, Value value, bool snapshot,
        bool displayableKey = false, bool byteString = false, bool malformedEncoding = false)
    {
        byte[] bytes = value switch { Text text => text.Bytes, Name name => name.Bytes, _ => throw AttachmentMalformed(context.Origin) };
        bool unicode = !byteString && value is Text && bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff;
        if (VersionInfo?.EffectiveVersion == new PdfVersion(2, 0)) throw AttachmentUnsupported(context.Origin);
        int units = 0; long utf8Bytes = 0;
        for (int at = unicode ? 2 : 0; at < bytes.Length;)
        {
            int scalar = AttachmentScalar(context, bytes, ref at, unicode, malformedEncoding);
            if (displayableKey && (scalar < 32 || scalar == 127 || scalar is >= 0x80 and <= 0x9f))
                throw AttachmentUnsupported(context.Origin);
            units = checked(units + (scalar > 0xffff ? 2 : 1));
            utf8Bytes += scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4;
            if (utf8Bytes > context.Limits.MaxAttachmentTextBytes - context.TextBytes)
                throw budget.Limit("MaxAttachmentTextBytes", context.Origin);
        }
        context.Text(utf8Bytes); context.Reserve(checked(128L + 2L * units), snapshot);
        return string.Create(units, (Owner: this, Context: context, Bytes: bytes, Unicode: unicode, MalformedEncoding: malformedEncoding),
            static (output, state) =>
            {
                int write = 0;
                for (int at = state.Unicode ? 2 : 0; at < state.Bytes.Length;)
                {
                    int scalar = state.Owner.AttachmentScalar(state.Context, state.Bytes, ref at, state.Unicode, state.MalformedEncoding);
                    if (scalar <= 65535) output[write++] = (char)scalar;
                    else { scalar -= 65536; output[write++] = (char)(0xd800 + (scalar >> 10)); output[write++] = (char)(0xdc00 + (scalar & 1023)); }
                }
            });
    }
    private int AttachmentScalar(SourceAttachmentContext context, byte[] bytes, ref int at, bool unicode, bool malformedEncoding)
    {
        budget.Work(1, context.Origin);
        if (!unicode)
        {
            if (!PdfDocEncodingData.TryDecode(bytes[at++], out char character))
                throw malformedEncoding ? AttachmentMalformed(context.Origin) : AttachmentUnsupported(context.Origin);
            return character;
        }
        if (at > bytes.Length - 2) throw AttachmentMalformed(context.Origin);
        int first = (bytes[at] << 8) | bytes[at + 1]; at += 2;
        if (first is >= 0xdc00 and <= 0xdfff) throw AttachmentMalformed(context.Origin);
        if (first is < 0xd800 or > 0xdbff) return first;
        budget.Work(1, context.Origin);
        if (at > bytes.Length - 2) throw AttachmentMalformed(context.Origin);
        int second = (bytes[at] << 8) | bytes[at + 1]; at += 2;
        if (second is < 0xdc00 or > 0xdfff) throw AttachmentMalformed(context.Origin);
        return 65536 + ((first - 0xd800) << 10) + second - 0xdc00;
    }
}
