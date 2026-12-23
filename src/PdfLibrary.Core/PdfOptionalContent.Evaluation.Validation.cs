using System.Runtime.CompilerServices;

namespace PdfLibrary;

public sealed partial class PdfOptionalContent
{
    private struct EvaluationFrame
    {
        internal object? Node;
        internal int Index, Count, Height;
        internal bool HasValue, Value;
    }

    private EvaluationFrame[] ValidateEvaluationGraph(EvaluationBudget budget)
    {
        budget.CheckCount(Groups.Count, evaluationMaxGroups, "MaxOptionalContentGroups");
        budget.CheckCount(Memberships.Count, evaluationMaxMemberships, "MaxOptionalContentMemberships");
        budget.CheckCount(Configurations.Count, evaluationMaxConfigurations - 1, "MaxOptionalContentConfigurations");
        budget.Storage(128); budget.Array(Groups.Count, 8); budget.Array(Memberships.Count, 8);
        budget.Array(Configurations.Count, 8);
        budget.Array(evaluationMaxDepth, 32);
        var frames = new EvaluationFrame[evaluationMaxDepth];
        budget.Storage(48);
        var completed = new EvaluationNodeSet(budget);
        for (var i = 0; i < Groups.Count; i++)
        {
            budget.Work(); budget.Node(); budget.Storage(64);
            var group = Groups[i];
            if (group is null) throw InvalidEvaluationGraph();
            GraphText(group.Id, true, budget); GraphText(group.Name, false, budget);
            for (var j = 0; j < i; j++)
                if (budget.Equal(group.Id, Groups[j].Id)) throw InvalidEvaluationGraph();
            ValidateIntents(group.Intents, false, budget);
            if (group.Usage is not null && completed.Height(group.Usage) == 0)
            { ValidateUsage(group.Usage, budget); completed.Add(group.Usage, 1); }
        }
        for (var i = 0; i < Memberships.Count; i++)
        {
            budget.Work(); budget.Node(); budget.Storage(64);
            var membership = Memberships[i];
            if (membership is null) throw InvalidEvaluationGraph();
            GraphText(membership.Id, true, budget);
            if (FindGroup(membership.Id, budget) >= 0) throw InvalidEvaluationGraph();
            for (var j = 0; j < i; j++)
                if (budget.Equal(membership.Id, Memberships[j].Id)) throw InvalidEvaluationGraph();
            if ((uint)membership.Policy > 3) throw InvalidEvaluationGraph();
            ValidateGroupIds(membership.GroupIds, budget);
            if (membership.Expression is not null)
                ValidateEvaluationTree(membership.Expression, false, frames, completed, budget);
        }
        ValidateConfiguration(DefaultConfiguration, frames, completed, budget);
        for (var i = 0; i < Configurations.Count; i++)
        {
            budget.Work();
            var configuration = Configurations[i];
            if (configuration is null) throw InvalidEvaluationGraph();
            if (budget.Equal(configuration.Id, DefaultConfiguration.Id)) throw InvalidEvaluationGraph();
            for (var j = 0; j < i; j++)
                if (budget.Equal(configuration.Id, Configurations[j].Id)) throw InvalidEvaluationGraph();
            ValidateConfiguration(configuration, frames, completed, budget);
        }
        return frames;
    }

    private void ValidateConfiguration(PdfOptionalContentConfiguration configuration,
        EvaluationFrame[] frames, EvaluationNodeSet completed, EvaluationBudget budget)
    {
        budget.Work(); budget.Node(); budget.Storage(160);
        if (configuration is null) throw InvalidEvaluationGraph();
        GraphText(configuration.Id, true, budget);
        if (configuration.Name is not null) GraphText(configuration.Name, false, budget);
        if (configuration.Creator is not null) GraphText(configuration.Creator, false, budget);
        if ((uint)configuration.BaseState > 2 || (uint)configuration.ListMode > 1) throw InvalidEvaluationGraph();
        ValidateGroupIds(configuration.OnGroupIds, budget); ValidateGroupIds(configuration.OffGroupIds, budget);
        ValidateGroupIds(configuration.LockedGroupIds, budget); ValidateIntents(configuration.Intents, true, budget);
        budget.Array(configuration.RadioButtonGroups.Count, 8); budget.Node(configuration.RadioButtonGroups.Count);
        for (var i = 0; i < configuration.RadioButtonGroups.Count; i++)
        { budget.Work(); ValidateGroupIds(configuration.RadioButtonGroups[i], budget); }
        budget.Array(configuration.Order.Count, 8); budget.Node(configuration.Order.Count);
        for (var i = 0; i < configuration.Order.Count; i++)
        { budget.Work(); ValidateEvaluationTree(configuration.Order[i], true, frames, completed, budget); }
        budget.Array(configuration.UsageApplications.Count, 8); budget.Node(configuration.UsageApplications.Count);
        for (var i = 0; i < configuration.UsageApplications.Count; i++)
        {
            budget.Work();
            var application = configuration.UsageApplications[i];
            if (application is null || (uint)application.Event > 2) throw InvalidEvaluationGraph();
            if (completed.Height(application) != 0) continue;
            budget.Storage(48);
            ValidateGroupIds(application.GroupIds, budget);
            budget.Array(application.Categories.Count, 4); budget.Node(application.Categories.Count);
            for (var j = 0; j < application.Categories.Count; j++)
            { budget.Work(); if ((uint)application.Categories[j] > 5) throw InvalidEvaluationGraph(); }
            budget.Array(application.UnknownSourceCategories.Count, 8); budget.Node(application.UnknownSourceCategories.Count);
            for (var j = 0; j < application.UnknownSourceCategories.Count; j++)
            { budget.Work(); GraphName(application.UnknownSourceCategories[j], budget); }
            completed.Add(application, 1);
        }
    }

    private void ValidateGroupIds(IReadOnlyList<string> ids, EvaluationBudget budget)
    {
        if (ids is null) throw InvalidEvaluationGraph();
        budget.Array(ids.Count, 8); budget.Node(ids.Count);
        for (var i = 0; i < ids.Count; i++)
        {
            budget.Work(); GraphText(ids[i], true, budget);
            if (FindGroup(ids[i], budget) < 0) throw InvalidEvaluationGraph();
        }
    }

    private static void ValidateIntents(IReadOnlyList<string> intents, bool configuration, EvaluationBudget budget)
    {
        if (intents is null) throw InvalidEvaluationGraph();
        budget.Array(intents.Count, 8); budget.Node(intents.Count);
        for (var i = 0; i < intents.Count; i++)
        {
            budget.Work(); GraphText(intents[i], true, budget);
            if (!budget.Equal(intents[i], "View") && !budget.Equal(intents[i], "Design") &&
                !(configuration && budget.Equal(intents[i], "All"))) throw InvalidEvaluationGraph();
        }
    }

    private static void ValidateUsage(PdfOptionalContentUsage usage, EvaluationBudget budget)
    {
        budget.Node(); budget.Storage(144);
        if ((usage.Creator is null) != (usage.CreatorSubtype is null)) throw InvalidEvaluationGraph();
        if (usage.Creator is not null) GraphText(usage.Creator, false, budget);
        if (usage.CreatorSubtype is not null) GraphName(usage.CreatorSubtype, budget);
        if (usage.Language is not null) GraphText(usage.Language, true, budget);
        if (usage.PreferredLanguage && usage.Language is null) throw InvalidEvaluationGraph();
        if (usage.PrintSubtype is not null) GraphName(usage.PrintSubtype, budget);
        if (usage.MinimumZoom is double min && (!double.IsFinite(min) || min < 0)) throw InvalidEvaluationGraph();
        if (usage.MaximumZoom is double max && (!double.IsFinite(max) || max < 0)) throw InvalidEvaluationGraph();
        if (usage.UserType is not null && (uint)usage.UserType.Value > 2) throw InvalidEvaluationGraph();
        if ((usage.UserType is null) != (usage.UserNames.Count == 0)) throw InvalidEvaluationGraph();
        budget.Array(usage.UserNames.Count, 8); budget.Node(usage.UserNames.Count);
        for (var i = 0; i < usage.UserNames.Count; i++) { budget.Work(); GraphText(usage.UserNames[i], false, budget); }
        if (usage.PageElementSubtype is not null)
        {
            GraphText(usage.PageElementSubtype, true, budget);
            if (!budget.Equal(usage.PageElementSubtype, "HF") && !budget.Equal(usage.PageElementSubtype, "FG") &&
                !budget.Equal(usage.PageElementSubtype, "BG") && !budget.Equal(usage.PageElementSubtype, "L"))
                throw InvalidEvaluationGraph();
        }
    }

    private static void GraphText(string? text, bool nonempty, EvaluationBudget budget) => budget.Text(text, nonempty, "", true);

    private static void GraphName(string? value, EvaluationBudget budget)
    {
        if (value is null) throw InvalidEvaluationGraph();
        for (int i = 0; i < value.Length; i++)
        { budget.Work(); if (value[i] == 0 || value[i] > 255) throw InvalidEvaluationGraph(); }
        GraphText(value, false, budget);
    }
    private static InvalidOperationException InvalidEvaluationGraph() => new("The optional-content graph is invalid.");

    // Iterative active-path validation allows shared DAGs, but never ancestor cycles.
    private void ValidateEvaluationTree(object? root, bool order, EvaluationFrame[] frames,
        EvaluationNodeSet completed, EvaluationBudget budget)
    {
        if (root is null) throw InvalidEvaluationGraph();
        var existingHeight = completed.Height(root);
        if (existingHeight != 0) { budget.Depth(existingHeight); return; }
        var depth = 0;
        PushEvaluationValidationFrame(root, order, frames, ref depth, budget);
        while (depth != 0)
        {
            budget.Work();
            ref var frame = ref frames[depth - 1];
            if (frame.Index == frame.Count)
            {
                var height = frame.Height;
                completed.Add(frame.Node!, height); frame = default; depth--;
                if (depth != 0) frames[depth - 1].Height = Math.Max(frames[depth - 1].Height, height + 1);
                continue;
            }
            object? child = frame.Node switch
            {
                PdfOptionalContentNot negation => negation.Operand,
                PdfOptionalContentAnd conjunction => conjunction.Operands[frame.Index],
                PdfOptionalContentOr disjunction => disjunction.Operands[frame.Index],
                PdfOptionalContentOrderFolder folder => folder.Children[frame.Index],
                _ => throw InvalidEvaluationGraph()
            };
            frame.Index++;
            if (child is null) throw InvalidEvaluationGraph();
            for (var i = 0; i < depth; i++)
            { budget.Work(); if (ReferenceEquals(child, frames[i].Node)) throw InvalidEvaluationGraph(); }
            var childHeight = completed.Height(child);
            if (childHeight == 0) PushEvaluationValidationFrame(child, order, frames, ref depth, budget);
            else
            {
                budget.Depth((long)depth + childHeight);
                frames[depth - 1].Height = Math.Max(frames[depth - 1].Height, childHeight + 1);
            }
        }
    }

    private void PushEvaluationValidationFrame(object node, bool order, EvaluationFrame[] frames,
        ref int depth, EvaluationBudget budget)
    {
        budget.Depth(depth + 1); budget.Node(); budget.Storage(48);
        int count;
        if (order)
        {
            switch (node)
            {
                case PdfOptionalContentOrderGroup group:
                    GraphText(group.GroupId, true, budget);
                    if (FindGroup(group.GroupId, budget) < 0) throw InvalidEvaluationGraph();
                    count = 0; break;
                case PdfOptionalContentOrderFolder folder:
                    if (folder.Label is not null) GraphText(folder.Label, false, budget);
                    count = folder.Children.Count; budget.Array(count, 8); budget.Node(count); break;
                default: throw InvalidEvaluationGraph();
            }
        }
        else
        {
            switch (node)
            {
                case PdfOptionalContentGroupExpression group:
                    GraphText(group.GroupId, true, budget);
                    if (FindGroup(group.GroupId, budget) < 0) throw InvalidEvaluationGraph();
                    count = 0; break;
                case PdfOptionalContentNot:
                    count = 1; budget.Node(); break;
                case PdfOptionalContentAnd conjunction:
                    count = conjunction.Operands.Count;
                    if (count == 0) throw InvalidEvaluationGraph();
                    budget.Array(count, 8); budget.Node(count); break;
                case PdfOptionalContentOr disjunction:
                    count = disjunction.Operands.Count;
                    if (count == 0) throw InvalidEvaluationGraph();
                    budget.Array(count, 8); budget.Node(count); break;
                default: throw InvalidEvaluationGraph();
            }
        }
        frames[depth++] = new EvaluationFrame { Node = node, Count = count, Height = 1 };
    }

    // This small paid reference table avoids structural record hashing and recursively
    // expanding shared subexpressions. Its old and new arrays overlap only while paid.
    private sealed class EvaluationNodeSet
    {
        private readonly EvaluationBudget budget;
        private object?[] entries;
        private int[] heights;
        private int count;
        internal EvaluationNodeSet(EvaluationBudget budget)
        {
            this.budget = budget; budget.Array(32, 8); budget.Array(32, 4);
            entries = new object?[32]; heights = new int[32];
        }
        internal int Height(object item)
        {
            budget.Work();
            var index = RuntimeHelpers.GetHashCode(item) & (entries.Length - 1);
            while (true)
            {
                budget.Work(); var current = entries[index];
                if (current is null) return 0;
                if (ReferenceEquals(current, item)) return heights[index];
                index = (index + 1) & (entries.Length - 1);
            }
        }
        internal void Add(object item, int height)
        {
            budget.Work();
            if (count >= entries.Length / 2)
            {
                if (entries.Length > Array.MaxLength / 2) throw budget.Limit("MaxAccountedStorageBytes");
                var length = entries.Length * 2;
                budget.Array(length, 8); budget.Array(length, 4);
                var candidate = new object?[length]; var candidateHeights = new int[length];
                for (var i = 0; i < entries.Length; i++)
                {
                    budget.Work(); var old = entries[i];
                    if (old is null) continue;
                    var slot = RuntimeHelpers.GetHashCode(old) & (length - 1);
                    while (candidate[slot] is not null) { budget.Work(); slot = (slot + 1) & (length - 1); }
                    candidate[slot] = old; candidateHeights[slot] = heights[i];
                }
                var released = 96L + entries.Length * 12L;
                entries = candidate; heights = candidateHeights; budget.Release(released);
            }
            var index = RuntimeHelpers.GetHashCode(item) & (entries.Length - 1);
            while (entries[index] is not null)
            {
                budget.Work();
                if (ReferenceEquals(entries[index], item)) return;
                index = (index + 1) & (entries.Length - 1);
            }
            budget.Work(); entries[index] = item; heights[index] = height; count++;
        }
        internal void Clear()
        {
            Array.Clear(entries); Array.Clear(heights);
            entries = []; heights = []; count = 0;
        }
    }
}
