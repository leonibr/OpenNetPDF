namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfOptionalContentConfiguration> OptionalConfiguration(SourceOptionalContext context,
        Value raw, int ordinal, PdfOptionalContentConfiguration? inherited)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        if (ordinal >= context.Limits.MaxOptionalContentConfigurations)
            throw budget.Limit("MaxOptionalContentConfigurations", context.Origin);
        context.Node();
        var dictionary = OptionalDictionary(context, raw);
        string? name = await OptionalStringField(context, dictionary, "Name").ConfigureAwait(false);
        string? creator = await OptionalStringField(context, dictionary, "Creator").ConfigureAwait(false);
        var baseState = PdfOptionalContentBaseState.On;
        if (await OptionalField(context, dictionary, "BaseState").ConfigureAwait(false) is { } baseValue)
        {
            if (baseValue is not Name state) throw OptionalMalformed(context.Origin);
            baseState = OptionalNameIs(context, state, "ON") ? PdfOptionalContentBaseState.On
                : OptionalNameIs(context, state, "OFF") ? PdfOptionalContentBaseState.Off
                : OptionalNameIs(context, state, "Unchanged") ? PdfOptionalContentBaseState.Unchanged
                : throw OptionalMalformed(context.Origin);
        }
        var on = await OptionalGroupIds(context, dictionary, "ON").ConfigureAwait(false);
        var off = await OptionalGroupIds(context, dictionary, "OFF").ConfigureAwait(false);
        var intents = await OptionalIntents(context, dictionary, true).ConfigureAwait(false);
        var applications = await OptionalApplications(context, dictionary).ConfigureAwait(false);
        PdfOptionalContentOrderNode[] order;
        if (await OptionalField(context, dictionary, "Order").ConfigureAwait(false) is { } orderValue)
            order = await OptionalOrder(context, orderValue).ConfigureAwait(false);
        else order = OptionalCopyList(context, inherited?.Order);
        IReadOnlyList<string>[] radio;
        if (await OptionalField(context, dictionary, "RBGroups").ConfigureAwait(false) is { } radioValue)
        {
            if (radioValue is not Array radioGroups) throw OptionalMalformed(context.Origin);
            radio = context.Array<IReadOnlyList<string>>(radioGroups.Items.Count);
            for (int i = 0; i < radio.Length; i++)
            {
                var group = await OptionalGroupIdsValue(context, radioGroups.Items[i], false, false).ConfigureAwait(false);
                context.Reserve(64, true); radio[i] = System.Array.AsReadOnly(group);
            }
        }
        else radio = OptionalCopyList(context, inherited?.RadioButtonGroups);
        string[] locked;
        if (await OptionalField(context, dictionary, "Locked").ConfigureAwait(false) is { } lockedValue)
        {
            OptionalRequireEdition(6, context.Origin);
            locked = await OptionalGroupIdsValue(context, lockedValue, false, false).ConfigureAwait(false);
        }
        else locked = context.Array<string>(0);
        var listMode = PdfOptionalContentListMode.AllPages;
        if (await OptionalField(context, dictionary, "ListMode").ConfigureAwait(false) is { } listValue)
        {
            if (listValue is not Name mode) throw OptionalMalformed(context.Origin);
            listMode = OptionalNameIs(context, mode, "AllPages") ? PdfOptionalContentListMode.AllPages
                : OptionalNameIs(context, mode, "VisiblePages") ? PdfOptionalContentListMode.VisiblePages
                : throw OptionalMalformed(context.Origin);
        }
        string id = OptionalId(context, "configuration-", ordinal);
        context.Reserve(640, true);
        return new(id, name, creator, baseState, on, off, intents, applications, order, radio, locked, listMode, true);
    }

    private T[] OptionalCopyList<T>(SourceOptionalContext context, IReadOnlyList<T>? values)
    {
        var result = context.Array<T>(values?.Count ?? 0);
        for (int i = 0; i < result.Length; i++) { budget.Work(1, context.Origin); result[i] = values![i]; }
        return result;
    }

    private async ValueTask<PdfOptionalContentUsageApplication[]> OptionalApplications(SourceOptionalContext context, Dictionary dictionary)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        var value = await OptionalField(context, dictionary, "AS").ConfigureAwait(false);
        if (value is null) return context.Array<PdfOptionalContentUsageApplication>(0);
        if (value is not Array applications) throw OptionalMalformed(context.Origin);
        var result = context.Array<PdfOptionalContentUsageApplication>(applications.Items.Count);
        for (int i = 0; i < result.Length; i++)
        {
            var application = OptionalDictionary(context, await context.Resolve(applications.Items[i]).ConfigureAwait(false));
            var eventValue = await OptionalRequired(context, application, "Event").ConfigureAwait(false) as Name
                ?? throw OptionalMalformed(context.Origin);
            var @event = OptionalNameIs(context, eventValue, "View") ? PdfOptionalContentEvent.View
                : OptionalNameIs(context, eventValue, "Print") ? PdfOptionalContentEvent.Print
                : OptionalNameIs(context, eventValue, "Export") ? PdfOptionalContentEvent.Export
                : throw OptionalUnsupported(context.Origin);
            var groups = await OptionalGroupIds(context, application, "OCGs").ConfigureAwait(false);
            var categoriesValue = await OptionalRequired(context, application, "Category").ConfigureAwait(false) as Array
                ?? throw OptionalMalformed(context.Origin);
            context.Reserve(64); var categories = new List<PdfOptionalContentUsageCategory>();
            context.Reserve(64); var unknownNames = new List<string>();
            bool unknown = false;
            try
            {
                foreach (var categoryValue in categoriesValue.Items)
                {
                    context.Node();
                    var category = await context.Resolve(categoryValue).ConfigureAwait(false) as Name
                        ?? throw OptionalMalformed(context.Origin);
                    PdfOptionalContentUsageCategory? admitted = OptionalNameIs(context, category, "View") ? PdfOptionalContentUsageCategory.View
                        : OptionalNameIs(context, category, "Print") ? PdfOptionalContentUsageCategory.Print
                        : OptionalNameIs(context, category, "Export") ? PdfOptionalContentUsageCategory.Export
                        : OptionalNameIs(context, category, "Zoom") ? PdfOptionalContentUsageCategory.Zoom
                        : OptionalNameIs(context, category, "User") ? PdfOptionalContentUsageCategory.User
                        : OptionalNameIs(context, category, "Language") ? PdfOptionalContentUsageCategory.Language : null;
                    if (admitted is { } known) context.Add(categories, known);
                    else
                    {
                        unknown = true;
                        context.Add(unknownNames, OptionalText(context, category, true));
                    }
                }
                var owned = context.SnapshotList(categories);
                var unknownOwned = context.SnapshotList(unknownNames);
                context.Reserve(256, true);
                result[i] = new(@event, groups, owned, true)
                {
                    HasUnknownSourceCategories = unknown,
                    UnknownSourceCategories = System.Array.AsReadOnly(unknownOwned)
                };
            }
            finally { categories.Clear(); unknownNames.Clear(); }
        }
        return result;
    }

    private sealed class SourceOptionalOrderFrame(Array array, string? label,
        PdfOptionalContentOrderNode[] children, int first)
    {
        internal readonly Array Array = array;
        internal readonly string? Label = label;
        internal readonly PdfOptionalContentOrderNode[] Children = children;
        internal readonly int First = first;
        internal int Next = first;
    }

    private async ValueTask<PdfOptionalContentOrderNode[]> OptionalOrder(SourceOptionalContext context, Value value)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        if (value is not Array root) throw OptionalMalformed(context.Origin);
        context.Reserve(128); var stack = new List<SourceOptionalOrderFrame>();
        var result = context.Array<PdfOptionalContentOrderNode>(root.Items.Count);
        context.Reserve(128); context.Add(stack, new SourceOptionalOrderFrame(root, null, result, 0));
        try
        {
            while (stack.Count != 0)
            {
                context.Node(); context.Depth(stack.Count);
                var frame = stack[stack.Count - 1];
                if (frame.Next == frame.Array.Items.Count)
                {
                    stack.RemoveAt(stack.Count - 1);
                    if (stack.Count == 0) return result;
                    context.Reserve(128, true);
                    var folder = new PdfOptionalContentOrderFolder(frame.Label, frame.Children, true);
                    var parent = stack[stack.Count - 1];
                    parent.Children[parent.Next++ - parent.First] = folder;
                    continue;
                }
                var raw = frame.Array.Items[frame.Next];
                if (raw is Reference reference && OptionalFindGroup(context, reference) is { } group)
                {
                    context.Reserve(128, true);
                    frame.Children[frame.Next++ - frame.First] = new PdfOptionalContentOrderGroup(group.Group.Id);
                    continue;
                }
                var child = await context.Resolve(raw).ConfigureAwait(false);
                if (child is not Array array) throw OptionalMalformed(context.Origin);
                foreach (var active in stack)
                { budget.Work(1, context.Origin); if (ReferenceEquals(active.Array, array)) throw OptionalMalformed(context.Origin); }
                int first = 0; string? label = null;
                if (array.Items.Count != 0 && await context.Resolve(array.Items[0]).ConfigureAwait(false) is Text text)
                { label = OptionalText(context, text); first = 1; }
                var children = context.Array<PdfOptionalContentOrderNode>(array.Items.Count - first);
                context.Reserve(128); context.Add(stack, new SourceOptionalOrderFrame(array, label, children, first));
            }
            return result;
        }
        finally { stack.Clear(); value = root = null!; }
    }
}
