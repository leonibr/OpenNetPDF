namespace PdfLibrary;

public sealed class PdfAnnotationColor
{
    public IReadOnlyList<double> Components { get; }
    public PdfAnnotationColor(IReadOnlyList<double> Components)
    {
        ArgumentNullException.ThrowIfNull(Components);
        int count = Components.Count;
        if (count is not (0 or 1 or 3 or 4)) throw new ArgumentException("A transparent, Gray, RGB or CMYK color is required.", nameof(Components));
        var values = new double[count];
        for (int i = 0; i < count; i++)
        {
            double value = Components[i];
            if (!double.IsFinite(value) || value is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(Components));
            values[i] = value;
        }
        this.Components = Array.AsReadOnly(values);
    }
    internal PdfAnnotationColor(double[] owned, bool _) => Components = Array.AsReadOnly(owned);
}

public sealed class PdfAnnotationBorder
{
    public decimal Width { get; }
    public PdfAnnotationBorderStyle Style { get; }
    public IReadOnlyList<decimal>? DashPattern { get; }
    public PdfAnnotationBorder(decimal Width = 1, PdfAnnotationBorderStyle Style = PdfAnnotationBorderStyle.Solid,
        IReadOnlyList<decimal>? DashPattern = null)
    {
        if (Width is < 0 or > 1000) throw new ArgumentOutOfRangeException(nameof(Width));
        if (!Enum.IsDefined(Style)) throw new ArgumentOutOfRangeException(nameof(Style));
        if (DashPattern is not null && Style != PdfAnnotationBorderStyle.Dashed)
            throw new ArgumentException("Dash data requires Dashed style.", nameof(DashPattern));
        this.Width = Width; this.Style = Style;
        if (Style != PdfAnnotationBorderStyle.Dashed) return;
        if (DashPattern is null) { this.DashPattern = Array.AsReadOnly(new decimal[] { 3 }); return; }
        int count = DashPattern.Count;
        if (count <= 0 || count > Array.MaxLength) throw new ArgumentException("A nonempty dash pattern is required.", nameof(DashPattern));
        var values = new decimal[count]; bool positive = false;
        for (int i = 0; i < values.Length; i++)
        {
            decimal value = DashPattern[i];
            if (value < 0) throw new ArgumentOutOfRangeException(nameof(DashPattern));
            values[i] = value; positive |= value > 0;
        }
        if (!positive) throw new ArgumentException("A dash pattern cannot be all zero.", nameof(DashPattern));
        this.DashPattern = Array.AsReadOnly(values);
    }
    internal PdfAnnotationBorder(decimal width, PdfAnnotationBorderStyle style, decimal[]? owned)
    { Width = width; Style = style; DashPattern = owned is null ? null : Array.AsReadOnly(owned); }
}

public sealed class PdfAnnotationLegacyBorderInfo
{
    public double HorizontalRadius { get; }
    public double VerticalRadius { get; }
    public double Width { get; }
    public IReadOnlyList<double>? DashPattern { get; }
    internal PdfAnnotationLegacyBorderInfo(double horizontalRadius, double verticalRadius, double width, double[]? ownedDash)
    { HorizontalRadius = horizontalRadius; VerticalRadius = verticalRadius; Width = width; DashPattern = ownedDash is null ? null : Array.AsReadOnly(ownedDash); }
}
