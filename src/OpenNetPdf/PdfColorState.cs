namespace OpenNetPdf;

public sealed class PdfOverprintOptions
{
    public bool Stroking { get; init; }
    public bool Nonstroking { get; init; }
    public int Mode { get; init; }
}

public sealed partial class PdfPageBuilder
{
    public void SetRenderingIntent(PdfRenderingIntent intent, CancellationToken cancellationToken = default)
        => owner.AppendRenderingIntent(identity, intent, cancellationToken);
    public void SetOverprint(PdfOverprintOptions options, CancellationToken cancellationToken = default)
        => owner.AppendOverprint(identity, options, cancellationToken);
}

public sealed partial class PdfTransparencyGroupBuilder
{
    public void SetRenderingIntent(PdfRenderingIntent intent, CancellationToken cancellationToken = default)
        => owner.AppendRenderingIntent(identity, intent, cancellationToken);
    public void SetOverprint(PdfOverprintOptions options, CancellationToken cancellationToken = default)
        => owner.AppendOverprint(identity, options, cancellationToken);
}

public sealed partial class PdfTilingPatternBuilder
{
    public void SetRenderingIntent(PdfRenderingIntent intent, CancellationToken cancellationToken = default)
        => owner.AppendRenderingIntent(identity, intent, cancellationToken);
    public void SetOverprint(PdfOverprintOptions options, CancellationToken cancellationToken = default)
        => owner.AppendOverprint(identity, options, cancellationToken);
}
