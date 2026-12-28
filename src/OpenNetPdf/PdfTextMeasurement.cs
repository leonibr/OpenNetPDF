namespace OpenNetPdf;

/// <summary>Advance and conservative typographic vertical metrics in PDF points.</summary>
public sealed record PdfTextMeasurement(decimal Advance, decimal Ascent, decimal Descent);
