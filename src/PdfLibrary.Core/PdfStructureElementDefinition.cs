namespace PdfLibrary;

/// <summary>Caller-supplied semantics for one logical structure element.</summary>
public sealed class PdfStructureElementDefinition
{
    public string Role { get; }
    public string? Title { get; init; }
    public string? Language { get; init; }
    public string? AlternateDescription { get; init; }
    public string? ActualText { get; init; }
    public string? ExpandedText { get; init; }
    /// <summary>Optional table-header scope; valid only when <see cref="Role"/> is <c>TH</c>.</summary>
    public PdfStructureAttributeTableScope? TableScope { get; init; }
    /// <summary>Exact IDs of authored TH elements associated with this TD; targets must already exist in the builder.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>>? TableHeaders { get; init; }
    /// <summary>Optional positive row span; valid only on a TH or TD element.</summary>
    public long? RowSpan { get; init; }
    /// <summary>Optional positive column span; valid only on a TH or TD element.</summary>
    public long? ColumnSpan { get; init; }
    /// <summary>Optional caller-supplied summary; valid only on a Table element.</summary>
    public string? TableSummary { get; init; }
    /// <summary>Optional exact identifier bytes; null differs from an empty identifier.</summary>
    public ReadOnlyMemory<byte>? ElementId { get; init; }

    public PdfStructureElementDefinition(string Role)
    { ArgumentNullException.ThrowIfNull(Role); this.Role = Role; }
}

/// <summary>A live element identity belonging to one document builder.</summary>
public sealed class PdfStructureElement
{
    internal readonly PdfDocumentBuilder Owner;
    internal readonly object Identity;

    internal PdfStructureElement(PdfDocumentBuilder owner, object identity)
    { Owner = owner; Identity = identity; }
}
