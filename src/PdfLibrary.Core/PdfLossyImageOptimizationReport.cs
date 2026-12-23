namespace PdfLibrary;

public enum PdfLossyImageOptimizationReason
{
    Downsampled, WithinBounds, NotSmaller, MaskOrAlphaPreserved, ColorOrDecodePreserved,
    CodecOrPrecisionPreserved, IdentityPreserved, UnsupportedDictionaryPreserved
}

public sealed class PdfLossyImageOptimizationEntry
{
    public int ImageIndex { get; }
    public PdfLossyImageOptimizationReason Reason { get; }
    public int OriginalPixelWidth { get; }
    public int OriginalPixelHeight { get; }
    public int OutputPixelWidth { get; }
    public int OutputPixelHeight { get; }
    public long OriginalEncodedBytes { get; }
    public long OutputEncodedBytes { get; }
    internal PdfLossyImageOptimizationEntry(int index, PdfLossyImageOptimizationReason reason,
        int width, int height, int outputWidth, int outputHeight, long before, long after)
    {
        ImageIndex = index; Reason = reason; OriginalPixelWidth = width; OriginalPixelHeight = height;
        OutputPixelWidth = outputWidth; OutputPixelHeight = outputHeight;
        OriginalEncodedBytes = before; OutputEncodedBytes = after;
    }
}

/// <summary>Detached resolution/physical-stream facts; no fidelity or performance score is implied.</summary>
public sealed class PdfLossyImageOptimizationReport
{
    public int MaxPixelWidth { get; }
    public int MaxPixelHeight { get; }
    public long ImagesConsidered { get; }
    public long ImagesChanged { get; }
    public long BaselineEncodedStreamBytes { get; }
    public long OutputEncodedStreamBytes { get; }
    public IReadOnlyList<PdfLossyImageOptimizationEntry> Entries { get; }
    internal PdfLossyImageOptimizationReport(int width, int height, long changed, long before, long after,
        PdfLossyImageOptimizationEntry[] entries)
    {
        MaxPixelWidth = width; MaxPixelHeight = height; ImagesConsidered = entries.LongLength; ImagesChanged = changed;
        BaselineEncodedStreamBytes = before; OutputEncodedStreamBytes = after; Entries = Array.AsReadOnly(entries);
    }

    internal PdfLossyImageOptimizationReport(PdfLossyImageOptimizationReport source,long before,long after)
    {
        MaxPixelWidth=source.MaxPixelWidth;MaxPixelHeight=source.MaxPixelHeight;ImagesConsidered=source.ImagesConsidered;
        ImagesChanged=source.ImagesChanged;BaselineEncodedStreamBytes=before;OutputEncodedStreamBytes=after;Entries=source.Entries;
    }
}
