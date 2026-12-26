namespace OpenNetPdf;

internal sealed class FormDataExportWriter
{
    private readonly FormDataExportBudget budget;
    private readonly byte[] bytes;
    private Stream? destination;
    private bool counting = true, asynchronous;
    private int used;
    internal long Length { get; private set; }
    private long written;
    internal FormDataExportWriter(FormDataExportBudget budget)
    { this.budget = budget; budget.Reserve(2048); bytes = new byte[1024]; }

    internal async ValueTask<long> Write(FormDataExportPlan plan, PdfFormDataFormat format, Stream output, bool asynchronous)
    {
        // The count and emit passes share immutable values and the exact same
        // grammar, including escaping. Reserve emission work before any write.
        await Document(plan, format).ConfigureAwait(false);
        var expected = Length;
        if (expected > budget.Options.MaxWork / 2) throw budget.Limit("MaxWork");
        budget.Work(expected * 2); budget.Check();
        counting = false; Length = 0; destination = output; this.asynchronous = asynchronous;
        try
        {
            await Document(plan, format).ConfigureAwait(false);
            await Flush().ConfigureAwait(false);
            if (asynchronous) await output.FlushAsync(budget.Token).ConfigureAwait(false); else output.Flush();
            budget.Check();
            if (Length != expected || written != expected) throw new InvalidOperationException("Form export byte count mismatch.");
            return written;
        }
        finally { destination = null; }
    }
    private async ValueTask Document(FormDataExportPlan plan, PdfFormDataFormat format)
    {
        if (counting)
        {
            budget.Node(8);
            budget.Depth(format == PdfFormDataFormat.Fdf ? 3 : 2);
            if (format == PdfFormDataFormat.Fdf)
            { if (budget.Options.MaxIndirectObjects < 1) throw budget.Limit("MaxIndirectObjects"); Token(8); }
            else Token("http://ns.adobe.com/xfdf/".Length);
        }
        if (format == PdfFormDataFormat.Fdf)
        {
            await Raw("%FDF-1.2\n1 0 obj\n<< ").ConfigureAwait(false);
            if (plan.HasRich) await Raw("/Version /1.5 ").ConfigureAwait(false);
            await Raw("/FDF << /Fields [\n").ConfigureAwait(false);
        }
        else await Raw("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<xfdf xmlns=\"http://ns.adobe.com/xfdf/\" xml:space=\"preserve\"><fields>").ConfigureAwait(false);
        var current = plan.First; int depth = 1;
        while (current is not null)
        {
            if (counting)
            {
                budget.Node(3); budget.Depth(depth);
                budget.Depth(format == PdfFormDataFormat.Xfdf ? depth + 3L : 2L * depth + 2);
            }
            if (format == PdfFormDataFormat.Fdf)
            { await Raw("<< /T ").ConfigureAwait(false); await Hex(current.Name).ConfigureAwait(false); }
            else
            { await Raw("<field name=\"").ConfigureAwait(false); await Xml(current.Name, true).ConfigureAwait(false); await Raw("\">").ConfigureAwait(false); }
            if (current.First is not null)
            {
                if (format == PdfFormDataFormat.Fdf) await Raw(" /Kids [\n").ConfigureAwait(false);
                current = current.First; depth++; continue;
            }
            var data = current.Data ?? throw new InvalidOperationException("Missing export leaf.");
            if (counting && format == PdfFormDataFormat.Fdf && (data.Values.Length > 1 || data.Options is not null)) budget.Depth(2L * depth + 3);
            if (format == PdfFormDataFormat.Fdf)
            {
                if (data.Values.Length != 0)
                {
                    await Raw(" /V ").ConfigureAwait(false);
                    if (data.Values.Length > 1) await Raw("[").ConfigureAwait(false);
                    foreach (var value in data.Values)
                    { if (data.NameValue) await Name(data.NameBytes!).ConfigureAwait(false); else await Hex(value).ConfigureAwait(false); await Raw(" ").ConfigureAwait(false); }
                    if (data.Values.Length > 1) await Raw("]").ConfigureAwait(false);
                }
                if (data.RichXml is { } rich) { await Raw(" /RV ").ConfigureAwait(false); await Hex(rich).ConfigureAwait(false); }
                if (data.Options is { } options)
                {
                    if (counting) budget.Node(options.Length + 1L);
                    await Raw(" /Opt [").ConfigureAwait(false);
                    foreach (var option in options) { await Hex(option).ConfigureAwait(false); await Raw(" ").ConfigureAwait(false); }
                    await Raw("]").ConfigureAwait(false);
                }
            }
            else
            {
                foreach (var value in data.Values)
                {
                    if (counting) budget.Node(3);
                    await Raw("<value>").ConfigureAwait(false); await Xml(value, false).ConfigureAwait(false); await Raw("</value>").ConfigureAwait(false);
                }
                if (data.RichTokens is { } rich)
                {
                    await Raw("<value-richtext>").ConfigureAwait(false);
                    foreach (var item in rich)
                    {
                        if (counting) { budget.Node(); budget.Depth(depth + 4 + item.Depth); }
                        if (item.Text is { } text) { await Xml(text, false).ConfigureAwait(false); continue; }
                        if (counting) Token(item.Name!.Length);
                        await Raw(item.End ? "</" : "<").ConfigureAwait(false); await Raw(item.Name!).ConfigureAwait(false);
                        if (!item.End) foreach (var attribute in item.Attributes)
                        {
                            if (counting) { budget.Node(); Token(attribute.Name.Length); }
                            await Raw(" ").ConfigureAwait(false); await Raw(attribute.Name).ConfigureAwait(false); await Raw("=\"").ConfigureAwait(false);
                            await Xml(attribute.Value, true).ConfigureAwait(false); await Raw("\"").ConfigureAwait(false);
                        }
                        await Raw(">").ConfigureAwait(false);
                    }
                    await Raw("</value-richtext>").ConfigureAwait(false);
                }
            }
            while (current is not null)
            {
                await Raw(format == PdfFormDataFormat.Fdf ? ">>\n" : "</field>").ConfigureAwait(false);
                if (current.Next is not null) { current = current.Next; break; }
                current = current.Parent; depth--;
                if (current is not null && format == PdfFormDataFormat.Fdf) await Raw("] ").ConfigureAwait(false);
            }
        }
        await Raw(format == PdfFormDataFormat.Fdf ? "] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n" : "</fields></xfdf>\n").ConfigureAwait(false);
    }
    private void Token(long length) { if (length > budget.Options.MaxTokenBytes) throw budget.Limit("MaxTokenBytes"); }
    private async ValueTask Hex(string value)
    {
        if (counting) Token(6L + 4L * value.Length);
        await Raw("<FEFF").ConfigureAwait(false);
        foreach (var ch in value)
        { await Digit(ch >> 12).ConfigureAwait(false); await Digit(ch >> 8).ConfigureAwait(false); await Digit(ch >> 4).ConfigureAwait(false); await Digit(ch).ConfigureAwait(false); }
        await Raw(">").ConfigureAwait(false);
    }
    private async ValueTask Name(byte[] value)
    {
        long start = Length; await Raw("/").ConfigureAwait(false);
        foreach (var original in value)
        {
            int encoded = original;
            if (encoded <= 32 || encoded >= 127 || encoded is '#' or '%' or '(' or ')' or '/' or '<' or '>' or '[' or ']' or '{' or '}')
            { await Raw("#").ConfigureAwait(false); await Digit(encoded >> 4).ConfigureAwait(false); await Digit(encoded).ConfigureAwait(false); }
            else await Byte((byte)encoded).ConfigureAwait(false);
        }
        if (counting) Token(Length - start);
    }
    private ValueTask Digit(int value) => Byte((byte)"0123456789ABCDEF"[value & 15]);
    private async ValueTask Xml(string value, bool attribute)
    {
        long start = Length;
        for (var i = 0; i < value.Length; i++)
        {
            int scalar = value[i];
            if (char.IsHighSurrogate(value[i]))
            { if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw budget.Unsupported(); scalar = char.ConvertToUtf32(value[i - 1], value[i]); }
            else if (char.IsLowSurrogate(value[i])) throw budget.Unsupported();
            if (scalar is not (9 or 10 or 13) && (scalar < 32 || scalar is 0xfffe or 0xffff || scalar > 0x10ffff)) throw budget.Unsupported();
            string? escape = scalar switch { '&' => "&amp;", '<' => "&lt;", '>' => "&gt;", '"' when attribute => "&quot;", 13 => "&#xD;", 10 when attribute => "&#xA;", 9 when attribute => "&#x9;", _ => null };
            if (escape is not null) { await Raw(escape).ConfigureAwait(false); continue; }
            if (scalar < 128) await Byte((byte)scalar).ConfigureAwait(false);
            else if (scalar < 2048)
            { await Byte((byte)(192 | scalar >> 6)).ConfigureAwait(false); await Byte((byte)(128 | scalar & 63)).ConfigureAwait(false); }
            else if (scalar < 65536)
            { await Byte((byte)(224 | scalar >> 12)).ConfigureAwait(false); await Byte((byte)(128 | scalar >> 6 & 63)).ConfigureAwait(false); await Byte((byte)(128 | scalar & 63)).ConfigureAwait(false); }
            else
            { await Byte((byte)(240 | scalar >> 18)).ConfigureAwait(false); await Byte((byte)(128 | scalar >> 12 & 63)).ConfigureAwait(false); await Byte((byte)(128 | scalar >> 6 & 63)).ConfigureAwait(false); await Byte((byte)(128 | scalar & 63)).ConfigureAwait(false); }
        }
        if (counting && attribute) Token(Length - start);
    }
    private async ValueTask Raw(string value)
    { foreach (var ch in value) await Byte((byte)ch).ConfigureAwait(false); }
    private async ValueTask Byte(byte value)
    {
        if (counting)
        { budget.Work(); if (Length >= budget.Options.MaxOutputBytes) throw budget.Limit("MaxOutputBytes"); Length++; return; }
        // Encoding and traversal were funded in preflight. Every bounded refill
        // still checkpoints cancellation and both owner/local deadlines.
        budget.Check(); bytes[used++] = value; Length++;
        if (used == bytes.Length) await Flush().ConfigureAwait(false);
    }
    private async ValueTask Flush()
    {
        if (used == 0) return; budget.Check();
        if (asynchronous) await destination!.WriteAsync(bytes.AsMemory(0, used), budget.Token).ConfigureAwait(false);
        else destination!.Write(bytes.AsSpan(0, used));
        written += used; used = 0; budget.Check();
    }
}
