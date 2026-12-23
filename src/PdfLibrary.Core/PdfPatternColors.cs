namespace PdfLibrary;

public sealed partial class PdfPageBuilder
{
    public void SetFillPattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, true, cancellationToken);
}
public sealed partial class PdfTransparencyGroupBuilder
{
    public void SetFillPattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, true, cancellationToken);
}
public sealed partial class PdfTilingPatternBuilder
{
    public void SetFillPattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, false, cancellationToken);
    public void SetStrokePattern(PdfPattern pattern, PdfColorSpace underlyingSpace, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendPatternColor(identity, pattern, underlyingSpace, components, true, cancellationToken);
}
