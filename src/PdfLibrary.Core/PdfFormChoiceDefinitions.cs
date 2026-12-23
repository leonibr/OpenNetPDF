namespace PdfLibrary;

public sealed class PdfComboBoxFieldDefinition : PdfFormFieldDefinition
{
    public IReadOnlyList<PdfFormChoiceOption> Options { get; }
    public PdfFormTextStyle TextStyle { get; }
    public string? Value { get; init; }
    public string? DefaultValue { get; init; }
    public bool Editable { get; init; }
    public PdfFormQuadding Quadding { get; init; }
    public IReadOnlyList<PdfFormWidgetDefinition> Widgets { get; init; }=[];
    public PdfComboBoxFieldDefinition(string FullName,IReadOnlyList<PdfFormChoiceOption> Options,PdfFormTextStyle TextStyle):base(FullName)
    {
        ArgumentNullException.ThrowIfNull(Options);ArgumentNullException.ThrowIfNull(TextStyle);
        this.Options=Array.AsReadOnly(NavigationSnapshots.Copy(Options));this.TextStyle=TextStyle;
    }
}

public sealed class PdfListBoxFieldDefinition : PdfFormFieldDefinition
{
    public IReadOnlyList<PdfFormChoiceOption> Options { get; }
    public PdfFormTextStyle TextStyle { get; }
    public IReadOnlyList<int> SelectedIndexes { get; init; }=[];
    public IReadOnlyList<int> DefaultSelectedIndexes { get; init; }=[];
    public bool MultiSelect { get; init; }
    public int TopIndex { get; init; }
    public PdfFormQuadding Quadding { get; init; }
    public IReadOnlyList<PdfFormWidgetDefinition> Widgets { get; init; }=[];
    public PdfListBoxFieldDefinition(string FullName,IReadOnlyList<PdfFormChoiceOption> Options,PdfFormTextStyle TextStyle):base(FullName)
    {
        ArgumentNullException.ThrowIfNull(Options);ArgumentNullException.ThrowIfNull(TextStyle);
        this.Options=Array.AsReadOnly(NavigationSnapshots.Copy(Options));this.TextStyle=TextStyle;
    }
}
