using System.Globalization;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class SourceOptionalGroup(Reference identity, PdfOptionalContentGroup group)
    {
        internal readonly Reference Identity = identity;
        internal readonly PdfOptionalContentGroup Group = group;
    }

    private sealed class SourceOptionalMember(Value identity, PdfOptionalContentMembership membership)
    {
        internal readonly Value Identity = identity;
        internal readonly PdfOptionalContentMembership Membership = membership;
    }

    private sealed class SourceOptionalContext
    {
        internal readonly BlankPageParser Owner;
        internal readonly bool Asynchronous;
        internal readonly long Origin;
        internal readonly OptionalContentResourceLimits Limits;
        internal List<SourceOptionalGroup> Groups;
        internal List<SourceOptionalMember> Members;
        internal List<PdfOptionalContentConfiguration> Configurations;
        internal List<Dictionary> InertScopes;
        internal PdfOptionalContentConfiguration? Default;
        internal Dictionary? NativeCatalog;
        internal PdfOptionalContent? Snapshot;
        internal long Storage, SnapshotStorage, TextBytes;
        internal int Nodes;
        internal bool Active;

        internal SourceOptionalContext(BlankPageParser owner, long origin, bool asynchronous)
        {
            Owner = owner; Origin = origin; Asynchronous = asynchronous;
            Limits = OptionalContentResourceLimits.From(owner.budget.Limits, owner.budget.ImportOptionalContentLimits);
            Reserve(512); Groups = new(); Members = new(); Configurations = new(); InertScopes = new();
        }
        internal ValueTask<Value> Resolve(Value value)
        {
            Owner.budget.Work(1, Origin);
            return Asynchronous ? Owner.ResolveOptionalValueAsync(value, Origin)
                : ValueTask.FromResult(Owner.ResolveOptionalValue(value, Origin));
        }
        internal void Reserve(long bytes, bool snapshot = false)
        {
            Owner.budget.Storage(bytes, Origin); Storage = checked(Storage + bytes);
            if (snapshot) SnapshotStorage = checked(SnapshotStorage + bytes);
        }
        internal void Node(int count = 1)
        {
            Owner.budget.Work(count, Origin);
            if (count > Limits.MaxOptionalContentNodes - Nodes)
                throw Owner.budget.Limit("MaxOptionalContentNodes", Origin);
            Nodes += count;
        }
        internal void Depth(int depth)
        {
            Owner.budget.Work(1, Origin);
            if (depth > Limits.MaxOptionalContentDepth)
                throw Owner.budget.Limit("MaxOptionalContentDepth", Origin);
        }
        internal void Add<T>(List<T> list, T value)
        {
            if (list.Count == list.Capacity)
            {
                int capacity = (int)Math.Min(Limits.MaxOptionalContentNodes,
                    Math.Max(4L, 2L * list.Capacity));
                if (capacity <= list.Count) throw Owner.budget.Limit("MaxOptionalContentNodes", Origin);
                Reserve(checked(64L + 16L * capacity)); list.Capacity = capacity;
            }
            list.Add(value);
        }
        internal T[] Array<T>(int count)
        {
            Node(count); Reserve(checked(128L + 16L * count), true);
            return new T[count];
        }
        internal T[] SnapshotList<T>(List<T> list)
        {
            var result = Array<T>(list.Count);
            for (int i = 0; i < result.Length; i++) { Owner.budget.Work(1, Origin); result[i] = list[i]; }
            return result;
        }
        internal void Clear()
        {
            Groups?.Clear(); Members?.Clear(); Configurations?.Clear();
            InertScopes?.Clear(); InertScopes = null!;
            Groups = null!; Members = null!; Configurations = null!; Default = null; Snapshot = null; NativeCatalog = null;
        }
    }

    private SourceOptionalContext? sourceOptionalContent;
    private long SourceOptionalContentSnapshotStorage => sourceOptionalContent?.SnapshotStorage ?? 0;

    private void ReadSourceOptionalContentCatalog(Dictionary catalog, long offset)
        => ReadSourceOptionalContentCatalogCore(catalog, offset, false).GetAwaiter().GetResult();
    private ValueTask ReadSourceOptionalContentCatalogAsync(Dictionary catalog, long offset)
        => ReadSourceOptionalContentCatalogCore(catalog, offset, true);

    private async ValueTask ReadSourceOptionalContentCatalogCore(Dictionary catalog, long offset, bool asynchronous)
    {
        using var continuation = new PatternAsyncContinuation(this, offset);
        ResetSourceOptionalContent();
        var context = new SourceOptionalContext(this, offset, asynchronous);
        sourceOptionalContent = context;
        try
        {
            var properties = await OptionalField(context, catalog, "OCProperties").ConfigureAwait(false);
            if (properties is null) return;
            OptionalRequireEdition(5, offset);
            context.Active = true;
            var dictionary = OptionalDictionary(context, properties);
            context.NativeCatalog = dictionary;
            var groups = await OptionalRequired(context, dictionary, "OCGs").ConfigureAwait(false) as Array
                ?? throw OptionalMalformed(offset);
            foreach (var raw in groups.Items)
            {
                context.Node();
                if (raw is not Reference reference) throw OptionalMalformed(offset);
                if (OptionalFindGroup(context, reference) is not null) continue;
                if (context.Groups.Count >= context.Limits.MaxOptionalContentGroups)
                    throw budget.Limit("MaxOptionalContentGroups", offset);
                var group = OptionalDictionary(context, await context.Resolve(raw).ConfigureAwait(false));
                await OptionalRequireType(context, group, "OCG").ConfigureAwait(false);
                string name = OptionalText(context, await OptionalRequired(context, group, "Name").ConfigureAwait(false));
                var intents = await OptionalIntents(context, group, false).ConfigureAwait(false);
                var usage = await OptionalUsage(context, group).ConfigureAwait(false);
                string id = OptionalId(context, "group-", context.Groups.Count);
                context.Reserve(256, true); context.Reserve(128);
                context.Add(context.Groups, new SourceOptionalGroup(reference, new(id, name, intents, usage, true)));
            }
            context.Default = await OptionalConfiguration(context,
                await OptionalRequired(context, dictionary, "D").ConfigureAwait(false), 0, null).ConfigureAwait(false);
            if (await OptionalField(context, dictionary, "Configs").ConfigureAwait(false) is { } configsValue)
            {
                if (configsValue is not Array configs) throw OptionalMalformed(offset);
                foreach (var raw in configs.Items)
                {
                    context.Node();
                    if (context.Configurations.Count >= context.Limits.MaxOptionalContentConfigurations - 1)
                        throw budget.Limit("MaxOptionalContentConfigurations", offset);
                    context.Add(context.Configurations, await OptionalConfiguration(context,
                        await context.Resolve(raw).ConfigureAwait(false), context.Configurations.Count + 1,
                        context.Default).ConfigureAwait(false));
                }
            }
        }
        catch { ResetSourceOptionalContent(); throw; }
        finally { catalog = null!; }
    }

    private string? ReadSourceOptionalMembership(Value value, long offset)
        => ReadSourceOptionalMembershipCore(value, offset).GetAwaiter().GetResult();
    private ValueTask<string?> ReadSourceOptionalMembershipAsync(Value value, long offset)
        => ReadSourceOptionalMembershipCore(value, offset);

    private PdfOptionalContent SnapshotSourceOptionalContent(long offset)
    {
        var context = sourceOptionalContent ?? throw new InvalidOperationException("Optional content catalog has not been read.");
        if (context.Snapshot is not null) return context.Snapshot;
        var groups = context.Array<PdfOptionalContentGroup>(context.Groups.Count);
        for (int i = 0; i < groups.Length; i++) { budget.Work(1, offset); groups[i] = context.Groups[i].Group; }
        var memberships = context.Array<PdfOptionalContentMembership>(context.Members.Count);
        for (int i = 0; i < memberships.Length; i++) { budget.Work(1, offset); memberships[i] = context.Members[i].Membership; }
        if (context.Default is null)
        {
            context.Reserve(1024, true);
            context.Default = new PdfOptionalContentConfiguration("default", null, null,
                PdfOptionalContentBaseState.On, [], [], ["View"], [], [], [], [], PdfOptionalContentListMode.AllPages, true);
        }
        var configs = context.SnapshotList(context.Configurations);
        context.Reserve(256, true);
        context.Snapshot = new(groups, memberships, context.Default, configs, true);
        budget.Check(offset); return context.Snapshot;
    }

    private PdfOptionalContent DetachSourceOptionalContentSnapshot()
    {
        var context = sourceOptionalContent ?? throw new InvalidOperationException("Optional content catalog has not been read.");
        var result = context.Snapshot ?? throw new InvalidOperationException("Optional content snapshot has not been created.");
        context.Clear();
        long bytes = context.SnapshotStorage; context.SnapshotStorage = 0; context.Storage -= bytes;
        budget.ReleaseStorage(bytes); return result;
    }

    private void ResetSourceOptionalContent()
    {
        ClearInlineSourceState();
        ClearOptionalTextEvaluation();
        var context = sourceOptionalContent; sourceOptionalContent = null;
        if (context is null) return;
        context.Clear(); long bytes = context.Storage; context.Storage = context.SnapshotStorage = 0; context = null;
        budget.ReleaseStorage(bytes);
    }

    private PdfException OptionalMalformed(long offset)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-023", sourceOffset: offset);
    private PdfException OptionalUnsupported(long offset)
        => new("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: offset);

    private PdfException OptionalSourceFailure(PdfException error, long origin)
    {
        var replacement = new PdfException(error.Code, budget.OperationName, error.LimitName,
            "PDF-023", error.SourceOffset ?? origin);
        if (error.Data.Contains("PdfLibrary.CleanupFailed")) replacement.Data["PdfLibrary.CleanupFailed"] = true;
        return replacement;
    }

    private Value ResolveOptionalValue(Value value, long origin)
    {
        try { return PatternResolve(value); }
        catch (PdfException error) when (error.Code is "MalformedInput" or "UnsupportedFeature" && error.FeatureId is not ("PDF-023" or "PDF-050"))
        { throw OptionalSourceFailure(error, origin); }
    }

    private async ValueTask<Value> ResolveOptionalValueAsync(Value value, long origin)
    {
        using var continuation = new PatternAsyncContinuation(this, origin);
        try { return await PatternResolveAsync(value).ConfigureAwait(false); }
        catch (PdfException error) when (error.Code is "MalformedInput" or "UnsupportedFeature" && error.FeatureId is not ("PDF-023" or "PDF-050"))
        { throw OptionalSourceFailure(error, origin); }
        finally { value = null!; }
    }

    private void OptionalRequireEdition(int minor, long offset)
    {
        if (VersionInfo?.EffectiveVersion is { Major: not 1 }) throw OptionalUnsupported(offset);
        try { RequireEdition(minor, offset); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature")
        {
            var translated = OptionalUnsupported(error.SourceOffset ?? offset);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            throw translated;
        }
    }

    private Dictionary OptionalDictionary(SourceOptionalContext context, Value value)
    {
        if (value is not Dictionary dictionary) throw OptionalMalformed(context.Origin);
        context.Node();
        foreach (var entry in dictionary.Items)
        { context.Node(); budget.Work(entry.Key.Length, context.Origin); }
        return dictionary;
    }

    private async ValueTask<Value?> OptionalField(SourceOptionalContext context, Dictionary dictionary, string key)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        budget.Work(1, context.Origin);
        if (!TryGet(dictionary, key, out var raw)) return null;
        var value = await context.Resolve(raw).ConfigureAwait(false);
        return value is Null ? null : value;
    }
    private async ValueTask<Value> OptionalRequired(SourceOptionalContext context, Dictionary dictionary, string key)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        return await OptionalField(context, dictionary, key).ConfigureAwait(false) ?? throw OptionalMalformed(context.Origin);
    }
    private async ValueTask OptionalRequireType(SourceOptionalContext context, Dictionary dictionary, string type)
    {
        using var continuation = new PatternAsyncContinuation(this, context.Origin);
        if (await OptionalRequired(context, dictionary, "Type").ConfigureAwait(false) is not Name name
            || !OptionalNameIs(context, name, type)) throw OptionalMalformed(context.Origin);
    }
    private bool OptionalNameIs(SourceOptionalContext context, Name name, string value)
    { budget.Work(checked(1L + name.Bytes.Length), context.Origin); return Matches(name.Bytes, value); }
    private string OptionalId(SourceOptionalContext context, string prefix, int index)
    {
        context.Reserve(128, true); budget.Work(32, context.Origin);
        return string.Concat(prefix, index.ToString(CultureInfo.InvariantCulture));
    }
    private SourceOptionalGroup? OptionalFindGroup(SourceOptionalContext context, Reference reference)
    {
        foreach (var item in context.Groups)
        {
            budget.Work(1, context.Origin);
            if (item.Identity.Object == reference.Object && item.Identity.Generation == reference.Generation) return item;
        }
        return null;
    }
}
