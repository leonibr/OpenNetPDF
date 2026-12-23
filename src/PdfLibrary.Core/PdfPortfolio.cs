namespace PdfLibrary;

/// <summary>Inert collection presentation hints; the library does not launch a viewer.</summary>
public enum PdfPortfolioView { Details = 0, Tiles = 1, Hidden = 2 }

public enum PdfPortfolioFieldKind
{
    Text = 0, Date = 1, Number = 2, FileName = 3, Description = 4,
    ModificationDate = 5, CreationDate = 6, Size = 7
}

/// <summary>A collection schema field. File-derived kinds use attachment metadata.</summary>
public sealed record PdfPortfolioField(string Key, string Title, PdfPortfolioFieldKind Kind,
    int Order = 0, bool Visible = true, bool Editable = false);

/// <summary>One sort hint, in the caller's ordered list of tie breakers.</summary>
public sealed record PdfPortfolioSort(string FieldKey, bool Ascending = true);

public abstract record PdfPortfolioValue
{
    private protected PdfPortfolioValue() { }
}

public sealed record PdfPortfolioTextValue(string Value) : PdfPortfolioValue;
public sealed record PdfPortfolioDateValue(string Value) : PdfPortfolioValue;
public sealed record PdfPortfolioNumberValue(decimal Value) : PdfPortfolioValue;

/// <summary>A direct value or subitem. Null Value preserves a prefix-only or empty subitem.</summary>
public sealed record PdfPortfolioItemValue(string FieldKey, PdfPortfolioValue? Value, string? Prefix = null);

public sealed record PdfPortfolioItem
{
    public string AttachmentName { get; }
    public IReadOnlyList<PdfPortfolioItemValue> Values { get; }

    public PdfPortfolioItem(string AttachmentName, IReadOnlyList<PdfPortfolioItemValue> Values)
        : this(AttachmentName, NavigationSnapshots.Copy(Values), true) { }

    internal PdfPortfolioItem(string attachmentName, PdfPortfolioItemValue[] values, bool ownedSnapshot)
    { AttachmentName = attachmentName; Values = Array.AsReadOnly(values); }
}

/// <summary>Detached collection structure and inert viewer hints, without opening a member.</summary>
/// <remarks>Null InitialAttachmentName selects the container PDF. Constructors snapshot
/// collections; document and builder operations enforce supported profiles and limits.</remarks>
public sealed record PdfPortfolio
{
    public PdfPortfolioView View { get; }
    public string? InitialAttachmentName { get; }
    public IReadOnlyList<PdfPortfolioField> Fields { get; }
    public IReadOnlyList<PdfPortfolioSort> Sort { get; }
    public IReadOnlyList<PdfPortfolioItem> Items { get; }

    public PdfPortfolio(PdfPortfolioView View, string? InitialAttachmentName,
        IReadOnlyList<PdfPortfolioField> Fields, IReadOnlyList<PdfPortfolioSort> Sort,
        IReadOnlyList<PdfPortfolioItem> Items)
        : this(View, InitialAttachmentName, NavigationSnapshots.Copy(Fields),
            NavigationSnapshots.Copy(Sort), NavigationSnapshots.Copy(Items), true) { }

    internal PdfPortfolio(PdfPortfolioView view, string? initialAttachmentName,
        PdfPortfolioField[] fields, PdfPortfolioSort[] sort, PdfPortfolioItem[] items, bool ownedSnapshot)
    {
        View = view; InitialAttachmentName = initialAttachmentName;
        Fields = Array.AsReadOnly(fields); Sort = Array.AsReadOnly(sort); Items = Array.AsReadOnly(items);
    }
}
