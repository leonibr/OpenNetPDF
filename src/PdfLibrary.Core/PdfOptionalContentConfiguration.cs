namespace PdfLibrary;

public enum PdfOptionalContentBaseState { On = 0, Off = 1, Unchanged = 2 }
public enum PdfOptionalContentListMode { AllPages = 0, VisiblePages = 1 }
public enum PdfOptionalContentEvent { View = 0, Print = 1, Export = 2 }
public enum PdfOptionalContentEvaluationMode { Initial = 0, Interactive = 1 }
public enum PdfOptionalContentUsageCategory { View = 0, Print = 1, Export = 2, Zoom = 3, User = 4, Language = 5 }
public enum PdfOptionalContentUserType { Individual = 0, Title = 1, Organization = 2 }

public abstract record PdfOptionalContentOrderNode
{
    private protected PdfOptionalContentOrderNode() { }
}

public sealed record PdfOptionalContentOrderGroup(string GroupId) : PdfOptionalContentOrderNode;

/// <summary>An inert UI folder; a null label preserves unlabeled nesting.</summary>
public sealed record PdfOptionalContentOrderFolder : PdfOptionalContentOrderNode
{
    public string? Label { get; }
    public IReadOnlyList<PdfOptionalContentOrderNode> Children { get; }

    public PdfOptionalContentOrderFolder(string? Label, IReadOnlyList<PdfOptionalContentOrderNode> Children)
        : this(Label, NavigationSnapshots.Copy(Children), true) { }

    internal PdfOptionalContentOrderFolder(string? label, PdfOptionalContentOrderNode[] children,
        bool ownedSnapshot)
    { Label = label; Children = Array.AsReadOnly(children); }
}

/// <summary>Detached configuration data; no viewer actions are executed.</summary>
public sealed record PdfOptionalContentConfiguration
{
    public string Id { get; }
    public string? Name { get; }
    public string? Creator { get; }
    public PdfOptionalContentBaseState BaseState { get; }
    public IReadOnlyList<string> OnGroupIds { get; }
    public IReadOnlyList<string> OffGroupIds { get; }
    public IReadOnlyList<string> Intents { get; }
    public IReadOnlyList<PdfOptionalContentUsageApplication> UsageApplications { get; }
    public IReadOnlyList<PdfOptionalContentOrderNode> Order { get; }
    public IReadOnlyList<IReadOnlyList<string>> RadioButtonGroups { get; }
    public IReadOnlyList<string> LockedGroupIds { get; }
    public PdfOptionalContentListMode ListMode { get; }

    public PdfOptionalContentConfiguration(string Id, string? Name = null,
        string? Creator = null, PdfOptionalContentBaseState BaseState = PdfOptionalContentBaseState.On,
        IReadOnlyList<string>? OnGroupIds = null, IReadOnlyList<string>? OffGroupIds = null,
        IReadOnlyList<string>? Intents = null,
        IReadOnlyList<PdfOptionalContentUsageApplication>? UsageApplications = null,
        IReadOnlyList<PdfOptionalContentOrderNode>? Order = null,
        IReadOnlyList<IReadOnlyList<string>>? RadioButtonGroups = null,
        IReadOnlyList<string>? LockedGroupIds = null,
        PdfOptionalContentListMode ListMode = PdfOptionalContentListMode.AllPages)
        : this(Id, Name, Creator, BaseState,
            OnGroupIds is null ? [] : NavigationSnapshots.Copy(OnGroupIds),
            OffGroupIds is null ? [] : NavigationSnapshots.Copy(OffGroupIds),
            Intents is null ? ["View"] : NavigationSnapshots.Copy(Intents),
            UsageApplications is null ? [] : NavigationSnapshots.Copy(UsageApplications),
            Order is null ? [] : NavigationSnapshots.Copy(Order), CopyRadioGroups(RadioButtonGroups),
            LockedGroupIds is null ? [] : NavigationSnapshots.Copy(LockedGroupIds), ListMode, true) { }

    // The caller supplies already-owned inner read-only snapshots as well as the outer array.
    internal PdfOptionalContentConfiguration(string id, string? name, string? creator,
        PdfOptionalContentBaseState baseState, string[] onGroupIds, string[] offGroupIds,
        string[] intents, PdfOptionalContentUsageApplication[] usageApplications,
        PdfOptionalContentOrderNode[] order, IReadOnlyList<string>[] radioButtonGroups,
        string[] lockedGroupIds, PdfOptionalContentListMode listMode, bool ownedSnapshot)
    {
        Id = id; Name = name; Creator = creator; BaseState = baseState;
        OnGroupIds = Array.AsReadOnly(onGroupIds); OffGroupIds = Array.AsReadOnly(offGroupIds);
        Intents = Array.AsReadOnly(intents); UsageApplications = Array.AsReadOnly(usageApplications);
        Order = Array.AsReadOnly(order); RadioButtonGroups = Array.AsReadOnly(radioButtonGroups);
        LockedGroupIds = Array.AsReadOnly(lockedGroupIds); ListMode = listMode;
    }

    private static IReadOnlyList<string>[] CopyRadioGroups(IReadOnlyList<IReadOnlyList<string>>? groups)
    {
        if (groups is null) return [];
        var count = groups.Count;
        if (count < 0 || count > Array.MaxLength) throw new ArgumentOutOfRangeException(nameof(groups));
        var result = new IReadOnlyList<string>[count];
        for (var i = 0; i < count; i++) result[i] = Array.AsReadOnly(NavigationSnapshots.Copy(groups[i]));
        return result;
    }
}
