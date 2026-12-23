namespace PdfLibrary;

internal sealed class PdfStructureInspectionAccumulator(int maximumIssues)
{
    private readonly record struct ContentIssue(PdfStructureInspectionIssue Issue, int Phase, int Owner,
        int Order, int CodeOrder);
    private readonly record struct ParentTreeIssue(PdfStructureInspectionIssue Issue, int Key, int Index, int CodeOrder);
    private readonly List<PdfStructureInspectionIssue> issues = new();
    private readonly List<ContentIssue> contentIssues = new();
    private readonly List<ParentTreeIssue> parentTreeIssues = new();
    internal int MaximumIssues { get; } = maximumIssues;
    internal long TotalIssueCount { get; private set; }
    internal bool HasIssues => TotalIssueCount != 0;
    internal bool IsTruncated => TotalIssueCount > issues.Count + parentTreeIssues.Count + contentIssues.Count;
    internal IReadOnlyList<PdfStructureInspectionIssue> Issues => issues;
    internal IReadOnlyList<PdfStructureInspectionIssue>? FrozenIssues { get; private set; }

    internal IReadOnlyList<PdfStructureInspectionIssue> Freeze(ReaderBudget budget)
    {
        int retained = issues.Count + parentTreeIssues.Count + contentIssues.Count;
        if (retained == 0) return FrozenIssues = Array.Empty<PdfStructureInspectionIssue>();
        budget.Work(retained);
        budget.Storage(64L + 48L * retained);
        budget.Check();
        var frozen = new PdfStructureInspectionIssue[retained];
        int at = 0;
        for (int i = 0; i < contentIssues.Count; i++) frozen[at++] = contentIssues[i].Issue;
        for (int i = 0; i < parentTreeIssues.Count; i++) frozen[at++] = parentTreeIssues[i].Issue;
        for (int i = 0; i < issues.Count; i++) frozen[at++] = issues[i];
        return FrozenIssues = Array.AsReadOnly(frozen);
    }

    internal void AddContent(BlankPageParser.StructureContext context, PdfStructureInspectionFinding finding,
        int phase, int owner, int order)
    {
        context.Work();
        TotalIssueCount = checked(TotalIssueCount + 1);
        int at = 0;
        while (at < contentIssues.Count)
        {
            context.Work();
            var current = contentIssues[at];
            int compare = phase.CompareTo(current.Phase);
            if (compare == 0) compare = owner.CompareTo(current.Owner);
            if (compare == 0) compare = order.CompareTo(current.Order);
            if (compare == 0) compare = ((int)finding.Code).CompareTo(current.CodeOrder);
            if (compare < 0) break;
            at++;
        }
        if (at >= MaximumIssues) return;
        if (contentIssues.Count == MaximumIssues)
        {
            context.Reserve(48);
            for (int i = contentIssues.Count - 1; i > at; i--)
            {
                context.Work();
                contentIssues[i] = contentIssues[i - 1];
            }
            contentIssues[at] = new ContentIssue(ToIssue(context, finding), phase, owner, order, (int)finding.Code);
            context.Release(48);
            return;
        }
        if (contentIssues.Count == contentIssues.Capacity)
        {
            int capacity = (int)Math.Min(MaximumIssues, Math.Max(4L, 2L * contentIssues.Capacity));
            context.Reserve(64L + 48L * capacity);
            contentIssues.Capacity = capacity;
        }
        context.Reserve(48);
        context.Work(contentIssues.Count - at);
        contentIssues.Insert(at, new ContentIssue(ToIssue(context, finding), phase, owner, order, (int)finding.Code));
        TrimToMaximum(context);
    }

    internal void Add(BlankPageParser.StructureContext context, PdfStructureInspectionFinding finding)
    {
        context.Work();
        TotalIssueCount = checked(TotalIssueCount + 1);
        if (issues.Count + parentTreeIssues.Count + contentIssues.Count >= MaximumIssues) return;
        if (issues.Count == issues.Capacity)
        {
            int capacity = (int)Math.Min(MaximumIssues, Math.Max(4L, 2L * issues.Capacity));
            context.Reserve(64L + 48L * capacity);
            issues.Capacity = capacity;
        }
        context.Reserve(48);
        issues.Add(new PdfStructureInspectionIssue(
            finding.Code.ToString(), context.Origin, finding.PageIndex,
            finding.MarkedContentId, finding.ExpectedElementIndex, finding.ActualElementIndex,
            finding.StructureParentElementIndex, finding.StructureChildIndex, finding.StreamIndex));
    }

    internal void AddParentTree(BlankPageParser.StructureContext context, PdfStructureInspectionFinding finding,
        int key, int index)
    {
        context.Work();
        TotalIssueCount = checked(TotalIssueCount + 1);
        int at = 0;
        while (at < parentTreeIssues.Count)
        {
            context.Work();
            var current = parentTreeIssues[at];
            int order = key.CompareTo(current.Key);
            if (order == 0) order = index.CompareTo(current.Index);
            if (order == 0) order = ((int)finding.Code).CompareTo(current.CodeOrder);
            if (order < 0) break;
            at++;
        }
        int parentTreeCapacity = MaximumIssues - contentIssues.Count;
        if (parentTreeCapacity <= 0 || at >= parentTreeCapacity) return;

        if (parentTreeIssues.Count < parentTreeCapacity)
        {
            if (parentTreeIssues.Count == parentTreeIssues.Capacity)
            {
                int capacity = (int)Math.Min(parentTreeCapacity, Math.Max(4L, 2L * parentTreeIssues.Capacity));
                context.Reserve(64L + 48L * capacity);
                parentTreeIssues.Capacity = capacity;
            }
            context.Reserve(48);
            context.Work(parentTreeIssues.Count - at);
            parentTreeIssues.Insert(at, new ParentTreeIssue(ToIssue(context, finding), key, index, (int)finding.Code));
            TrimToMaximum(context);
            return;
        }

        if (parentTreeIssues.Count == parentTreeCapacity)
        {
            context.Reserve(48);
            for (int i = parentTreeIssues.Count - 1; i > at; i--)
            {
                context.Work();
                parentTreeIssues[i] = parentTreeIssues[i - 1];
            }
            parentTreeIssues[at] = new ParentTreeIssue(ToIssue(context, finding), key, index, (int)finding.Code);
            context.Release(48);
        }
    }

    private void TrimToMaximum(BlankPageParser.StructureContext context)
    {
        while (contentIssues.Count + parentTreeIssues.Count + issues.Count > MaximumIssues)
        {
            if (issues.Count != 0) issues.RemoveAt(issues.Count - 1);
            else if (parentTreeIssues.Count != 0) parentTreeIssues.RemoveAt(parentTreeIssues.Count - 1);
            else contentIssues.RemoveAt(contentIssues.Count - 1);
            context.Release(48);
        }
    }

    private static PdfStructureInspectionIssue ToIssue(BlankPageParser.StructureContext context,
        PdfStructureInspectionFinding finding)
        => new(finding.Code.ToString(), context.Origin, finding.PageIndex, finding.MarkedContentId,
            finding.ExpectedElementIndex, finding.ActualElementIndex,
            finding.StructureParentElementIndex, finding.StructureChildIndex, finding.StreamIndex);
}

/// <summary>A value-safe source-structure inspection issue with bounded diagnostic indices.</summary>
public sealed class PdfStructureInspectionIssue
{
    /// <summary>Fixed parser-inspection finding code.</summary>
    public string Code { get; }
    /// <summary>Parser source offset when available.</summary>
    public long? SourceOffset { get; }
    /// <summary>Zero-based page index for a diagnosed page-content association finding; otherwise null.</summary>
    public int? PageIndex { get; }
    /// <summary>Validated MCID for a diagnosed page or ordinary Form-stream content finding; otherwise null.</summary>
    public int? MarkedContentId { get; }
    /// <summary>Snapshot-local preorder element index supplied by a fixed finding; otherwise null.</summary>
    public int? ExpectedElementIndex { get; }
    /// <summary>Snapshot-local preorder index referenced by a fixed tree-mapping finding; otherwise null.</summary>
    public int? ActualElementIndex { get; }
    /// <summary>Snapshot-local owner of a diagnosed structure child sequence, or null for the root sequence.</summary>
    public int? StructureParentElementIndex { get; }
    /// <summary>Zero-based ordinal of a diagnosed child within its structure sequence.</summary>
    public int? StructureChildIndex { get; }
    /// <summary>Snapshot-local source-structure stream index for a diagnosed Form-stream finding; otherwise null.</summary>
    public int? StreamIndex { get; }

    internal PdfStructureInspectionIssue(string code, long? sourceOffset, int? pageIndex = null, int? markedContentId = null,
        int? expectedElementIndex = null, int? actualElementIndex = null,
        int? structureParentElementIndex = null, int? structureChildIndex = null, int? streamIndex = null)
    {
        Code = code; SourceOffset = sourceOffset; PageIndex = pageIndex; MarkedContentId = markedContentId;
        ExpectedElementIndex = expectedElementIndex; ActualElementIndex = actualElementIndex;
        StructureParentElementIndex = structureParentElementIndex; StructureChildIndex = structureChildIndex;
        StreamIndex = streamIndex;
    }
}

/// <summary>Supported, absent, or refused source structure; absence is not a completeness claim.</summary>
public sealed class PdfStructureInspectionResult
{
    public PdfStructure? Structure { get; }
    public IReadOnlyList<PdfStructureInspectionIssue> Issues { get; }
    public long TotalIssueCount { get; }
    public bool IsTruncated { get; }
    public PdfStructureInspectionIssue? Issue => Issues.Count == 0 ? null : Issues[0];

    internal PdfStructureInspectionResult(PdfStructure? structure, IReadOnlyList<PdfStructureInspectionIssue> issues,
        long totalIssueCount = 0, bool isTruncated = false)
    {
        Structure = totalIssueCount == 0 ? structure : null;
        Issues = issues;
        TotalIssueCount = totalIssueCount;
        IsTruncated = isTruncated;
    }
}
