namespace OpenNetPdf;

/// <summary>Absolute units accepted by PdfLength. CSS pixels use 96 pixels per inch.</summary>
public enum PdfLengthUnit
{
    Points,
    Inches,
    Centimeters,
    Millimeters,
    CssPixels,
    Picas,
    Meters
}

/// <summary>Converts absolute print lengths to PDF points.</summary>
public static class PdfLength
{
    public const decimal PointsPerInch = 72m;
    public const decimal PointsPerPica = 12m;
    public const decimal CssPixelsPerInch = 96m;
    public const decimal PointsPerCssPixel = PointsPerInch / CssPixelsPerInch;
    public const decimal CentimetersPerInch = 2.54m;
    public const decimal MillimetersPerInch = 25.4m;
    public const decimal CentimetersPerMeter = 100m;

    /// <summary>Returns the equivalent PDF points.</summary>
    public static decimal FromInches(decimal length) => ToPoints(length, PdfLengthUnit.Inches);

    /// <summary>Returns the equivalent PDF points.</summary>
    public static decimal FromCentimeters(decimal length) => ToPoints(length, PdfLengthUnit.Centimeters);

    /// <summary>Returns the equivalent PDF points.</summary>
    public static decimal FromMillimeters(decimal length) => ToPoints(length, PdfLengthUnit.Millimeters);

    /// <summary>Returns the equivalent PDF points.</summary>
    public static decimal FromMeters(decimal length) => ToPoints(length, PdfLengthUnit.Meters);

    /// <summary>Returns the equivalent PDF points at 96 CSS pixels per inch.</summary>
    public static decimal FromCssPixels(decimal length) => ToPoints(length, PdfLengthUnit.CssPixels);

    /// <summary>Returns the equivalent PDF points.</summary>
    public static decimal FromPicas(decimal length) => ToPoints(length, PdfLengthUnit.Picas);

    /// <summary>Converts to points and rounds to six decimal places. CSS pixels use 96 pixels per inch.</summary>
    public static decimal ToPoints(decimal length, PdfLengthUnit unit) =>
        decimal.Round(ConvertToPoints(length, unit), 6);

    /// <summary>Converts both dimensions to whole PDF points, as required by OpenNetPDF page builders.</summary>
    public static PdfPageSize ToPageSize(decimal width, decimal height, PdfLengthUnit unit) =>
        new((double)decimal.Round(ConvertToPoints(width, unit), 0),
            (double)decimal.Round(ConvertToPoints(height, unit), 0));

    private static decimal ConvertToPoints(decimal length, PdfLengthUnit unit) => unit switch
    {
        PdfLengthUnit.Points => length,
        PdfLengthUnit.Inches => length * PointsPerInch,
        PdfLengthUnit.Centimeters => length * PointsPerInch / CentimetersPerInch,
        PdfLengthUnit.Millimeters => length * PointsPerInch / MillimetersPerInch,
        PdfLengthUnit.CssPixels => length * PointsPerCssPixel,
        PdfLengthUnit.Picas => length * PointsPerPica,
        PdfLengthUnit.Meters => length * PointsPerInch * CentimetersPerMeter / CentimetersPerInch,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };
}
