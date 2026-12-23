namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfPortfolio?> ReadSourcePortfolio(SourceAttachmentContext context, Dictionary catalog)
    {
        var collectionValue = await AttachmentOptional(context, catalog, "Collection").ConfigureAwait(false);
        if (collectionValue is not null && collectionValue is not Dictionary) throw AttachmentMalformed(context.Origin);
        var collection = collectionValue as Dictionary;
        if (collection is not null) RequireEdition(7, context.Origin);
        PdfPortfolioField[] fields = [];
        PdfPortfolioSort[] sort = [];
        var view = PdfPortfolioView.Details;
        string? initial = null;
        if (collection is not null)
        {
            await PortfolioType(context, collection, "Collection").ConfigureAwait(false);
            fields = await ReadPortfolioFields(context, collection).ConfigureAwait(false);
            sort = await ReadPortfolioSort(context, collection, fields).ConfigureAwait(false);
            if (await AttachmentOptional(context, collection, "View").ConfigureAwait(false) is { } rawView)
            {
                if (rawView is not Name name) throw AttachmentMalformed(context.Origin);
                view = Matches(name.Bytes, "D") ? PdfPortfolioView.Details
                    : Matches(name.Bytes, "T") ? PdfPortfolioView.Tiles
                    : Matches(name.Bytes, "H") ? PdfPortfolioView.Hidden : throw AttachmentUnsupported(context.Origin);
            }
            initial = await ReadPortfolioInitial(context, collection).ConfigureAwait(false);
            await PortfolioPrivateFields(context, collection, "Type", "Schema", "Sort", "View", "D").ConfigureAwait(false);
        }

        context.Reserve(256);
        var valuesByFile = new System.Collections.Generic.Dictionary<(long, int), PdfPortfolioItemValue[]?>();
        var items = new List<PdfPortfolioItem>();
        var counter = new SourcePortfolioCounter(context);
        try
        {
            foreach (var file in context.Files.Values)
            {
                budget.Work(1, context.Origin);
                var values = await ReadPortfolioItem(context, file.Dictionary, fields, collection is not null, counter).ConfigureAwait(false);
                context.Reserve(192);
                valuesByFile.Add((file.Reference.Object, file.Reference.Generation), values);
            }
            if (collection is null) return null;
            foreach (var info in context.Infos)
            {
                SourceAttachmentEntry? entry = null;
                foreach (var candidate in context.Entries)
                {
                    budget.Work(1, context.Origin);
                    if (ReferenceEquals(candidate.Info, info)) { entry = candidate; break; }
                }
                if (entry is null) throw new InvalidOperationException("Attachment inventory identity is unavailable.");
                var values = valuesByFile[(entry.FileSpecification.Object, entry.FileSpecification.Generation)];
                if (values is null) continue;
                context.Reserve(160, true);
                context.Add(items, new PdfPortfolioItem(info.Name, values, true), context.Limits.MaxAttachments, "MaxAttachments");
            }
            context.Reserve(checked(384L + 8L * items.Count), true);
            var frozenItems = new PdfPortfolioItem[items.Count];
            for (int i = 0; i < frozenItems.Length; i++) { budget.Work(1, context.Origin); frozenItems[i] = items[i]; }
            return new PdfPortfolio(view, initial, fields, sort, frozenItems, true);
        }
        finally { items.Clear(); valuesByFile.Clear(); }
    }

    private async ValueTask PortfolioType(SourceAttachmentContext context, Dictionary dictionary, string expected)
    {
        if (await AttachmentOptional(context, dictionary, "Type").ConfigureAwait(false) is { } value
            && (value is not Name name || !Matches(name.Bytes, expected))) throw AttachmentMalformed(context.Origin);
    }

    private async ValueTask PortfolioPrivateFields(SourceAttachmentContext context, Dictionary dictionary, params string[] known)
    {
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, context.Origin);
            bool admitted = false;
            foreach (var key in known) if (Matches(pair.Key, key)) { admitted = true; break; }
            if (!admitted) await AttachmentPrivateScalar(context, pair.Key, pair.Value).ConfigureAwait(false);
        }
    }

    private string PortfolioKey(SourceAttachmentContext context, byte[] bytes, bool snapshot)
    {
        if (bytes.Length == 0) throw AttachmentUnsupported(context.Origin);
        for (int i = 0; i < bytes.Length; i++)
        {
            budget.Work(1, context.Origin);
            byte b = bytes[i];
            bool letter = b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or (byte)'_';
            if (!letter && (i == 0 || b is not (>= (byte)'0' and <= (byte)'9' or (byte)'.' or (byte)'-')))
                throw AttachmentUnsupported(context.Origin);
        }
        if (Matches(bytes, "Type")) throw AttachmentUnsupported(context.Origin);
        context.Text(bytes.LongLength); context.Reserve(128L + 2L * bytes.Length, snapshot);
        return string.Create(bytes.Length, (Owner: this, Context: context, Bytes: bytes), static (output, state) =>
        {
            for (int i = 0; i < output.Length; i++) { state.Owner.budget.Work(1, state.Context.Origin); output[i] = (char)state.Bytes[i]; }
        });
    }

    private int PortfolioFieldIndex(SourceAttachmentContext context, PdfPortfolioField[] fields, string key)
    {
        for (int i = 0; i < fields.Length; i++)
            if (PortfolioEqual(context, fields[i].Key, key)) return i;
        return -1;
    }
    private bool PortfolioEqual(SourceAttachmentContext context, string a, string b)
    {
        budget.Work(1, context.Origin);
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) { budget.Work(1, context.Origin); if (a[i] != b[i]) return false; }
        return true;
    }
}
