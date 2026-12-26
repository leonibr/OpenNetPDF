namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    public void BeginStructure(PdfStructureElement element, CancellationToken cancellationToken = default)
        => owner.AppendStructureMarker(identity, element, false, cancellationToken);
    public void EndStructure(CancellationToken cancellationToken = default)
        => owner.AppendStructureMarker(identity, null, true, cancellationToken);
    /// <summary>Starts an untyped artifact span on this page; pair it with <see cref="EndArtifact"/>.</summary>
    public void BeginArtifact(CancellationToken cancellationToken = default)
        => owner.AppendArtifactMarker(identity, false, null, null, null, PdfArtifactAttachment.None, cancellationToken);
    /// <summary>Starts a PDF 1.7 typed artifact span with an optional subtype and caller-supplied bounds.</summary>
    /// <param name="boundingBox">Optional bounds within [-1,000,000, 1,000,000], with at most six decimal places.</param>
    public void BeginArtifact(PdfArtifactType type, PdfArtifactSubtype? subtype, CancellationToken cancellationToken = default,
        PdfPageBox? boundingBox = null)
        => owner.AppendArtifactMarker(identity, false, type, subtype, boundingBox, PdfArtifactAttachment.None, cancellationToken);
    /// <summary>Starts a typed artifact with caller-supplied edge attachments.</summary>
    /// <param name="boundingBox">Optional bounds within [-1,000,000, 1,000,000], with at most six decimal places.</param>
    public void BeginArtifact(PdfArtifactType type, PdfArtifactSubtype? subtype, PdfArtifactAttachment attached,
        CancellationToken cancellationToken = default, PdfPageBox? boundingBox = null)
        => owner.AppendArtifactMarker(identity, false, type, subtype, boundingBox, attached, cancellationToken);
    /// <summary>Ends the untyped artifact span currently open on this page.</summary>
    public void EndArtifact(CancellationToken cancellationToken = default)
        => owner.AppendArtifactMarker(identity, true, null, null, null, PdfArtifactAttachment.None, cancellationToken);
}

public sealed partial class PdfTransparencyGroupBuilder
{
    public void BeginStructure(PdfStructureElement element, int pageIndex, CancellationToken cancellationToken = default)
        => owner.AppendGroupStructureMarker(identity, element, pageIndex, false, cancellationToken);
    public void EndStructure(CancellationToken cancellationToken = default)
        => owner.AppendGroupStructureMarker(identity, null, 0, true, cancellationToken);
    /// <summary>Starts an untyped artifact span in this transparency-group stream.</summary>
    public void BeginArtifact(CancellationToken cancellationToken = default)
        => owner.AppendArtifactMarker(identity, false, null, null, null, PdfArtifactAttachment.None, cancellationToken);
    /// <summary>Starts a PDF 1.7 typed artifact span with an optional subtype and caller-supplied bounds in this transparency group.</summary>
    /// <param name="boundingBox">Optional bounds within [-1,000,000, 1,000,000], with at most six decimal places.</param>
    public void BeginArtifact(PdfArtifactType type, PdfArtifactSubtype? subtype, CancellationToken cancellationToken = default,
        PdfPageBox? boundingBox = null)
        => owner.AppendArtifactMarker(identity, false, type, subtype, boundingBox, PdfArtifactAttachment.None, cancellationToken);
    /// <summary>Starts a typed artifact with caller-supplied edge attachments in this transparency-group stream.</summary>
    /// <param name="boundingBox">Optional bounds within [-1,000,000, 1,000,000], with at most six decimal places.</param>
    public void BeginArtifact(PdfArtifactType type, PdfArtifactSubtype? subtype, PdfArtifactAttachment attached,
        CancellationToken cancellationToken = default, PdfPageBox? boundingBox = null)
        => owner.AppendArtifactMarker(identity, false, type, subtype, boundingBox, attached, cancellationToken);
    /// <summary>Ends the untyped artifact span currently open in this transparency-group stream.</summary>
    public void EndArtifact(CancellationToken cancellationToken = default)
        => owner.AppendArtifactMarker(identity, true, null, null, null, PdfArtifactAttachment.None, cancellationToken);
}
