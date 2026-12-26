namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    public void BeginOptionalContent(string membershipId, CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, membershipId, false, cancellationToken);
    public void EndOptionalContent(CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, null, true, cancellationToken);
}

public sealed partial class PdfTransparencyGroupBuilder
{
    public void BeginOptionalContent(string membershipId, CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, membershipId, false, cancellationToken);
    public void EndOptionalContent(CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, null, true, cancellationToken);
}

public sealed partial class PdfTilingPatternBuilder
{
    public void BeginOptionalContent(string membershipId, CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, membershipId, false, cancellationToken);
    public void EndOptionalContent(CancellationToken cancellationToken = default)
        => owner.AppendOptionalContent(identity, null, true, cancellationToken);
}
