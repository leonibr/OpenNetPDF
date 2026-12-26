namespace OpenNetPdf;

public enum PdfStampLayer { Overlay = 0, Underlay = 1 }

/// <summary>Opaque DeviceRGB text placed about its baseline origin in page user coordinates.</summary>
public sealed class PdfTextStampOptions
{
    public PdfStampLayer Layer { get; init; } = PdfStampLayer.Overlay;
    public decimal X { get; init; }
    public decimal Y { get; init; }
    public decimal FontSize { get; init; } = 12m;
    /// <summary>Counterclockwise degrees; noncardinal matrix coefficients round to six places, midpoint to even.</summary>
    public decimal Rotation { get; init; }
    public decimal Red { get; init; }
    public decimal Green { get; init; }
    public decimal Blue { get; init; }
}
