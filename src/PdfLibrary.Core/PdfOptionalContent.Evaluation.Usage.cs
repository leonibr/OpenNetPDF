namespace PdfLibrary;

public sealed partial class PdfOptionalContent
{
    private void ApplyUsage(PdfOptionalContentConfiguration configuration, PdfOptionalContentEvent @event,
        double? magnification, string? language, PdfOptionalContentUserType? userType, string? userName,
        bool[] participating, bool[] values, bool[] recommended, bool[] recommendations,
        EvaluationBudget budget)
    {
        for (var applicationIndex = 0; applicationIndex < configuration.UsageApplications.Count; applicationIndex++)
        {
            budget.Work();
            var application = configuration.UsageApplications[applicationIndex];
            if (application.Event != @event) continue;
            var hasTarget = false;
            for (var j = 0; j < application.GroupIds.Count; j++)
            {
                budget.Work();
                if (participating[FindGroup(application.GroupIds[j], budget)]) hasTarget = true;
            }
            if (!hasTarget) continue;
            if (application.HasUnknownSourceCategories) throw budget.Unsupported();
            for (var categoryIndex = 0; categoryIndex < application.Categories.Count; categoryIndex++)
            {
                budget.Work();
                var category = application.Categories[categoryIndex];
                var anyExactLanguage = false;
                if (category == PdfOptionalContentUsageCategory.Language)
                {
                    // Exact language matches take precedence across this application's
                    // participating targets, before any preferred partial match is used.
                    for (var j = 0; j < application.GroupIds.Count; j++)
                    {
                        budget.Work();
                        var index = FindGroup(application.GroupIds[j], budget);
                        if (!participating[index] || Groups[index].Usage?.Language is not string declared) continue;
                        if (language is null) throw MissingEvaluationFact();
                        if (LanguageEquals(declared, language, budget)) anyExactLanguage = true;
                    }
                }
                for (var j = 0; j < application.GroupIds.Count; j++)
                {
                    budget.Work();
                    var index = FindGroup(application.GroupIds[j], budget);
                    if (!participating[index]) continue;
                    var usage = Groups[index].Usage;
                    if (usage is null) continue;
                    bool? recommendation = category switch
                    {
                        PdfOptionalContentUsageCategory.View => usage.ViewState,
                        PdfOptionalContentUsageCategory.Print => usage.PrintState,
                        PdfOptionalContentUsageCategory.Export => usage.ExportState,
                        PdfOptionalContentUsageCategory.Zoom => ZoomRecommendation(usage, magnification),
                        PdfOptionalContentUsageCategory.User => UserRecommendation(usage, userType, userName, budget),
                        PdfOptionalContentUsageCategory.Language => LanguageRecommendation(usage, language, anyExactLanguage, budget),
                        _ => throw InvalidEvaluationGraph()
                    };
                    if (recommendation is not bool value) continue;
                    recommendations[index] = !recommended[index] ? value : recommendations[index] && value;
                    recommended[index] = true;
                }
            }
        }
        for (var i = 0; i < values.Length; i++)
        { budget.Work(); if (recommended[i]) values[i] = recommendations[i]; }
    }

    private static bool? ZoomRecommendation(PdfOptionalContentUsage usage, double? magnification)
    {
        if (usage.MinimumZoom is null && usage.MaximumZoom is null) return null;
        if (magnification is not double value) throw MissingEvaluationFact();
        return value >= (usage.MinimumZoom ?? 0) && (usage.MaximumZoom is not double max || value < max);
    }

    private static bool? UserRecommendation(PdfOptionalContentUsage usage,
        PdfOptionalContentUserType? userType, string? userName, EvaluationBudget budget)
    {
        if (usage.UserType is null) return null;
        if (userType is null || userName is null) throw MissingEvaluationFact();
        if (usage.UserType != userType) return false;
        for (var i = 0; i < usage.UserNames.Count; i++)
        { budget.Work(); if (budget.Equal(usage.UserNames[i], userName)) return true; }
        return false;
    }

    private static bool? LanguageRecommendation(PdfOptionalContentUsage usage, string? language,
        bool anyExact, EvaluationBudget budget)
    {
        if (usage.Language is not string declared) return null;
        if (language is null) throw MissingEvaluationFact();
        if (anyExact) return LanguageEquals(declared, language, budget);
        return usage.PreferredLanguage && LanguagePartialMatch(declared, language, budget);
    }

    private static ArgumentException MissingEvaluationFact() =>
        new("The applicable usage category requires an explicit environment fact.", "options");

    private static bool LanguageEquals(string a, string b, EvaluationBudget budget)
    {
        budget.Work();
        if (a.Length != b.Length) return false;
        return CompareLanguagePrefix(a, b, a.Length, budget);
    }

    private static bool LanguagePartialMatch(string a, string b, EvaluationBudget budget)
    {
        // A partial language identifier compares its primary subtag, never a substring.
        var aLength = 0;
        while (aLength < a.Length) { budget.Work(); if (a[aLength] == '-') break; aLength++; }
        var bLength = 0;
        while (bLength < b.Length) { budget.Work(); if (b[bLength] == '-') break; bLength++; }
        budget.Work();
        if (aLength == 0 || aLength != bLength) return false;
        return CompareLanguagePrefix(a, b, aLength, budget);
    }

    private static bool CompareLanguagePrefix(string a, string b, int length, EvaluationBudget budget)
    {
        for (var offset = 0; offset < length;)
        {
            budget.Work();
            var count = Math.Min(1024, length - offset);
            // Keep supplementary Unicode scalars together for ordinal case folding.
            if (offset + count < length && char.IsHighSurrogate(a[offset + count - 1])) count--;
            budget.Work(count);
            if (!a.AsSpan(offset, count).Equals(b.AsSpan(offset, count), StringComparison.OrdinalIgnoreCase)) return false;
            offset += count;
        }
        return true;
    }

    private enum EvaluationValue { Ignored, Off, On }

    // The graph has already been admitted, but every actual expression visit and
    // comparison still consumes the operation budget. No recursive evaluator/cache.
    private EvaluationValue EvaluateExpression(PdfOptionalContentExpression expression,
        PdfOptionalContentState state, EvaluationFrame[] frames, EvaluationBudget budget)
    {
        var depth = 1;
        budget.Depth(depth);
        frames[0] = new EvaluationFrame { Node = expression };
        EvaluationValue completed = EvaluationValue.Ignored;
        var haveCompleted = false;
        while (depth > 0)
        {
            budget.Work();
            ref var frame = ref frames[depth - 1];
            if (haveCompleted)
            {
                haveCompleted = false;
                if (completed != EvaluationValue.Ignored)
                {
                    var value = completed == EvaluationValue.On;
                    if (!frame.HasValue) { frame.HasValue = true; frame.Value = value; }
                    else if (frame.Node is PdfOptionalContentAnd) frame.Value &= value;
                    else if (frame.Node is PdfOptionalContentOr) frame.Value |= value;
                }
            }
            if (frame.Node is PdfOptionalContentGroupExpression group)
            {
                var index = FindGroup(group.GroupId, budget);
                completed = !Participates(Groups[index], state.Intents, budget) ? EvaluationValue.Ignored :
                    state.GroupStates[index].Enabled ? EvaluationValue.On : EvaluationValue.Off;
                frame = default; depth--; haveCompleted = true; continue;
            }
            var count = frame.Node switch
            {
                PdfOptionalContentNot => 1,
                PdfOptionalContentAnd conjunction => conjunction.Operands.Count,
                PdfOptionalContentOr disjunction => disjunction.Operands.Count,
                _ => throw InvalidEvaluationGraph()
            };
            if (frame.Index == count)
            {
                completed = !frame.HasValue ? EvaluationValue.Ignored :
                    (frame.Node is PdfOptionalContentNot ? !frame.Value : frame.Value) ? EvaluationValue.On : EvaluationValue.Off;
                frame = default; depth--; haveCompleted = true; continue;
            }
            var child = frame.Node switch
            {
                PdfOptionalContentNot negation => negation.Operand,
                PdfOptionalContentAnd conjunction => conjunction.Operands[frame.Index],
                PdfOptionalContentOr disjunction => disjunction.Operands[frame.Index],
                _ => throw InvalidEvaluationGraph()
            };
            frame.Index++;
            budget.Depth(depth + 1);
            frames[depth++] = new EvaluationFrame { Node = child };
        }
        return completed;
    }
}
