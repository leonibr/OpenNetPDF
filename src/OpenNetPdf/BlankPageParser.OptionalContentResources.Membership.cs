namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<string?> ReadSourceOptionalMembershipCore(Value value, long offset)
    {
        using var continuation = new PatternAsyncContinuation(this, offset);
        var context = sourceOptionalContent;
        if (context is null) return null;
        if (!context.Active)
        {
            if (importCopier is not null)
            {
                var inert = await context.Resolve(value).ConfigureAwait(false);
                if (inert is Dictionary inertDictionary && TryGet(inertDictionary, "Type", out var rawType))
                {
                    try
                    {
                        var typeValue = await context.Resolve(rawType).ConfigureAwait(false);
                        if (typeValue is Name inertType && (Matches(inertType.Bytes, "OCG") || Matches(inertType.Bytes, "OCMD")))
                            RecordSourceInertOptionalContent();
                    }
                    catch (PdfException error) when (error.Code is "MalformedInput" or "UnsupportedFeature"
                        && error.FeatureId != "PDF-050" && !error.Data.Contains("PdfLibrary.CleanupFailed"))
                    { RecordSourceInertOptionalContent(); }
                }
            }
            return null;
        }
        context.Node();
        if (value is Reference groupReference && OptionalFindGroup(context, groupReference) is { } listed)
            return listed.Group.Id;
        foreach (var item in context.Members)
        {
            budget.Work(1, offset);
            if (OptionalSameIdentity(item.Identity, value)) return item.Membership.Id;
        }
        var resolvedValue = await context.Resolve(value).ConfigureAwait(false);
        if (resolvedValue is not Dictionary dictionary) throw OptionalMalformed(offset);
        if (await OptionalField(context, dictionary, "Type").ConfigureAwait(false) is not { } type) return null;
        if (type is not Name name) return null;
        if (OptionalNameIs(context, name, "OCG")) throw OptionalMalformed(offset);
        if (!OptionalNameIs(context, name, "OCMD")) return null;
        dictionary = OptionalDictionary(context, dictionary);
        if (context.Members.Count >= context.Limits.MaxOptionalContentMemberships)
            throw budget.Limit("MaxOptionalContentMemberships", offset);
        var groups = await OptionalGroupIds(context, dictionary, "OCGs", true, true).ConfigureAwait(false);
        var policy = PdfOptionalContentPolicy.AnyOn;
        if (await OptionalField(context, dictionary, "P").ConfigureAwait(false) is { } rawPolicy)
        {
            if (rawPolicy is not Name p) throw OptionalMalformed(offset);
            policy = OptionalNameIs(context, p, "AnyOn") ? PdfOptionalContentPolicy.AnyOn
                : OptionalNameIs(context, p, "AllOn") ? PdfOptionalContentPolicy.AllOn
                : OptionalNameIs(context, p, "AnyOff") ? PdfOptionalContentPolicy.AnyOff
                : OptionalNameIs(context, p, "AllOff") ? PdfOptionalContentPolicy.AllOff
                : throw OptionalMalformed(offset);
        }
        PdfOptionalContentExpression? expression = null;
        if (await OptionalField(context, dictionary, "VE").ConfigureAwait(false) is { } ve)
        {
            OptionalRequireEdition(6, offset);
            expression = await OptionalExpression(context, ve).ConfigureAwait(false);
        }
        string id = OptionalId(context, "membership-", context.Members.Count);
        context.Reserve(256, true); context.Reserve(128);
        context.Add(context.Members, new SourceOptionalMember(value, new(id, groups, policy, expression, true)));
        return id;
    }

    private static bool OptionalSameIdentity(Value left, Value right)
        => left is Reference a && right is Reference b
            ? a.Object == b.Object && a.Generation == b.Generation : ReferenceEquals(left, right);

    private bool OptionalDeletedReference(SourceOptionalContext context, Reference reference)
    {
        budget.Work(1, context.Origin);
        bool found = context.Asynchronous ? TryAsyncEntry(reference.Object, out var entry)
            : index.TryGetValue(reference.Object, out entry);
        return !found || entry.Generation != reference.Generation || entry.Kind is EntryKind.Free or EntryKind.Null;
    }

    private async ValueTask<string[]> OptionalGroupIds(SourceOptionalContext context, Dictionary dictionary,
        string key, bool singleton = false, bool ignoreDeleted = false)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        // Preserve raw group references: resolving a one-element OCG to its dictionary
        // must not lose the catalog identity or accidentally admit a direct OCG.
        budget.Work(1, context.Origin);
        if (!TryGet(dictionary, key, out var raw)) return context.Array<string>(0);
        return await OptionalGroupIdsValue(context, raw, singleton, ignoreDeleted).ConfigureAwait(false);
    }

    private async ValueTask<string[]> OptionalGroupIdsValue(SourceOptionalContext context,
        Value raw, bool singleton, bool ignoreDeleted)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        Value value = raw;
        if (raw is Reference reference && OptionalFindGroup(context, reference) is not null)
        {
            if (!singleton) throw OptionalMalformed(context.Origin);
        }
        else
        {
            if (ignoreDeleted && raw is Reference missing && OptionalDeletedReference(context, missing))
                return context.Array<string>(0);
            value = await context.Resolve(raw).ConfigureAwait(false);
        }
        if (value is Null) return context.Array<string>(0);
        if (value is not Array && !singleton) throw OptionalMalformed(context.Origin);
        context.Reserve(64);
        var ids = new List<string>();
        try
        {
            int count = value is Array array ? array.Items.Count : 1;
            for (int i = 0; i < count; i++)
            {
                context.Node();
                var entry = value is Array entries ? entries.Items[i] : raw;
                if (ignoreDeleted && (entry is Null || entry is Reference deleted && OptionalDeletedReference(context, deleted))) continue;
                if (entry is not Reference group) throw OptionalMalformed(context.Origin);
                var found = OptionalFindGroup(context, group);
                if (found is null)
                {
                    if (ignoreDeleted && await context.Resolve(entry).ConfigureAwait(false) is Null) continue;
                    throw OptionalMalformed(context.Origin);
                }
                context.Add(ids, found.Group.Id);
            }
            return context.SnapshotList(ids);
        }
        finally { ids.Clear(); value = raw = null!; }
    }

    private sealed class SourceOptionalExpressionFrame(Array array, int operation,
        PdfOptionalContentExpression[] operands)
    {
        internal readonly Array Array = array;
        internal readonly int Operation = operation;
        internal readonly PdfOptionalContentExpression[] Operands = operands;
        internal int Next = 1;
    }

    private async ValueTask<PdfOptionalContentExpression> OptionalExpression(SourceOptionalContext context, Value root)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        context.Reserve(128);
        var stack = new List<SourceOptionalExpressionFrame>();
        Value? pending = root;
        PdfOptionalContentExpression? completed = null;
        try
        {
            while (true)
            {
                context.Node(); context.Depth(stack.Count + 1);
                if (pending is not null)
                {
                    if (pending is Reference reference && OptionalFindGroup(context, reference) is { } group)
                    { context.Reserve(128, true); completed = new PdfOptionalContentGroupExpression(group.Group.Id); pending = null; }
                    else
                    {
                        var value = await context.Resolve(pending).ConfigureAwait(false);
                        if (value is not Array { Items.Count: >= 2 } array) throw OptionalMalformed(context.Origin);
                        foreach (var frame in stack)
                        { budget.Work(1, context.Origin); if (ReferenceEquals(frame.Array, array)) throw OptionalMalformed(context.Origin); }
                        var head = await context.Resolve(array.Items[0]).ConfigureAwait(false) as Name
                            ?? throw OptionalMalformed(context.Origin);
                        int operation = OptionalNameIs(context, head, "Not") ? 0 : OptionalNameIs(context, head, "And") ? 1
                            : OptionalNameIs(context, head, "Or") ? 2 : throw OptionalMalformed(context.Origin);
                        if (operation == 0 && array.Items.Count != 2) throw OptionalMalformed(context.Origin);
                        var operands = context.Array<PdfOptionalContentExpression>(array.Items.Count - 1);
                        context.Reserve(128); context.Add(stack, new SourceOptionalExpressionFrame(array, operation, operands));
                        pending = array.Items[1]; continue;
                    }
                }
                if (stack.Count == 0) return completed!;
                var parent = stack[stack.Count - 1];
                parent.Operands[parent.Next - 1] = completed!; completed = null;
                if (++parent.Next < parent.Array.Items.Count) { pending = parent.Array.Items[parent.Next]; continue; }
                context.Reserve(128, true);
                completed = parent.Operation == 0 ? new PdfOptionalContentNot(parent.Operands[0])
                    : parent.Operation == 1 ? new PdfOptionalContentAnd(parent.Operands, true)
                    : new PdfOptionalContentOr(parent.Operands, true);
                stack.RemoveAt(stack.Count - 1);
            }
        }
        finally { stack.Clear(); pending = root = null!; completed = null; }
    }
}
