namespace OpenNetPdf;

public sealed class PdfFormButtonWidgetDefinition
{
    public PdfFormWidgetDefinition Widget { get; }
    public string OnStateName { get; }
    public string? ExportValue { get; }
    public PdfFormButtonWidgetDefinition(PdfFormWidgetDefinition Widget,string OnStateName,string? ExportValue=null)
    { ArgumentNullException.ThrowIfNull(Widget);ArgumentNullException.ThrowIfNull(OnStateName);this.Widget=Widget;this.OnStateName=OnStateName;this.ExportValue=ExportValue; }
}

public sealed class PdfCheckBoxFieldDefinition : PdfFormFieldDefinition
{
    public string? Value { get; init; }="Off";
    public string? DefaultValue { get; init; }="Off";
    public IReadOnlyList<PdfFormButtonWidgetDefinition> ButtonWidgets { get; }
    public PdfCheckBoxFieldDefinition(string FullName,IReadOnlyList<PdfFormButtonWidgetDefinition> ButtonWidgets):base(FullName)
    { ArgumentNullException.ThrowIfNull(ButtonWidgets);this.ButtonWidgets=Array.AsReadOnly(NavigationSnapshots.Copy(ButtonWidgets)); }
}

public sealed class PdfRadioFieldDefinition : PdfFormFieldDefinition
{
    public string? Value { get; init; }="Off";
    public string? DefaultValue { get; init; }="Off";
    public IReadOnlyList<PdfFormButtonWidgetDefinition> ButtonWidgets { get; }
    public PdfRadioFieldDefinition(string FullName,IReadOnlyList<PdfFormButtonWidgetDefinition> ButtonWidgets):base(FullName)
    { ArgumentNullException.ThrowIfNull(ButtonWidgets);this.ButtonWidgets=Array.AsReadOnly(NavigationSnapshots.Copy(ButtonWidgets)); }
}

public sealed class PdfPushButtonFieldDefinition : PdfFormFieldDefinition
{
    public IReadOnlyList<PdfFormWidgetDefinition> Widgets { get; init; }=[];
    public PdfPushButtonFieldDefinition(string FullName):base(FullName) { }
}
