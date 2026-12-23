namespace PdfLibrary;

/// <summary>Explicit consent to integer-partition sample-space box downsampling.</summary>
public sealed class PdfLossyImageOptimizationOptions
{
    public int MaxPixelWidth { get; init; }
    public int MaxPixelHeight { get; init; }
    public PdfOptimizationLimits Limits { get; init; } = new();
}

internal readonly record struct LossyImageSettings(int Width, int Height, OptimizationSettings Limits)
{
    internal static LossyImageSettings? Snapshot(PdfLossyImageOptimizationOptions? value)
    {
        if (value is null) return null;
        if (value.MaxPixelWidth <= 0 || value.MaxPixelHeight <= 0)
            throw new ArgumentOutOfRangeException("options", "Positive image pixel bounds are required.");
        return new(value.MaxPixelWidth, value.MaxPixelHeight, OptimizationSettings.FromLimits(
            value.Limits ?? throw new ArgumentException("Optimization limits are required.", "options")));
    }
}
