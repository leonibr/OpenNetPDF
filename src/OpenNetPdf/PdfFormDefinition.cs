namespace OpenNetPdf;

public sealed class PdfFormDefinition
{
    public IReadOnlyList<PdfFormFieldDefinition> Fields { get; }
    public PdfFormDefinition(IReadOnlyList<PdfFormFieldDefinition> Fields)
    { ArgumentNullException.ThrowIfNull(Fields);this.Fields=Array.AsReadOnly(NavigationSnapshots.Copy(Fields)); }
}

public abstract class PdfFormFieldDefinition
{
    public string FullName { get; }
    public string? AlternateName { get; init; }
    public string? MappingName { get; init; }
    public PdfFormFieldFlags Flags { get; init; }
    private protected PdfFormFieldDefinition(string FullName)
    { ArgumentNullException.ThrowIfNull(FullName);this.FullName=FullName; }
}

public sealed class PdfTextFieldDefinition : PdfFormFieldDefinition
{
    public string? Value { get; init; }
    public string? DefaultValue { get; init; }
    public int? MaximumLength { get; init; }
    public PdfFormRichText? RichText { get; init; }
    public PdfFormTextStyle TextStyle { get; }
    public PdfFormQuadding Quadding { get; init; }
    public IReadOnlyList<PdfFormWidgetDefinition> Widgets { get; init; }=[];
    public PdfTextFieldDefinition(string FullName,PdfFormTextStyle TextStyle):base(FullName)
    { ArgumentNullException.ThrowIfNull(TextStyle);this.TextStyle=TextStyle; }
}

public sealed class PdfFormTextStyle
{
    public PdfFont Font { get; }
    public decimal FontSize { get; }
    public decimal Red { get; }
    public decimal Green { get; }
    public decimal Blue { get; }
    public PdfFormTextStyle(PdfFont Font,decimal FontSize=12,decimal Red=0,decimal Green=0,decimal Blue=0)
    { ArgumentNullException.ThrowIfNull(Font);this.Font=Font;this.FontSize=FontSize;this.Red=Red;this.Green=Green;this.Blue=Blue; }
}

public sealed class PdfFormWidgetDefinition
{
    public int PageIndex { get; }
    public PdfPageBox Rectangle { get; }
    public PdfFormWidgetFlags Flags { get; init; }=PdfFormWidgetFlags.Print;
    public int Rotation { get; init; }
    public string? Caption { get; init; }
    public string? RolloverCaption { get; init; }
    public string? DownCaption { get; init; }
    public PdfFormWidgetDefinition(int PageIndex,PdfPageBox Rectangle)
    { ArgumentNullException.ThrowIfNull(Rectangle);this.PageIndex=PageIndex;this.Rectangle=Rectangle; }
}
