namespace OpenNetPdf;

internal sealed partial class FdfFormDataReader
{
    private enum TextEncoding { PdfDoc, Utf8, Utf16Big, Utf16Little }
    private readonly record struct FieldFrame(Value Dictionary, string Prefix, long Depth);

    private async ValueTask<FormDataTransport> ReadTransport()
    {
        Value catalog = Resolve(await ReadFile().ConfigureAwait(false));
        Keys(catalog, "FDF", "Version");
        Value? version = Entry(catalog, "Version");
        if (version is not null)
        {
            version = Resolve(version); Require(version, Kind.Name);
            if (version.Bytes.Length != 3 || version.Bytes[0] != '1' || version.Bytes[1] != '.' || version.Bytes[2] is < (byte)'2' or > (byte)'7') throw budget.Unsupported(version.Offset);
        }
        Value fdf = Resolve(Entry(catalog, "FDF") ?? throw budget.Malformed(catalog.Offset));
        Keys(fdf, "Fields", "Encoding");
        TextEncoding encoding = TextEncoding.PdfDoc;
        Value? selected = Entry(fdf, "Encoding");
        if (selected is not null)
        {
            selected = Resolve(selected); Require(selected, Kind.Name);
            encoding = Ascii(selected.Bytes, "PDFDocEncoding") ? TextEncoding.PdfDoc
                : Ascii(selected.Bytes, "utf_8") ? TextEncoding.Utf8
                : Ascii(selected.Bytes, "utf_16") ? TextEncoding.Utf16Big : throw budget.Unsupported(selected.Offset);
        }
        budget.Reserve(192);
        var records = new List<FormDataRecord>(); var stack = new List<FieldFrame>(); var seen = new List<Value>();
        Value? fields = Entry(fdf, "Fields");
        if (fields is not null)
        {
            fields = Resolve(fields);
            if (fields.Kind != Kind.Null)
            {
                Require(fields, Kind.Array);
                for (int i = fields.Items!.Count - 1; i >= 0; i--) { budget.Field(); budget.Depth(1); budget.Add(stack, new(fields.Items[i], "", 1)); }
            }
        }
        while (stack.Count != 0)
        {
            var frame = stack[^1]; stack.RemoveAt(stack.Count - 1);
            budget.Depth(frame.Depth);
            Value field = Resolve(frame.Dictionary); Keys(field, "T", "Kids", "V", "RV", "Opt");
            foreach (var prior in seen) { budget.Work(); if (ReferenceEquals(prior, field)) throw budget.Malformed(field.Offset); }
            budget.Add(seen, field);
            Value? partial = Entry(field, "T");
            if (partial is null) throw budget.Malformed(field.Offset);
            partial = Resolve(partial); Require(partial, Kind.Text);
            string segment = Decode(partial, encoding);
            if (segment.Length == 0) throw budget.Malformed(partial.Offset);
            foreach (char c in segment) { budget.Work(); if (c == '.') throw budget.Malformed(partial.Offset); }
            string fullName = segment;
            if (frame.Prefix.Length != 0)
            {
                long length = (long)frame.Prefix.Length + 1 + segment.Length;
                if (length > (System.Array.MaxLength - 32) / 2) throw budget.Limit("MaxAccountedStorageBytes");
                budget.Reserve(32 + length * 2); budget.Work(length);
                fullName = string.Concat(frame.Prefix, ".", segment);
                budget.Text(Utf8Length(fullName));
            }
            // Prefix dictionaries are counted too; duplicate branches may not
            // merge into another logical update or conceal a conflicting leaf.
            foreach (var prior in names) if (budget.Equal(prior, fullName)) throw budget.Malformed(field.Offset);
            budget.Add(names, fullName);
            Value? kids = Entry(field, "Kids"), value = Entry(field, "V"), rich = Entry(field, "RV"), options = Entry(field, "Opt");
            if (kids is not null)
            {
                kids = Resolve(kids); Require(kids, Kind.Array);
                if (kids.Items!.Count != 0)
                {
                    if (value is not null || rich is not null || options is not null) throw budget.Malformed(field.Offset);
                    for (int i = kids.Items.Count - 1; i >= 0; i--) { budget.Field(); budget.Depth(frame.Depth + 1); budget.Add(stack, new(kids.Items[i], fullName, frame.Depth + 1)); }
                    continue;
                }
            }
            FormDataValueKind kind = FormDataValueKind.Missing;
            string[] values = [];
            if (value is not null)
            {
                value = Resolve(value);
                if (value.Kind == Kind.Null) { budget.Value(); kind = FormDataValueKind.Null; }
                else if (value.Kind is Kind.Text or Kind.Name)
                {
                    budget.Value(); kind = value.Kind == Kind.Text ? FormDataValueKind.Text : FormDataValueKind.Name;
                    values = budget.Array<string>(1); values[0] = Decode(value, value.Kind == Kind.Name ? TextEncoding.PdfDoc : encoding);
                }
                else if (value.Kind == Kind.Array)
                { kind = FormDataValueKind.TextArray; budget.Value(); values = TextArray(value, encoding, false); }
                else throw budget.Malformed(value.Offset);
            }
            string? richXml = null;
            if (rich is not null) { rich = Resolve(rich); Require(rich, Kind.Text); budget.Value(); richXml = Decode(rich, TextEncoding.PdfDoc); }
            string[]? choiceOptions = null;
            if (options is not null) { options = Resolve(options); Require(options, Kind.Array); choiceOptions = TextArray(options, encoding, true); }
            budget.Reserve(96); budget.Add(records, new FormDataRecord(fullName, kind, values, richXml, choiceOptions));
        }
        budget.Check(); budget.Reserve(64);
        return new FormDataTransport(budget.Finish(records), input.BytesRead);
    }
    private readonly List<string> names;

    private string[] TextArray(Value array, TextEncoding encoding, bool options)
    {
        string[] result = budget.Array<string>(array.Items!.Count);
        for (int i = 0; i < result.Length; i++)
        {
            budget.Value(); Value item = Resolve(array.Items[i]);
            if (options && item.Kind == Kind.Array) throw budget.Unsupported(item.Offset);
            Require(item, Kind.Text); result[i] = Decode(item, encoding);
        }
        return result;
    }

    private string Decode(Value value, TextEncoding encoding)
    {
        byte[] bytes = value.Bytes; int start = 0;
        // Table 243: U+FEFF-prefixed Unicode overrides /Encoding. Names are
        // independently PDFDocEncoding and do not participate in BOM selection.
        if (value.Kind != Kind.Name)
        {
            if (bytes.Length >= 2 && bytes[0] == 254 && bytes[1] == 255) { encoding = TextEncoding.Utf16Big; start = 2; }
            else if (encoding == TextEncoding.Utf16Big && bytes.Length >= 2 && bytes[0] == 255 && bytes[1] == 254) { encoding = TextEncoding.Utf16Little; start = 2; }
            else if (encoding == TextEncoding.Utf8 && bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191) start = 3;
        }
        int chars = 0; long utf8 = 0;
        for (int i = start; i < bytes.Length;)
        {
            int scalar = Scalar(bytes, ref i, encoding, value.Offset);
            if (value.Kind == Kind.Name && (scalar < 32 || scalar is >= 127 and <= 159)) throw budget.Unsupported(value.Offset);
            int length = scalar > 65535 ? 2 : 1;
            if (chars > int.MaxValue - length) throw budget.Limit("MaxAccountedStorageBytes");
            chars += length; utf8 += scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4;
        }
        if (chars > (System.Array.MaxLength - 32) / 2) throw budget.Limit("MaxAccountedStorageBytes");
        budget.Text(utf8); budget.Reserve(32L + 2L * chars); budget.Check();
        return string.Create(chars, (Reader: this, Bytes: bytes, Encoding: encoding, Start: start, Offset: value.Offset), static (destination, state) =>
        {
            int written = 0;
            for (int i = state.Start; i < state.Bytes.Length;)
            {
                int scalar = state.Reader.Scalar(state.Bytes, ref i, state.Encoding, state.Offset);
                if (scalar <= 65535) destination[written++] = (char)scalar;
                else { scalar -= 65536; destination[written++] = (char)(0xd800 + (scalar >> 10)); destination[written++] = (char)(0xdc00 + (scalar & 1023)); }
            }
        });
    }
    private int Scalar(byte[] bytes, ref int cursor, TextEncoding encoding, long offset)
    {
        budget.Work();
        int first = bytes[cursor++];
        if (encoding == TextEncoding.PdfDoc)
        { if (!PdfDocEncodingData.TryDecode((byte)first, out char decoded)) throw budget.Malformed(offset); return decoded; }
        if (encoding is TextEncoding.Utf16Big or TextEncoding.Utf16Little)
        {
            if (cursor >= bytes.Length) throw budget.Malformed(offset);
            int second = bytes[cursor++]; int code = encoding == TextEncoding.Utf16Big ? first * 256 + second : second * 256 + first;
            if (code is >= 0xdc00 and <= 0xdfff) throw budget.Malformed(offset);
            if (code is < 0xd800 or > 0xdbff) return code;
            if (bytes.Length - cursor < 2) throw budget.Malformed(offset);
            first = bytes[cursor++]; second = bytes[cursor++]; int low = encoding == TextEncoding.Utf16Big ? first * 256 + second : second * 256 + first;
            if (low is < 0xdc00 or > 0xdfff) throw budget.Malformed(offset);
            return 65536 + ((code - 0xd800) << 10) + low - 0xdc00;
        }
        if (first < 128) return first;
        int count, scalar, minimum;
        if (first is >= 0xc2 and <= 0xdf) { count = 1; scalar = first & 31; minimum = 128; }
        else if (first is >= 0xe0 and <= 0xef) { count = 2; scalar = first & 15; minimum = 2048; }
        else if (first is >= 0xf0 and <= 0xf4) { count = 3; scalar = first & 7; minimum = 65536; }
        else throw budget.Malformed(offset);
        if (bytes.Length - cursor < count) throw budget.Malformed(offset);
        for (int i = 0; i < count; i++) { int next = bytes[cursor++]; if ((next & 0xc0) != 0x80) throw budget.Malformed(offset); scalar = (scalar << 6) | (next & 63); }
        if (scalar < minimum || scalar > 0x10ffff || scalar is >= 0xd800 and <= 0xdfff) throw budget.Malformed(offset);
        return scalar;
    }
    private long Utf8Length(string text)
    {
        long result = 0;
        for (int i = 0; i < text.Length; i++) { budget.Work(); int c = text[i]; if (char.IsHighSurrogate(text[i])) { i++; result += 4; } else result += c < 128 ? 1 : c < 2048 ? 2 : 3; }
        return result;
    }
}
