namespace PdfLibrary;

public sealed class PdfDefaultColorSpaceOptions
{
    public PdfColorSpace? Gray { get; init; }
    public PdfColorSpace? Rgb { get; init; }
    public PdfColorSpace? Cmyk { get; init; }
}

public sealed partial class PdfPageBuilder
{
    public void SetDefaultColorSpaces(PdfDefaultColorSpaceOptions options, CancellationToken cancellationToken = default)
        => owner.SetDefaultColorSpaces(identity, options, cancellationToken);
}
public sealed partial class PdfTransparencyGroupBuilder
{
    public void SetDefaultColorSpaces(PdfDefaultColorSpaceOptions options, CancellationToken cancellationToken = default)
        => owner.SetDefaultColorSpaces(identity, options, cancellationToken);
}
public sealed partial class PdfTilingPatternBuilder
{
    public void SetDefaultColorSpaces(PdfDefaultColorSpaceOptions options, CancellationToken cancellationToken = default)
        => owner.SetDefaultColorSpaces(identity, options, cancellationToken);
}
