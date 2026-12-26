namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class PortfolioItemBinding
    {
        internal AttachmentDefinition Attachment = null!;
        internal PdfPortfolioItem Item = null!;
    }
    private sealed class PortfolioDefinition
    {
        internal PdfPortfolio Snapshot = null!;
        internal PdfPortfolioField[] Fields = [];
        internal PdfPortfolioSort[] Sort = [];
        internal PdfPortfolioItem[] Items = [];
        internal PortfolioItemBinding[] Bindings = [];
        internal long Storage, TextBytes, Values;
        internal CopiedPdfValue? Native;
        internal long NativeStorage;
        internal int NativeDepth;
    }
    private PortfolioDefinition? portfolio;

    public void SetPortfolio(PdfPortfolio? portfolio, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(SetPortfolio), cancellationToken, AuthorizationAccess.General);
        PortfolioDefinition? candidate = null;
        NativeAttachmentForkPlan? forks = null;
        try
        {
            if (portfolio is not null) candidate = CreatePortfolioCandidate(portfolio, op);
            forks = StageNativeAttachmentForks(op);
            var previous = this.portfolio; long released = previous?.Storage ?? 0;
            var plaintext=StagePlaintextRetirement(op.Reserve,op.Release,op.Charge,
                keepAttachment:entry=>entry.Native is null,candidatePortfolio:candidate?.Native,replacePortfolio:true,
                extraRoots:(visit,_)=>{if(forks is not null)foreach(var binding in forks.Bindings){op.Charge(1);visit(binding.Value);}});
            op.Commit(); this.portfolio = candidate; candidate = null;
            CommitNativeAttachmentForks(forks); ClearNativeAttachmentForks(forks, op); forks = null;
            DropPortfolioCandidate(previous); previous = null; liveStorage -= released;
            plaintext?.Apply();
        }
        finally { DropPortfolioCandidate(candidate); candidate = null; ClearNativeAttachmentForks(forks, op); forks = null; portfolio = null; }
    }

    public PdfPortfolio? GetPortfolio(CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(GetPortfolio), cancellationToken, AuthorizationAccess.Extract);
        PortfolioDefinition? detached = null;
        try
        {
            if (portfolio is null) return null;
            detached = CreatePortfolioCandidate(portfolio.Snapshot, op, countSharedNativeValues: portfolio.Native is not null);
            op.Check(); return detached.Snapshot;
        }
        finally { DropPortfolioCandidate(detached); detached = null; }
    }

    private PortfolioDefinition CreatePortfolioCandidate(PdfPortfolio input, PatternOperation op, AttachmentDefinition? removed = null,
        AttachmentDefinition? added = null, bool countSharedNativeValues = false)
    {
        PortfolioDefinition? candidate = null;
        try
        {
            if (input.View is < PdfPortfolioView.Details or > PdfPortfolioView.Hidden) throw new ArgumentException("Invalid portfolio view.", "portfolio");
            op.Reserve(512); candidate = new() { Storage = 512 };
            int fields = input.Fields.Count, sorts = input.Sort.Count, items = input.Items.Count;
            RequireCapacity(options.MaxPortfolioFields, fields, "MaxPortfolioFields", op.Name);
            if (sorts < 0 || sorts > fields) throw new ArgumentException("Portfolio sort keys must be unique schema fields.", "portfolio");
            RequireCapacity(options.MaxAttachments, items, "MaxAttachments", op.Name);
            candidate.Fields = PortfolioArray<PdfPortfolioField>(fields, candidate, op);
            candidate.Sort = PortfolioArray<PdfPortfolioSort>(sorts, candidate, op);
            for (int i = 0; i < fields; i++)
            {
                op.Charge(1); var field = input.Fields[i];
                if (field is null || !ValidPortfolioKey(field.Key, op.Charge) || field.Kind is < PdfPortfolioFieldKind.Text or > PdfPortfolioFieldKind.Size)
                    throw new ArgumentException("Invalid portfolio field.", "portfolio");
                for (int before = 0; before < i; before++)
                    if (CompareAttachmentNames(candidate.Fields[before].Key, field.Key, op.Charge) == 0) throw new ArgumentException("Duplicate portfolio field key.", "portfolio");
                ReservePortfolio(candidate, 128, op);
                candidate.Fields[i] = new(PortfolioText(field.Key, candidate, op, removed), PortfolioText(field.Title, candidate, op, removed),
                    field.Kind, field.Order, field.Visible, field.Editable);
            }
            for (int i = 0; i < sorts; i++)
            {
                op.Charge(1); var sort = input.Sort[i];
                if (sort is null || FindPortfolioField(candidate.Fields, sort.FieldKey, op.Charge) is null)
                    throw new ArgumentException("Unknown portfolio sort field.", "portfolio");
                for (int before = 0; before < i; before++)
                    if (CompareAttachmentNames(candidate.Sort[before].FieldKey, sort.FieldKey, op.Charge) == 0) throw new ArgumentException("Duplicate portfolio sort field.", "portfolio");
                ReservePortfolio(candidate, 96, op);
                candidate.Sort[i] = new(PortfolioText(sort.FieldKey, candidate, op, removed), sort.Ascending);
            }
            int retainedItems = 0;
            for (int i = 0; i < items; i++)
            {
                op.Charge(1); var item = input.Items[i] ?? throw new ArgumentException("Null portfolio item.", "portfolio");
                if (removed is null || CompareAttachmentNames(item.AttachmentName, removed.Name, op.Charge) != 0) retainedItems++;
            }
            candidate.Items = PortfolioArray<PdfPortfolioItem>(retainedItems, candidate, op);
            candidate.Bindings = PortfolioArray<PortfolioItemBinding>(retainedItems, candidate, op);
            int itemAt = 0;
            for (int i = 0; i < items; i++)
            {
                op.Charge(1); var item = input.Items[i];
                if (removed is not null && CompareAttachmentNames(item.AttachmentName, removed.Name, op.Charge) == 0) continue;
                var attachment = FindPortfolioAttachment(item.AttachmentName, op.Charge, added);
                if (attachment is null) throw new ArgumentException("Unknown portfolio attachment.", "portfolio");
                for (int before = 0; before < itemAt; before++)
                    if (ReferenceEquals(candidate.Bindings[before].Attachment, attachment)) throw new ArgumentException("Duplicate portfolio attachment item.", "portfolio");
                bool sharedValues = false;
                if (countSharedNativeValues && attachment.Native?.Kind == CopiedPdfKind.Reference)
                    for (int before = 0; before < itemAt; before++)
                    {
                        op.Charge(1);
                        if (ReferenceEquals(candidate.Bindings[before].Attachment.Native?.Target, attachment.Native.Target)) { sharedValues = true; break; }
                    }
                int count = item.Values.Count;
                if (!sharedValues) RequireCapacity(options.MaxPortfolioValues - candidate.Values, count, "MaxPortfolioValues", op.Name);
                var values = PortfolioArray<PdfPortfolioItemValue>(count, candidate, op);
                for (int at = 0; at < count; at++)
                {
                    PortfolioValue(candidate, op, !sharedValues); var supplied = item.Values[at];
                    if (supplied is null) throw new ArgumentException("Null portfolio item value.", "portfolio");
                    var field = FindPortfolioField(candidate.Fields, supplied.FieldKey, op.Charge);
                    if (field is null || field.Kind > PdfPortfolioFieldKind.Number) throw new ArgumentException("Portfolio values require a custom schema field.", "portfolio");
                    for (int before = 0; before < at; before++)
                        if (CompareAttachmentNames(values[before].FieldKey, supplied.FieldKey, op.Charge) == 0) throw new ArgumentException("Duplicate portfolio item field.", "portfolio");
                    if (supplied.Value is not null) PortfolioValue(candidate, op, !sharedValues);
                    if (supplied.Prefix is not null) PortfolioValue(candidate, op, !sharedValues);
                    ReservePortfolio(candidate, supplied.Value is null ? 128 : 256, op);
                    PdfPortfolioValue? value = supplied.Value switch
                    {
                        null => null,
                        PdfPortfolioTextValue text when field.Kind == PdfPortfolioFieldKind.Text
                            => new PdfPortfolioTextValue(PortfolioText(text.Value, candidate, op, removed)),
                        PdfPortfolioDateValue date when field.Kind == PdfPortfolioFieldKind.Date
                            => new PdfPortfolioDateValue(PortfolioDate(date.Value, candidate, op, removed)),
                        PdfPortfolioNumberValue number when field.Kind == PdfPortfolioFieldKind.Number
                            => new PdfPortfolioNumberValue(number.Value),
                        _ => throw new ArgumentException("Portfolio value does not match its field kind.", "portfolio")
                    };
                    values[at] = new(PortfolioText(supplied.FieldKey, candidate, op, removed), value,
                        supplied.Prefix is null ? null : PortfolioText(supplied.Prefix, candidate, op, removed));
                }
                ReservePortfolio(candidate, 256, op);
                var result = new PdfPortfolioItem(PortfolioText(item.AttachmentName, candidate, op, removed), values, true);
                candidate.Items[itemAt] = result; candidate.Bindings[itemAt++] = new() { Attachment = attachment, Item = result };
            }
            string? initial = null;
            if (input.InitialAttachmentName is { } requested
                && (removed is null || CompareAttachmentNames(requested, removed.Name, op.Charge) != 0))
            {
                if (FindPortfolioAttachment(requested, op.Charge, added) is null) throw new ArgumentException("Unknown initial portfolio attachment.", "portfolio");
                initial = PortfolioText(requested, candidate, op, removed);
            }
            candidate.Snapshot = new(input.View, initial, candidate.Fields, candidate.Sort, candidate.Items, true);
            op.Check(); var resultCandidate = candidate; candidate = null; return resultCandidate;
        }
        finally { DropPortfolioCandidate(candidate); candidate = null; input = null!; removed = null; }
    }

    private string PortfolioDate(string value, PortfolioDefinition candidate, PatternOperation op, AttachmentDefinition? removed)
    {
        if (!AttachmentMetadataData.ValidDate(value, op.Charge)) throw new ArgumentException("Invalid portfolio date.", "portfolio");
        return PortfolioText(value, candidate, op, removed);
    }
    private string PortfolioText(string value, PortfolioDefinition candidate, PatternOperation op, AttachmentDefinition? removed)
    {
        long bytes = AttachmentUnicodeBytes(value, op, "portfolio", false, false);
        op.AdmitAttachmentText(bytes);
        RequireCapacity(options.MaxAttachmentTextBytes - attachmentTextBytes + (removed?.TextBytes ?? 0),
            checked(candidate.TextBytes + bytes), "MaxAttachmentTextBytes", op.Name);
        long storage = checked(128L + 2L * value.Length); ReservePortfolio(candidate, storage, op);
        var result = string.Create(value.Length, (Value: value, Operation: op), static (output, state) =>
        {
            for (int at = 0; at < output.Length; at += 1024)
            { int count = Math.Min(1024, output.Length - at); state.Operation.Charge(count); state.Value.AsSpan(at, count).CopyTo(output[at..]); }
        });
        candidate.TextBytes += bytes; return result;
    }
    private static bool ValidPortfolioKey(string value, Action<long> charge)
    {
        if (value is null || value.Length == 0 || value == "Type") return false;
        for (int at = 0; at < value.Length; at++)
        {
            charge(1); char c = value[at];
            bool initial = c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or '_';
            bool continuation = at != 0 && c is >= '0' and <= '9' or '.' or '-';
            if (!initial && !continuation) return false;
        }
        return true;
    }
    private static void ReservePortfolio(PortfolioDefinition candidate, long bytes, PatternOperation op)
    { op.Reserve(bytes); candidate.Storage = checked(candidate.Storage + bytes); }
    private static T[] PortfolioArray<T>(int count, PortfolioDefinition candidate, PatternOperation op)
    { if (count < 0 || count > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", op.Name); ReservePortfolio(candidate, ImportArrayStorage(count, IntPtr.Size), op); op.Charge(count); return new T[count]; }
    private void PortfolioValue(PortfolioDefinition candidate, PatternOperation op, bool count = true)
    { op.Charge(1); if (!count) return; RequireCapacity(options.MaxPortfolioValues, checked(candidate.Values + 1), "MaxPortfolioValues", op.Name); candidate.Values++; }
    private static PdfPortfolioField? FindPortfolioField(PdfPortfolioField[] fields, string key, Action<long> charge)
    { foreach (var field in fields) { charge(1); if (key is not null && CompareAttachmentNames(field.Key, key, charge) == 0) return field; } return null; }
    private AttachmentDefinition? FindPortfolioAttachment(string name, Action<long> charge, AttachmentDefinition? added = null)
    {
        if (name is null) return null;
        for (var item = added; item is not null; item = item.Next) { charge(1); if (CompareAttachmentNames(item.Name, name, charge) == 0) return item; }
        for (var item = attachments; item is not null; item = item.Next) { charge(1); if (CompareAttachmentNames(item.Name, name, charge) == 0) return item; }
        return null;
    }
    private PdfPortfolioItem? PortfolioItemFor(AttachmentDefinition attachment, Action<long> charge)
    { if (portfolio is null) return null; foreach (var binding in portfolio.Bindings) { charge(1); if (ReferenceEquals(binding.Attachment, attachment)) return binding.Item; } return null; }
    private static void DropPortfolioCandidate(PortfolioDefinition? candidate)
    { if (candidate is null) return; candidate.Snapshot = null!; candidate.Native = null; candidate.Fields = []; candidate.Sort = []; candidate.Items = []; candidate.Bindings = []; }
    private void ReleasePortfolio()
    { DropPortfolioCandidate(portfolio); portfolio = null; }
}
