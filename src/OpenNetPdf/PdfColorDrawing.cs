namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    public void SetFillColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, false, cancellationToken);
    public void SetStrokeColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, true, cancellationToken);
    public void SetFillCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, false, cancellationToken);
    public void SetStrokeCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, true, cancellationToken);
}
public sealed partial class PdfTransparencyGroupBuilder
{
    public void SetFillColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, false, cancellationToken);
    public void SetStrokeColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, true, cancellationToken);
    public void SetFillCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, false, cancellationToken);
    public void SetStrokeCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, true, cancellationToken);
}
public sealed partial class PdfTilingPatternBuilder
{
    public void SetFillColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, false, cancellationToken);
    public void SetStrokeColor(PdfColorSpace space, ReadOnlyMemory<decimal> components, CancellationToken cancellationToken = default)
        => owner.AppendGeneralColor(identity, space, components, true, cancellationToken);
    public void SetFillCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, false, cancellationToken);
    public void SetStrokeCmyk(decimal cyan, decimal magenta, decimal yellow, decimal black, CancellationToken cancellationToken = default)
        => owner.AppendCmyk(identity, cyan, magenta, yellow, black, true, cancellationToken);
}
