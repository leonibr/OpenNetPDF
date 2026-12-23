namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class AttachmentImportCapture
    {
        private string String(string original)
        {
            long utf8 = 0;
            for (int i = 0; i < original.Length; i++)
            {
                Work(1); char c = original[i];
                if (char.IsHighSurrogate(c)) { utf8 += 4; i++; }
                else utf8 += c < 128 ? 1 : c < 2048 ? 2 : 3;
            }
            ChargeText(utf8);
            Reserve(128L + 2L * original.Length);
            return string.Create(original.Length, (Capture: this, Source: original), static (output, state) =>
            {
                for (int at = 0; at < output.Length; at += 1024)
                {
                    int count = Math.Min(1024, output.Length - at); state.Capture.Work(count);
                    state.Source.AsSpan(at, count).CopyTo(output[at..]);
                }
            });
        }
        private string? OptionalString(string? value) => value is null ? null : String(value);
        private void ChargeText(long amount)
        {
            if (amount > limits.MaxAttachmentTextBytes - copiedText) throw owner.budget.Limit("MaxAttachmentTextBytes", owner.revisionXref);
            admitText(amount);
            copiedText += amount;
        }
        private PdfAttachmentInfo CopyInfo(PdfAttachmentInfo original)
        {
            Reserve(384);
            return new PdfAttachmentInfo(String(original.Name), String(original.DisplayName), OptionalString(original.UnicodeFileName),
                original.OriginalFileNameBytes is { } bytes ? Bytes(bytes, null) : null,
                String(original.SuggestedFileName), OptionalString(original.Description), OptionalString(original.MediaType),
                OptionalString(original.CreationDate), OptionalString(original.ModificationDate), original.DeclaredDecodedBytes, true);
        }
        internal PdfPortfolio CopyPortfolio(PdfPortfolio original)
        {
            Reserve(384 + ArrayStorage(original.Fields.Count, 8) + ArrayStorage(original.Sort.Count, 8) + ArrayStorage(original.Items.Count, 8));
            var fields = new PdfPortfolioField[original.Fields.Count];
            var sort = new PdfPortfolioSort[original.Sort.Count];
            var items = new PdfPortfolioItem[original.Items.Count];
            for (int i = 0; i < fields.Length; i++)
            {
                Work(1); var field = original.Fields[i]; Reserve(128);
                fields[i] = new PdfPortfolioField(String(field.Key), String(field.Title), field.Kind, field.Order, field.Visible, field.Editable);
            }
            for (int i = 0; i < sort.Length; i++)
            { Work(1); var field = original.Sort[i]; Reserve(96); sort[i] = new PdfPortfolioSort(String(field.FieldKey), field.Ascending); }
            for (int i = 0; i < items.Length; i++)
            {
                Work(1); var item = original.Items[i];
                Reserve(160 + ArrayStorage(item.Values.Count, 8));
                var values = new PdfPortfolioItemValue[item.Values.Count];
                for (int slot = 0; slot < values.Length; slot++)
                {
                    Work(1); var source = item.Values[slot]; PdfPortfolioValue? value = null;
                    if (source.Value is not null)
                    {
                        Reserve(96);
                        value = source.Value switch
                        {
                            PdfPortfolioTextValue text => new PdfPortfolioTextValue(String(text.Value)),
                            PdfPortfolioDateValue date => new PdfPortfolioDateValue(String(date.Value)),
                            PdfPortfolioNumberValue number => new PdfPortfolioNumberValue(number.Value),
                            _ => throw new InvalidOperationException("An admitted portfolio value has an unknown kind.")
                        };
                    }
                    Reserve(128);
                    values[slot] = new PdfPortfolioItemValue(String(source.FieldKey), value, OptionalString(source.Prefix));
                }
                items[i] = new PdfPortfolioItem(String(item.AttachmentName), values, true);
            }
            return new PdfPortfolio(original.View, OptionalString(original.InitialAttachmentName), fields, sort, items, true);
        }
    }
}
