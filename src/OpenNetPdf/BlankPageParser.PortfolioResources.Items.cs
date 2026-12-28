namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class SourcePortfolioCounter(SourceAttachmentContext context)
    {
        private long count;
        internal void Visit()
        {
            context.Owner.budget.Work(1, context.Origin);
            if (++count > context.Limits.MaxPortfolioValues) throw context.Owner.budget.Limit("MaxPortfolioValues", context.Origin);
        }
    }

    private async ValueTask<PdfPortfolioItemValue[]?> ReadPortfolioItem(SourceAttachmentContext context,
        Dictionary filespec, PdfPortfolioField[] fields, bool hasCollection, SourcePortfolioCounter counter)
    {
        if (await AttachmentOptional(context, filespec, "CI").ConfigureAwait(false) is not { } raw) return null;
        RequireEdition(7, context.Origin);
        if (raw is not Dictionary dictionary) throw AttachmentMalformed(context.Origin);
        await PortfolioType(context, dictionary, "CollectionItem").ConfigureAwait(false);
        context.Reserve(128);
        var values = new List<PdfPortfolioItemValue>();
        try
        {
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, context.Origin);
                if (Matches(pair.Key, "Type")) continue;
                var value = await context.Resolve(pair.Value).ConfigureAwait(false);
                if (value is Null) continue;
                counter.Visit();
                string key = PortfolioKey(context, pair.Key, false);
                int fieldIndex = PortfolioFieldIndex(context, fields, key);
                string? prefix = null;
                Value? data = value;
                if (value is Dictionary subitem)
                {
                    await PortfolioType(context, subitem, "CollectionSubitem").ConfigureAwait(false);
                    data = await AttachmentOptional(context, subitem, "D").ConfigureAwait(false);
                    if (await AttachmentOptional(context, subitem, "P").ConfigureAwait(false) is { } rawPrefix)
                    {
                        counter.Visit();
                        if (rawPrefix is not Text) throw AttachmentMalformed(context.Origin);
                        prefix = AttachmentText(context, rawPrefix, hasCollection, malformedEncoding: true);
                    }
                    await PortfolioPrivateFields(context, subitem, "Type", "D", "P").ConfigureAwait(false);
                }
                else if (value is not (Text or Number)) throw AttachmentMalformed(context.Origin);
                if (data is not null) counter.Visit();
                PdfPortfolioValue? leaf = null;
                if (fieldIndex < 0)
                {
                    if (data is not null and not (Text or Number)) throw AttachmentMalformed(context.Origin);
                    if (data is Text unknownText) _ = AttachmentText(context, unknownText, false, malformedEncoding: true);
                    if (data is Number unknownNumber) _ = PortfolioDecimal(context, unknownNumber);
                    throw AttachmentUnsupported(context.Origin);
                }
                var field = fields[fieldIndex];
                if (data is not null)
                {
                    if (field.Kind is PdfPortfolioFieldKind.Number or PdfPortfolioFieldKind.Size)
                    {
                        if (data is not Number number) throw AttachmentMalformed(context.Origin);
                        decimal numberValue = PortfolioDecimal(context, number);
                        context.Reserve(96, true); leaf = new PdfPortfolioNumberValue(numberValue);
                    }
                    else
                    {
                        if (data is not Text) throw AttachmentMalformed(context.Origin);
                        string text = AttachmentText(context, data, true, malformedEncoding: true);
                        context.Reserve(96, true);
                        if (field.Kind is PdfPortfolioFieldKind.Date or PdfPortfolioFieldKind.ModificationDate or PdfPortfolioFieldKind.CreationDate)
                        {
                            if (!AttachmentMetadataData.ValidDate(text, steps => budget.Work(steps, context.Origin))) throw AttachmentMalformed(context.Origin);
                            leaf = new PdfPortfolioDateValue(text);
                        }
                        else leaf = new PdfPortfolioTextValue(text);
                    }
                }
                if ((int)field.Kind >= (int)PdfPortfolioFieldKind.FileName) throw AttachmentUnsupported(context.Origin);
                context.Reserve(128, true);
                context.Add(values, new PdfPortfolioItemValue(field.Key, leaf, prefix), context.Limits.MaxPortfolioValues, "MaxPortfolioValues");
            }
            if (!hasCollection && values.Count != 0) throw AttachmentUnsupported(context.Origin);
            context.Reserve(128L + 8L * values.Count, true);
            var result = new PdfPortfolioItemValue[values.Count];
            for (int i = 0; i < result.Length; i++) { budget.Work(1, context.Origin); result[i] = values[i]; }
            return result;
        }
        finally { values.Clear(); }
    }

    private decimal PortfolioDecimal(SourceAttachmentContext context, Number number)
    {
        // Build the exact base-ten coefficient after trimming insignificant zeros.
        // decimal.TryParse is deliberately avoided: it may round a valid token.
        string token = number.SourceToken ?? (number.Integer is { } integer
            ? integer.ToString(System.Globalization.CultureInfo.InvariantCulture) : throw AttachmentUnsupported(context.Origin));
        int start = token.Length > 0 && token[0] is '+' or '-' ? 1 : 0;
        bool negative = token.Length > 0 && token[0] == '-';
        int point = -1;
        for (int i = start; i < token.Length; i++)
        {
            budget.Work(1, context.Origin);
            if (token[i] == '.' && point < 0) { point = i; continue; }
            if (token[i] is < '0' or > '9') throw AttachmentMalformed(context.Origin);
        }
        int end = token.Length;
        int scale = point < 0 ? 0 : token.Length - point - 1;
        while (scale > 0 && token[end - 1] == '0') { budget.Work(1, context.Origin); end--; scale--; }
        decimal coefficient = 0;
        try
        {
            for (int i = start; i < end; i++)
            {
                budget.Work(1, context.Origin);
                if (token[i] != '.') coefficient = checked(coefficient * 10 + token[i] - '0');
            }
        }
        catch (OverflowException) { throw AttachmentUnsupported(context.Origin); }
        if (coefficient == 0) return 0;
        if (scale > 28) throw AttachmentUnsupported(context.Origin);
        // Dividing by powers of ten one step at a time could round. Construct
        // decimal directly from the exact 96-bit integer and selected scale.
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(coefficient, bits);
        return new decimal(bits[0], bits[1], bits[2], negative, (byte)scale);
    }
}
