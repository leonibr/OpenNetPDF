namespace OpenNetPdf;

public enum PdfDeviceColorSpace { Gray = 0, Rgb = 1, Cmyk = 2 }

public sealed class PdfColorSpace
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfColorSpace(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
    public int ComponentCount => Owner.ColorSpaceComponentCount(Identity);
}

public sealed class PdfIccProfile
{
    internal PdfDocumentBuilder Owner { get; }
    internal object Identity { get; }
    internal PdfIccProfile(PdfDocumentBuilder owner, object identity) { Owner = owner; Identity = identity; }
    public int ComponentCount => Owner.IccProfileComponentCount(Identity);
}

public sealed class PdfIccProfileOptions
{
    public bool LeaveOpen { get; init; } = true;
}

public sealed class PdfCalGrayOptions
{
    public ReadOnlyMemory<decimal> WhitePoint { get; init; }
    public ReadOnlyMemory<decimal> BlackPoint { get; init; }
    public decimal Gamma { get; init; } = 1m;
}

public sealed class PdfCalRgbOptions
{
    public ReadOnlyMemory<decimal> WhitePoint { get; init; }
    public ReadOnlyMemory<decimal> BlackPoint { get; init; }
    public ReadOnlyMemory<decimal> Gamma { get; init; }
    public ReadOnlyMemory<decimal> Matrix { get; init; }
}

public sealed class PdfLabOptions
{
    public ReadOnlyMemory<decimal> WhitePoint { get; init; }
    public ReadOnlyMemory<decimal> BlackPoint { get; init; }
    public ReadOnlyMemory<decimal> Range { get; init; }
}
