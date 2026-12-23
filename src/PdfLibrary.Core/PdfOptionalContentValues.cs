namespace PdfLibrary;

public enum PdfOptionalContentPolicy { AnyOn = 0, AllOn = 1, AnyOff = 2, AllOff = 3 }

/// <summary>A declarative visibility expression over group identities.</summary>
public abstract record PdfOptionalContentExpression
{
    private protected PdfOptionalContentExpression() { }
}

public sealed record PdfOptionalContentGroupExpression(string GroupId) : PdfOptionalContentExpression;
public sealed record PdfOptionalContentNot(PdfOptionalContentExpression Operand) : PdfOptionalContentExpression;

public sealed record PdfOptionalContentAnd : PdfOptionalContentExpression
{
    public IReadOnlyList<PdfOptionalContentExpression> Operands { get; }

    public PdfOptionalContentAnd(IReadOnlyList<PdfOptionalContentExpression> Operands)
        : this(NavigationSnapshots.Copy(Operands), true) { }

    internal PdfOptionalContentAnd(PdfOptionalContentExpression[] operands, bool ownedSnapshot)
    { Operands = Array.AsReadOnly(operands); }
}

public sealed record PdfOptionalContentOr : PdfOptionalContentExpression
{
    public IReadOnlyList<PdfOptionalContentExpression> Operands { get; }

    public PdfOptionalContentOr(IReadOnlyList<PdfOptionalContentExpression> Operands)
        : this(NavigationSnapshots.Copy(Operands), true) { }

    internal PdfOptionalContentOr(PdfOptionalContentExpression[] operands, bool ownedSnapshot)
    { Operands = Array.AsReadOnly(operands); }
}

/// <summary>A group identity and inert display and usage information.</summary>
public sealed record PdfOptionalContentGroup
{
    public string Id { get; }
    public string Name { get; }
    public IReadOnlyList<string> Intents { get; }
    public PdfOptionalContentUsage? Usage { get; }

    public PdfOptionalContentGroup(string Id, string Name, IReadOnlyList<string> Intents,
        PdfOptionalContentUsage? Usage = null)
        : this(Id, Name, NavigationSnapshots.Copy(Intents), Usage, true) { }

    internal PdfOptionalContentGroup(string id, string name, string[] intents,
        PdfOptionalContentUsage? usage, bool ownedSnapshot)
    { Id = id; Name = name; Intents = Array.AsReadOnly(intents); Usage = usage; }
}

/// <summary>A visibility policy or expression over group identities.</summary>
public sealed record PdfOptionalContentMembership
{
    public string Id { get; }
    public IReadOnlyList<string> GroupIds { get; }
    public PdfOptionalContentPolicy Policy { get; }
    public PdfOptionalContentExpression? Expression { get; }

    public PdfOptionalContentMembership(string Id, IReadOnlyList<string> GroupIds,
        PdfOptionalContentPolicy Policy = PdfOptionalContentPolicy.AnyOn,
        PdfOptionalContentExpression? Expression = null)
        : this(Id, NavigationSnapshots.Copy(GroupIds), Policy, Expression, true) { }

    internal PdfOptionalContentMembership(string id, string[] groupIds,
        PdfOptionalContentPolicy policy, PdfOptionalContentExpression? expression, bool ownedSnapshot)
    { Id = id; GroupIds = Array.AsReadOnly(groupIds); Policy = policy; Expression = expression; }
}

/// <summary>Inert usage recommendations; environment facts are never probed.</summary>
public sealed record PdfOptionalContentUsage
{
    public string? Creator { get; }
    public string? CreatorSubtype { get; }
    public string? Language { get; }
    public bool PreferredLanguage { get; }
    public bool? ExportState { get; }
    public bool? ViewState { get; }
    public bool? PrintState { get; }
    public string? PrintSubtype { get; }
    public double? MinimumZoom { get; }
    public double? MaximumZoom { get; }
    public PdfOptionalContentUserType? UserType { get; }
    public IReadOnlyList<string> UserNames { get; }
    public string? PageElementSubtype { get; }

    public PdfOptionalContentUsage(string? Creator = null, string? CreatorSubtype = null,
        string? Language = null, bool PreferredLanguage = false,
        bool? ExportState = null, bool? ViewState = null, bool? PrintState = null,
        string? PrintSubtype = null, double? MinimumZoom = null, double? MaximumZoom = null,
        PdfOptionalContentUserType? UserType = null, IReadOnlyList<string>? UserNames = null,
        string? PageElementSubtype = null)
        : this(Creator, CreatorSubtype, Language, PreferredLanguage, ExportState, ViewState,
            PrintState, PrintSubtype, MinimumZoom, MaximumZoom, UserType,
            UserNames is null ? [] : NavigationSnapshots.Copy(UserNames), PageElementSubtype, true) { }

    internal PdfOptionalContentUsage(string? creator, string? creatorSubtype, string? language,
        bool preferredLanguage, bool? exportState, bool? viewState, bool? printState,
        string? printSubtype, double? minimumZoom, double? maximumZoom,
        PdfOptionalContentUserType? userType, string[] userNames, string? pageElementSubtype,
        bool ownedSnapshot)
    {
        Creator = creator; CreatorSubtype = creatorSubtype; Language = language;
        PreferredLanguage = preferredLanguage; ExportState = exportState; ViewState = viewState;
        PrintState = printState; PrintSubtype = printSubtype; MinimumZoom = minimumZoom;
        MaximumZoom = maximumZoom; UserType = userType; UserNames = Array.AsReadOnly(userNames);
        PageElementSubtype = pageElementSubtype;
    }
}

public sealed record PdfOptionalContentUsageApplication
{
    internal bool HasUnknownSourceCategories { get; init; }
    internal IReadOnlyList<string> UnknownSourceCategories { get; init; } = Array.Empty<string>();
    public PdfOptionalContentEvent Event { get; }
    public IReadOnlyList<string> GroupIds { get; }
    public IReadOnlyList<PdfOptionalContentUsageCategory> Categories { get; }

    public PdfOptionalContentUsageApplication(PdfOptionalContentEvent Event,
        IReadOnlyList<string> GroupIds, IReadOnlyList<PdfOptionalContentUsageCategory> Categories)
        : this(Event, NavigationSnapshots.Copy(GroupIds), NavigationSnapshots.Copy(Categories), true) { }

    internal PdfOptionalContentUsageApplication(PdfOptionalContentEvent @event, string[] groupIds,
        PdfOptionalContentUsageCategory[] categories, bool ownedSnapshot)
    { Event = @event; GroupIds = Array.AsReadOnly(groupIds); Categories = Array.AsReadOnly(categories); }
}
