using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfOptionalContent
{
    private object evaluationIdentity = new();
    private int evaluationMaxGroups = 4096, evaluationMaxMemberships = 16384,
        evaluationMaxConfigurations = 128, evaluationMaxNodes = 262144, evaluationMaxDepth = 64;
    private long evaluationMaxTextBytes = 1048576;

    internal object IdentityToken => evaluationIdentity;

    // Library-owned fresh snapshots only, before publication. Never bind caller graphs.
    internal void BindIdentity(object token) => evaluationIdentity = token ?? throw new ArgumentNullException(nameof(token));

    internal void BindEvaluationGraphLimits(int groups, int memberships, int configurations,
        int nodes, int depth, long textBytes)
    {
        if (groups <= 0 || memberships <= 0 || configurations <= 0 || nodes <= 0 || depth <= 0 || textBytes <= 0)
            throw new ArgumentOutOfRangeException(nameof(groups));
        evaluationMaxGroups = groups; evaluationMaxMemberships = memberships;
        evaluationMaxConfigurations = configurations; evaluationMaxNodes = nodes;
        evaluationMaxDepth = depth; evaluationMaxTextBytes = textBytes;
    }

    /// <summary>Evaluates explicit group states without rendering or probing the environment.</summary>
    public PdfOptionalContentState Evaluate(PdfOptionalContentEvaluationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var started = Stopwatch.GetTimestamp();
        var maxWork = options?.MaxWork ?? 1_000_000;
        var maxStorage = options?.MaxAccountedStorageBytes ?? 16_777_216;
        var deadline = options?.Deadline ?? TimeSpan.FromSeconds(30);
        if (maxWork <= 0) throw new ArgumentOutOfRangeException(nameof(PdfOptionalContentEvaluationOptions.MaxWork));
        if (maxStorage <= 0) throw new ArgumentOutOfRangeException(nameof(PdfOptionalContentEvaluationOptions.MaxAccountedStorageBytes));
        if (deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(PdfOptionalContentEvaluationOptions.Deadline));
        if (maxStorage < 320) throw new PdfException("ResourceLimitExceeded", "Evaluate", "MaxAccountedStorageBytes", "PDF-080");
        var budget = new EvaluationBudget(this, "Evaluate", maxWork, maxStorage, deadline, started, cancellationToken);
        return EvaluateCore(options, budget, maxWork, maxStorage, deadline);
    }

    private PdfOptionalContentState EvaluateCore(PdfOptionalContentEvaluationOptions? options,
        EvaluationBudget budget, long maxWork, long maxStorage, TimeSpan deadline)
    {
        budget.Storage(320);
        var configurationId = options?.ConfigurationId;
        var mode = options?.Mode ?? PdfOptionalContentEvaluationMode.Initial;
        var @event = options?.Event ?? PdfOptionalContentEvent.View;
        var previous = options?.PreviousState;
        var overrides = options is null ? Array.Empty<PdfOptionalContentOverride>() : options.Overrides;
        var magnification = options?.Magnification;
        var language = options?.Language;
        var userType = options?.UserType;
        var userName = options?.UserName;
        budget.Work();
        if ((uint)mode > 1 || (uint)@event > 2 || (userType is not null && (uint)userType.Value > 2))
            throw new ArgumentOutOfRangeException(nameof(options));
        if (magnification is double zoom && (!double.IsFinite(zoom) || zoom < 0))
            throw new ArgumentOutOfRangeException(nameof(options));
        if (language is not null) budget.Text(language, true, "options");
        if (userName is not null) budget.Text(userName, false, "options");
        if (configurationId is not null) budget.Text(configurationId, true, "options");
        if (mode == PdfOptionalContentEvaluationMode.Initial &&
            (magnification is not null || language is not null || userType is not null || userName is not null))
            throw new ArgumentException("Initial evaluation does not consume environment facts.", nameof(options));
        if (previous is not null && !ReferenceEquals(previous.IdentityToken, evaluationIdentity))
            throw new ArgumentException("The previous state belongs to another graph version.", nameof(options));
        if (overrides is null) throw new ArgumentException("Overrides must be nonnull.", nameof(options));
        if (previous is not null) AccountEvaluationState(previous, budget);

        var overrideCount = overrides.Count;
        // Caller entries stay alive while the detached candidate is created.
        budget.Array(overrideCount, 40);
        budget.Array(overrideCount, 8);
        var manual = new PdfOptionalContentOverride[overrideCount];
        for (var i = 0; i < overrideCount; i++)
        {
            budget.Work();
            var item = overrides[i];
            if (item is null) throw new ArgumentException("An override is null.", nameof(options));
            budget.Text(item.GroupId, true, "options");
            for (var j = 0; j < i; j++)
                if (budget.Equal(item.GroupId, manual[j].GroupId))
                    throw new ArgumentException("Duplicate group overrides are ambiguous.", nameof(options));
            budget.Storage(32);
            manual[i] = new PdfOptionalContentOverride(item.GroupId, item.Enabled);
        }
        var frames = ValidateEvaluationGraph(budget);
        for (var i = 0; i < manual.Length; i++)
        {
            budget.Work();
            if (FindGroup(manual[i].GroupId, budget) < 0)
                throw new ArgumentException("Unknown override group identity.", nameof(options));
        }
        PdfOptionalContentConfiguration? configuration = DefaultConfiguration;
        if (configurationId is not null && !budget.Equal(configurationId, configuration.Id))
        {
            configuration = null;
            for (var i = 0; i < Configurations.Count; i++)
            {
                budget.Work();
                if (!budget.Equal(configurationId, Configurations[i].Id)) continue;
                configuration = Configurations[i]; break;
            }
            if (configuration is null) throw new ArgumentException("Unknown configuration identity.", nameof(options));
        }
        if (ReferenceEquals(configuration, DefaultConfiguration) &&
            configuration.BaseState == PdfOptionalContentBaseState.Unchanged) throw budget.Unsupported();
        for (var i = 0; i < configuration.OnGroupIds.Count; i++)
            for (var j = 0; j < configuration.OffGroupIds.Count; j++)
            {
                budget.Work();
                if (budget.Equal(configuration.OnGroupIds[i], configuration.OffGroupIds[j])) throw budget.Unsupported();
            }
        var groupCount = Groups.Count;
        budget.Array(groupCount, 1); var values = new bool[groupCount];
        budget.Array(groupCount, 1); var participating = new bool[groupCount];
        budget.Array(groupCount, 1); var recommended = new bool[groupCount];
        budget.Array(groupCount, 1); var recommendations = new bool[groupCount];
        if (configuration.BaseState == PdfOptionalContentBaseState.Unchanged && previous is null)
            throw new ArgumentException("An unchanged base requires a previous state.", nameof(options));
        for (var i = 0; i < groupCount; i++)
        {
            budget.Work();
            values[i] = configuration.BaseState == PdfOptionalContentBaseState.Unchanged
                ? previous!.GroupStates[i].Enabled : configuration.BaseState == PdfOptionalContentBaseState.On;
            participating[i] = Participates(Groups[i], configuration, budget);
        }
        SetConfiguredStates(configuration.OnGroupIds, true, values, budget);
        SetConfiguredStates(configuration.OffGroupIds, false, values, budget);
        if (mode == PdfOptionalContentEvaluationMode.Interactive)
            ApplyUsage(configuration, @event, magnification, language, userType, userName,
                participating, values, recommended, recommendations, budget);
        for (var i = 0; i < manual.Length; i++)
        {
            budget.Work();
            var index = FindGroup(manual[i].GroupId, budget);
            if (index < 0) throw new ArgumentException("Unknown override group identity.", nameof(options));
            values[index] = manual[i].Enabled;
        }
        var recommendationCount = 0;
        for (var i = 0; i < groupCount; i++) { budget.Work(); if (recommended[i]) recommendationCount++; }
        budget.Array(groupCount, 8); var final = new PdfOptionalContentOverride[groupCount];
        budget.Array(recommendationCount, 8); var automatic = new PdfOptionalContentOverride[recommendationCount];
        var automaticIndex = 0;
        for (var i = 0; i < groupCount; i++)
        {
            budget.Work(); budget.Storage(32);
            final[i] = new PdfOptionalContentOverride(Groups[i].Id, values[i]);
            if (!recommended[i]) continue;
            budget.Storage(32);
            automatic[automaticIndex++] = new PdfOptionalContentOverride(Groups[i].Id, recommendations[i]);
        }
        budget.Array(configuration.Intents.Count, 8);
        var intents = new string[configuration.Intents.Count];
        for (var i = 0; i < intents.Length; i++) { budget.Work(); intents[i] = configuration.Intents[i]; }
        budget.Storage(256); budget.Work();
        // frames and all working arrays remain accounted through publication.
        _ = frames;
        return new PdfOptionalContentState(evaluationIdentity, configuration.Id, mode, @event,
            intents, final, manual, automatic, maxWork, maxStorage, deadline);
    }

    /// <summary>Resolves a group or membership using a state from this exact graph version.</summary>
    public bool IsVisible(string membershipId, PdfOptionalContentState state,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (state is null) throw new ArgumentNullException(nameof(state));
        if (!ReferenceEquals(state.IdentityToken, evaluationIdentity))
            throw new ArgumentException("The state belongs to another graph version.", nameof(state));
        if (state.MaxAccountedStorageBytes < 192)
            throw new PdfException("ResourceLimitExceeded", "IsVisible", "MaxAccountedStorageBytes", "PDF-080");
        var budget = new EvaluationBudget(this, "IsVisible", state.MaxWork,
            state.MaxAccountedStorageBytes, state.Deadline, Stopwatch.GetTimestamp(), cancellationToken);
        return IsVisibleCore(membershipId, state, budget);
    }

    private bool IsVisibleCore(string membershipId, PdfOptionalContentState state, EvaluationBudget budget)
    {
        budget.Storage(192); budget.Text(membershipId, true, nameof(membershipId));
        AccountEvaluationState(state, budget);
        var frames = ValidateEvaluationGraph(budget);
        var group = FindGroup(membershipId, budget);
        if (group >= 0)
            return Participates(Groups[group], state.Intents, budget) ? state.GroupStates[group].Enabled : true;
        for (var i = 0; i < Memberships.Count; i++)
        {
            budget.Work();
            var membership = Memberships[i];
            if (!budget.Equal(membershipId, membership.Id)) continue;
            if (membership.Expression is not null)
            {
                var result = EvaluateExpression(membership.Expression, state, frames, budget);
                return result != EvaluationValue.Off;
            }
            var any = false;
            var anyOn = false;
            var anyOff = false;
            for (var j = 0; j < membership.GroupIds.Count; j++)
            {
                budget.Work();
                var index = FindGroup(membership.GroupIds[j], budget);
                if (!Participates(Groups[index], state.Intents, budget)) continue;
                any = true;
                if (state.GroupStates[index].Enabled) anyOn = true; else anyOff = true;
            }
            if (!any) return true;
            return membership.Policy switch
            {
                PdfOptionalContentPolicy.AnyOn => anyOn,
                PdfOptionalContentPolicy.AllOn => !anyOff,
                PdfOptionalContentPolicy.AnyOff => anyOff,
                PdfOptionalContentPolicy.AllOff => !anyOn,
                _ => throw InvalidEvaluationGraph()
            };
        }
        throw new ArgumentException("Unknown optional-content identity.", nameof(membershipId));
    }

    private int FindGroup(string id, EvaluationBudget budget)
    {
        for (var i = 0; i < Groups.Count; i++)
        { budget.Work(); if (budget.Equal(id, Groups[i].Id)) return i; }
        return -1;
    }

    private void SetConfiguredStates(IReadOnlyList<string> ids, bool value, bool[] states, EvaluationBudget budget)
    {
        for (var i = 0; i < ids.Count; i++) { budget.Work(); states[FindGroup(ids[i], budget)] = value; }
    }

    private static bool Participates(PdfOptionalContentGroup group,
        PdfOptionalContentConfiguration configuration, EvaluationBudget budget) => Participates(group, configuration.Intents, budget);

    private static bool Participates(PdfOptionalContentGroup group, IReadOnlyList<string> intents, EvaluationBudget budget)
    {
        for (var i = 0; i < intents.Count; i++)
        {
            budget.Work();
            if (budget.Equal(intents[i], "All")) return true;
            for (var j = 0; j < group.Intents.Count; j++)
            { budget.Work(); if (budget.Equal(intents[i], group.Intents[j])) return true; }
        }
        return false;
    }

    private static void AccountEvaluationState(PdfOptionalContentState state, EvaluationBudget budget)
    {
        budget.Storage(256);
        budget.Text(state.ConfigurationId, true, "state");
        budget.Array(state.Intents.Count, 8);
        for (var i = 0; i < state.Intents.Count; i++) { budget.Work(); budget.Text(state.Intents[i], true, "state"); }
        AccountList(state.GroupStates, budget); AccountList(state.ManualOverrides, budget); AccountList(state.Recommendations, budget);

        static void AccountList(IReadOnlyList<PdfOptionalContentOverride> list, EvaluationBudget budget)
        {
            budget.Array(list.Count, 40);
            for (var i = 0; i < list.Count; i++) { budget.Work(); budget.Text(list[i].GroupId, true, "state"); }
        }
    }

    private sealed class EvaluationBudget
    {
        private readonly PdfOptionalContent graph;
        private readonly string operation;
        private readonly long maxWork, maxStorage, started;
        private readonly TimeSpan deadline;
        private readonly CancellationToken token;
        private long work, storage, textBytes, nodes;
        internal (long Nodes, long TextBytes) GraphFacts => (nodes, textBytes);
        private EvaluationNodeSet? graphTexts;
        private readonly Action<long>? ownerWork, ownerStorage;
        private readonly Action? ownerCheck;
        internal EvaluationBudget(PdfOptionalContent graph, string operation, long maxWork,
            long maxStorage, TimeSpan deadline, long started, CancellationToken token)
        { this.graph = graph; this.operation = operation; this.maxWork = maxWork; this.maxStorage = maxStorage; this.deadline = deadline; this.started = started; this.token = token; }
        internal EvaluationBudget(PdfOptionalContent graph, string operation, Action<long> work,
            Action<long> storage, Action check, long maxWork = long.MaxValue,
            long maxStorage = long.MaxValue, TimeSpan? deadline = null)
        {
            this.graph = graph; this.operation = operation;
            this.maxWork = maxWork; this.maxStorage = maxStorage;
            this.deadline = deadline ?? TimeSpan.MaxValue; started = Stopwatch.GetTimestamp();
            ownerWork = work; ownerStorage = storage; ownerCheck = check;
        }
        internal void Work(long count = 1)
        {
            if (ownerCheck is not null) ownerCheck();
            else token.ThrowIfCancellationRequested();
            if (deadline != TimeSpan.MaxValue && Stopwatch.GetElapsedTime(started) > deadline) throw Limit("Deadline");
            if (count < 0 || count > maxWork - work) throw Limit("MaxWork");
            ownerWork?.Invoke(count);
            work += count;
        }
        internal void Storage(long count)
        {
            Work();
            if (count < 0 || count > maxStorage - storage) throw Limit("MaxAccountedStorageBytes");
            ownerStorage?.Invoke(count);
            storage += count;
        }
        internal void Release(long count) { ownerStorage?.Invoke(-count); storage -= count; }
        internal void ReleaseOwnerWorkspace(long retainedStorage = 0)
        {
            graphTexts?.Clear(); graphTexts = null;
            long amount = storage;
            if (retainedStorage < 0 || retainedStorage > amount)
                throw new InvalidOperationException("Invalid retained evaluation storage.");
            storage = 0; ownerStorage?.Invoke(retainedStorage - amount);
        }
        internal void Array(int count, int elementBytes)
        {
            Work();
            if (count < 0 || count > System.Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            Storage(48L + (long)count * elementBytes);
        }
        internal void Node(long count = 1)
        {
            Work();
            if (count < 0 || count > graph.evaluationMaxNodes - nodes) throw Limit("MaxOptionalContentNodes");
            nodes += count;
        }
        internal void CheckCount(int count, int max, string limit)
        { Work(); if (count < 0 || count > max) throw Limit(limit); }
        internal void Depth(long depth)
        { Work(); if (depth > graph.evaluationMaxDepth) throw Limit("MaxOptionalContentDepth"); }
        internal bool Equal(string? a, string? b)
        {
            Work();
            if (a is null || b is null) return a is null && b is null;
            if (a.Length != b.Length) return false;
            for (var i = 0; i < a.Length; i++) { Work(); if (a[i] != b[i]) return false; }
            return true;
        }
        internal void Text(string? value, bool nonempty, string parameter, bool graphText = false)
        {
            Work();
            if (value is null || (nonempty && value.Length == 0)) throw InvalidText(parameter);
            if (graphText)
            {
                if (graphTexts is null) { Storage(48); graphTexts = new EvaluationNodeSet(this); }
                if (graphTexts.Height(value) != 0) return;
            }
            Storage(32L + 2L * value.Length);
            long bytes = 0;
            for (var i = 0; i < value.Length; i++)
            {
                Work(); var c = value[i];
                if (char.IsHighSurrogate(c))
                {
                    Work();
                    if (++i >= value.Length || !char.IsLowSurrogate(value[i])) throw InvalidText(parameter);
                    bytes += 4;
                }
                else if (char.IsLowSurrogate(c)) throw InvalidText(parameter);
                else bytes += c < 0x80 ? 1 : c < 0x800 ? 2 : 3;
            }
            if (!graphText) return;
            if (bytes > graph.evaluationMaxTextBytes - textBytes) throw Limit("MaxOptionalContentTextBytes");
            textBytes += bytes;
            graphTexts!.Add(value, 1);
        }
        internal PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-023");
        internal PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
        private static Exception InvalidText(string parameter) => parameter.Length == 0 ?
            InvalidEvaluationGraph() : new ArgumentException("Invalid optional-content text.", parameter);
    }
}
