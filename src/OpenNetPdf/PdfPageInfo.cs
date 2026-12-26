namespace OpenNetPdf;

public sealed record PdfPageBox(double Left, double Bottom, double Right, double Top);

public sealed record PdfPageInfo(int PageIndex, PdfPageBox MediaBox)
{
    public PdfCompatibilityReport? CompatibilityReport { get; init; }
    private PdfPageBox? cropBox, bleedBox, trimBox, artBox;
    private int rotation;
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public PdfPageBox CropBox { get => cropBox ?? MediaBox; init => cropBox = value; }
    public int Rotation
    {
        get => rotation;
        init
        {
            if (value % 90 != 0) throw new ArgumentOutOfRangeException(nameof(value));
            rotation = (value % 360 + 360) % 360;
        }
    }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public PdfPageBox BleedBox { get => bleedBox ?? CropBox; init => bleedBox = value; }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public PdfPageBox TrimBox { get => trimBox ?? CropBox; init => trimBox = value; }
    [System.Diagnostics.CodeAnalysis.AllowNull]
    public PdfPageBox ArtBox { get => artBox ?? CropBox; init => artBox = value; }
}
