namespace PdfLibrary;

public abstract class PdfFormFieldUpdate
{
    public string FullName { get; }
    private protected PdfFormFieldUpdate(string FullName)
    { ArgumentNullException.ThrowIfNull(FullName); this.FullName = FullName; }
}

public sealed class PdfFormTextUpdate : PdfFormFieldUpdate
{
    public string? Value { get; }
    public PdfFormRichText? RichText { get; }
    public PdfFormTextUpdate(string FullName, string? Value, PdfFormRichText? RichText = null) : base(FullName)
    { this.Value = Value; this.RichText = RichText; }
}

public sealed class PdfFormCheckBoxUpdate : PdfFormFieldUpdate
{
    public string? State { get; }
    public PdfFormCheckBoxUpdate(string FullName, string? State) : base(FullName) { this.State = State; }
}

public sealed class PdfFormRadioUpdate : PdfFormFieldUpdate
{
    public int? SelectedWidgetIndex { get; }
    public PdfFormRadioUpdate(string FullName, int? SelectedWidgetIndex) : base(FullName)
    { this.SelectedWidgetIndex = SelectedWidgetIndex; }
}

public sealed class PdfFormComboBoxUpdate : PdfFormFieldUpdate
{
    public string? Value { get; }
    public PdfFormComboBoxUpdate(string FullName, string? Value) : base(FullName) { this.Value = Value; }
}

public sealed class PdfFormListBoxUpdate : PdfFormFieldUpdate
{
    public IReadOnlyList<int> SelectedIndexes { get; }
    public int? TopIndex { get; }
    public PdfFormListBoxUpdate(string FullName, IReadOnlyList<int> SelectedIndexes, int? TopIndex = null) : base(FullName)
    {
        ArgumentNullException.ThrowIfNull(SelectedIndexes);
        this.SelectedIndexes = Array.AsReadOnly(NavigationSnapshots.Copy(SelectedIndexes));
        this.TopIndex = TopIndex;
    }
}
