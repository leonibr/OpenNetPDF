namespace OpenNetPdf;

/// <summary>Defines an unsigned signature field without a value, lock, seed constraints or signing behavior.</summary>
public sealed class PdfUnsignedSignatureFieldDefinition : PdfFormFieldDefinition
{
    public IReadOnlyList<PdfFormWidgetDefinition> Widgets { get; init; } = [];
    public PdfUnsignedSignatureFieldDefinition(string FullName) : base(FullName) { }
}
