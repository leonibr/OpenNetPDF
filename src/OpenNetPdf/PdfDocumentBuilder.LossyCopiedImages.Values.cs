namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Read only the already-admitted typed graph; no lexical PDF interpretation.
    private sealed class LossyCopiedValues(PdfDocumentBuilder owner, OptimizationPlan plan)
    {
        internal CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            for (int depth = 0; value.Kind == CopiedPdfKind.Reference; depth++)
            {
                plan.Edge(); if (depth == plan.Limits.Depth) throw plan.Limit("MaxOptimizationDepth");
                var target = value.Target ?? throw Malformed();
                value = owner.OptimizationValue(target.FormOutputValue ?? target.Value);
            }
            return value;
        }
        internal CopiedPdfValue? Field(CopiedPdfValue value, string name)
        {
            value = Resolve(value); if (value.Kind != CopiedPdfKind.Dictionary) throw Malformed();
            foreach (var entry in value.Entries) { plan.Edge(); if (CopiedKey(entry.Name, name, plan.Work)) return Resolve(entry.Value); }
            return null;
        }
        internal long Integer(CopiedPdfValue value, string name)
        {
            var field = Field(value, name);
            if (field?.Kind != CopiedPdfKind.Number || field.Integer is not { } number) throw Malformed();
            return number;
        }
        internal bool Named(CopiedPdfValue? value, string name)
            => value is not null && Resolve(value) is { Kind: CopiedPdfKind.Name } resolved && CopiedKey(resolved.Bytes, name, plan.Work);
        internal bool Present(CopiedPdfValue value, string name) => Field(value, name) is { Kind: not CopiedPdfKind.Null };
        internal CopiedPdfValue Name(string name)
        {
            plan.Reserve(checked(128L + name.Length)); plan.Work(name.Length);
            var bytes = new byte[name.Length]; for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)name[i];
            return new(CopiedPdfKind.Name, bytes: bytes);
        }
        internal CopiedPdfValue Header(CopiedPdfValue original, long length, CopiedPdfValue? filter,
            CopiedPdfValue? parameters, int? width = null, int? height = null, bool lengthOnly = false)
        {
            original = Resolve(original); if (original.Kind != CopiedPdfKind.Dictionary) throw Malformed();
            plan.Reserve(checked(2048L + 64L * (original.Entries.Length + 5))); plan.Work(original.Entries.Length + 5L);
            var entries = new List<CopiedPdfEntry>(original.Entries.Length + 5);
            foreach (var entry in original.Entries)
            {
                plan.Edge();
                if (CopiedKey(entry.Name, "Length", plan.Work)) continue;
                if (!lengthOnly && (CopiedKey(entry.Name, "Filter", plan.Work) || CopiedKey(entry.Name, "DecodeParms", plan.Work)
                    || width is not null && CopiedKey(entry.Name, "Width", plan.Work) || height is not null && CopiedKey(entry.Name, "Height", plan.Work))) continue;
                entries.Add(entry);
            }
            entries.Add(new("Length"u8.ToArray(), new(CopiedPdfKind.Number, integer: length, real: length)));
            if (!lengthOnly)
            {
                if (filter is not null) entries.Add(new("Filter"u8.ToArray(), filter));
                if (parameters is not null) entries.Add(new("DecodeParms"u8.ToArray(), parameters));
                if (width is { } w) entries.Add(new("Width"u8.ToArray(), new(CopiedPdfKind.Number, integer: w, real: w)));
                if (height is { } h) entries.Add(new("Height"u8.ToArray(), new(CopiedPdfKind.Number, integer: h, real: h)));
            }
            return new(CopiedPdfKind.Dictionary, entries: entries.ToArray());
        }
        internal PdfException Malformed() => new("MalformedInput", plan.Operation, featureId: "PDF-015");
    }

    private readonly record struct LossyCopiedCodec(CopiedPdfValue? Filter, CopiedPdfValue? Parameters, bool Jpeg, int? ColorTransform);

    private LossyCopiedCodec? ReadLossyCopiedCodec(OptimizationPlan plan, LossyCopiedValues values, CopiedPdfValue body)
    {
        var filters = values.Field(body, "Filter"); var parameters = values.Field(body, "DecodeParms");
        if (filters?.Kind == CopiedPdfKind.Null) filters = null;
        if (parameters?.Kind == CopiedPdfKind.Null) parameters = null;
        int count = filters is null ? 0 : filters.Kind == CopiedPdfKind.Array ? filters.Items.Length : 1;
        if (count > plan.Limits.Depth) throw plan.Limit("MaxOptimizationDepth");
        if (filters?.Kind == CopiedPdfKind.Array && parameters is not null
            && (parameters.Kind != CopiedPdfKind.Array || parameters.Items.Length != count)) throw values.Malformed();
        bool jpeg = false; int prefix = count; int? transform = null;
        for (int i = 0; i < count; i++)
        {
            plan.Edge(); var name = values.Resolve(filters!.Kind == CopiedPdfKind.Array ? filters.Items[i] : filters);
            if (name.Kind != CopiedPdfKind.Name) throw values.Malformed();
            if (values.Named(name, "FlateDecode") || values.Named(name, "LZWDecode") || values.Named(name, "ASCIIHexDecode")
                || values.Named(name, "ASCII85Decode") || values.Named(name, "RunLengthDecode"))
            {
                var wrapperSlot = parameters is null ? null : values.Resolve(filters!.Kind == CopiedPdfKind.Array ? parameters.Items[i] : parameters);
                if (wrapperSlot is not null && wrapperSlot.Kind != CopiedPdfKind.Null)
                {
                    if (wrapperSlot.Kind != CopiedPdfKind.Dictionary) throw values.Malformed();
                    foreach (var entry in wrapperSlot.Entries) { plan.Edge(); _ = values.Resolve(entry.Value); }
                }
                continue;
            }
            if (i != count - 1 || !values.Named(name, "DCTDecode")) return null;
            jpeg = true; prefix = i;
            var slot = parameters is null ? null : filters!.Kind == CopiedPdfKind.Array ? values.Resolve(parameters.Items[i]) : values.Resolve(parameters);
            if (slot is not null && slot.Kind != CopiedPdfKind.Null)
            {
                if (slot.Kind != CopiedPdfKind.Dictionary) throw values.Malformed();
                foreach (var entry in slot.Entries)
                {
                    plan.Edge(); if (!CopiedKey(entry.Name, "ColorTransform", plan.Work)) return null;
                    var value = values.Resolve(entry.Value);
                    if (value.Kind == CopiedPdfKind.Null) continue;
                    if (value.Kind != CopiedPdfKind.Number || value.Integer is not (0 or 1)) throw values.Malformed();
                    transform = checked((int)value.Integer.Value);
                }
            }
        }
        if (!jpeg) return new(filters, parameters, false, null);
        if (prefix == 0) return new(null, null, true, transform);
        plan.Reserve(checked(256L + 32L * prefix)); plan.Work(prefix);
        var selected = new CopiedPdfValue[prefix]; var slots = parameters is null ? null : new CopiedPdfValue[prefix];
        for (int i = 0; i < prefix; i++)
        {
            plan.Edge(); selected[i] = filters!.Items[i]; if (slots is not null) slots[i] = parameters!.Items[i];
        }
        return new(new(CopiedPdfKind.Array, items: selected), slots is null ? null : new(CopiedPdfKind.Array, items: slots), true, transform);
    }
}
