namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfPortfolioField[]> ReadPortfolioFields(SourceAttachmentContext context, Dictionary collection)
    {
        if (await AttachmentOptional(context, collection, "Schema").ConfigureAwait(false) is not { } raw) return [];
        if (raw is not Dictionary schema) throw AttachmentMalformed(context.Origin);
        await PortfolioType(context, schema, "CollectionSchema").ConfigureAwait(false);
        context.Reserve(128);
        var fields = new List<PdfPortfolioField>();
        try
        {
            foreach (var pair in schema.Items)
            {
                budget.Work(1, context.Origin);
                if (Matches(pair.Key, "Type")) continue;
                var resolved = await context.Resolve(pair.Value).ConfigureAwait(false);
                if (resolved is Null) continue;
                if (fields.Count >= context.Limits.MaxPortfolioFields) throw budget.Limit("MaxPortfolioFields", context.Origin);
                string key = PortfolioKey(context, pair.Key, true);
                if (resolved is not Dictionary field) throw AttachmentMalformed(context.Origin);
                await PortfolioType(context, field, "CollectionField").ConfigureAwait(false);
                if (await AttachmentOptional(context, field, "Subtype").ConfigureAwait(false) is not Name subtype) throw AttachmentMalformed(context.Origin);
                var kind = Matches(subtype.Bytes, "S") ? PdfPortfolioFieldKind.Text
                    : Matches(subtype.Bytes, "D") ? PdfPortfolioFieldKind.Date
                    : Matches(subtype.Bytes, "N") ? PdfPortfolioFieldKind.Number
                    : Matches(subtype.Bytes, "F") ? PdfPortfolioFieldKind.FileName
                    : Matches(subtype.Bytes, "Desc") ? PdfPortfolioFieldKind.Description
                    : Matches(subtype.Bytes, "ModDate") ? PdfPortfolioFieldKind.ModificationDate
                    : Matches(subtype.Bytes, "CreationDate") ? PdfPortfolioFieldKind.CreationDate
                    : Matches(subtype.Bytes, "Size") ? PdfPortfolioFieldKind.Size : throw AttachmentUnsupported(context.Origin);
                if (await AttachmentOptional(context, field, "N").ConfigureAwait(false) is not Text titleValue) throw AttachmentMalformed(context.Origin);
                string title = AttachmentText(context, titleValue, true, malformedEncoding: true);
                int order = 0;
                if (await AttachmentOptional(context, field, "O").ConfigureAwait(false) is { } orderValue)
                {
                    if (orderValue is not Number number || !PortfolioIntegral(number)) throw AttachmentMalformed(context.Origin);
                    if (number.Integer is not (>= int.MinValue and <= int.MaxValue)) throw AttachmentUnsupported(context.Origin);
                    order = (int)number.Integer.Value;
                }
                bool visible = await PortfolioFlag(context, field, "V", true).ConfigureAwait(false);
                bool editable = await PortfolioFlag(context, field, "E", false).ConfigureAwait(false);
                await PortfolioPrivateFields(context, field, "Type", "Subtype", "N", "O", "V", "E").ConfigureAwait(false);
                context.Reserve(128, true);
                context.Add(fields, new PdfPortfolioField(key, title, kind, order, visible, editable), context.Limits.MaxPortfolioFields, "MaxPortfolioFields");
            }
            context.Reserve(128L + 8L * fields.Count, true);
            var result = new PdfPortfolioField[fields.Count];
            for (int i = 0; i < result.Length; i++) { budget.Work(1, context.Origin); result[i] = fields[i]; }
            return result;
        }
        finally { fields.Clear(); }
    }

    private async ValueTask<bool> PortfolioFlag(SourceAttachmentContext context, Dictionary dictionary, string key, bool fallback)
    {
        if (await AttachmentOptional(context, dictionary, key).ConfigureAwait(false) is not { } value) return fallback;
        return value is Boolean boolean ? boolean.IsTrue : throw AttachmentMalformed(context.Origin);
    }

    private async ValueTask<PdfPortfolioSort[]> ReadPortfolioSort(SourceAttachmentContext context, Dictionary collection, PdfPortfolioField[] fields)
    {
        if (await AttachmentOptional(context, collection, "Sort").ConfigureAwait(false) is not { } raw) return [];
        if (raw is not Dictionary dictionary) throw AttachmentMalformed(context.Origin);
        await PortfolioType(context, dictionary, "CollectionSort").ConfigureAwait(false);
        var keys = await AttachmentOptional(context, dictionary, "S").ConfigureAwait(false);
        if (keys is not (Name or Array)) throw AttachmentMalformed(context.Origin);
        int count = keys is Array array ? array.Items.Count : 1;
        if (count > context.Limits.MaxPortfolioFields) throw budget.Limit("MaxPortfolioFields", context.Origin);
        var directions = await AttachmentOptional(context, dictionary, "A").ConfigureAwait(false);
        if (directions is not (null or Boolean or Array)) throw AttachmentMalformed(context.Origin);
        if (directions is Array directionArray)
        {
            // Even directions ignored by Table 158 remain typed, bounded data.
            foreach (var direction in directionArray.Items)
            { budget.Work(1, context.Origin); if (await context.Resolve(direction).ConfigureAwait(false) is not Boolean) throw AttachmentMalformed(context.Origin); }
        }
        context.Reserve(128L + 8L * count, true);
        var result = new PdfPortfolioSort[count];
        for (int i = 0; i < count; i++)
        {
            budget.Work(1, context.Origin);
            var keyValue = keys is Array multiple ? await context.Resolve(multiple.Items[i]).ConfigureAwait(false) : keys;
            if (keyValue is not Name name) throw AttachmentMalformed(context.Origin);
            string key = PortfolioKey(context, name.Bytes, false);
            int fieldIndex = PortfolioFieldIndex(context, fields, key);
            if (fieldIndex < 0) throw AttachmentMalformed(context.Origin);
            for (int previous = 0; previous < i; previous++)
                if (PortfolioEqual(context, result[previous].FieldKey, key)) throw AttachmentUnsupported(context.Origin);
            bool ascending = directions is not Boolean { IsTrue: false };
            if (directions is Array directionValues)
                ascending = i >= directionValues.Items.Count || ((Boolean)await context.Resolve(directionValues.Items[i]).ConfigureAwait(false)).IsTrue;
            context.Reserve(96, true);
            result[i] = new PdfPortfolioSort(fields[fieldIndex].Key, ascending);
        }
        await PortfolioPrivateFields(context, dictionary, "Type", "S", "A").ConfigureAwait(false);
        return result;
    }

    private bool PortfolioIntegral(Number number)
    {
        if (number.SourceToken is not { } token) return number.Integer is not null;
        for (int i = token.Length > 0 && token[0] is '+' or '-' ? 1 : 0; i < token.Length; i++)
        { budget.Work(1); if (token[i] is < '0' or > '9') return false; }
        return true;
    }
}
