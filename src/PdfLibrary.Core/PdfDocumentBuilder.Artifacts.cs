namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private int openArtifactCount;

    internal void AppendArtifactMarker(object identity, bool end, PdfArtifactType? type, PdfArtifactSubtype? subtype,
        PdfPageBox? boundingBox, PdfArtifactAttachment attached, CancellationToken token)
    {
        using var operation = PatternOperation.Begin(this, end ? "EndArtifact" : "BeginArtifact",
            token, AuthorizationAccess.General);
        const PdfArtifactAttachment validAttachments = PdfArtifactAttachment.Top | PdfArtifactAttachment.Bottom
            | PdfArtifactAttachment.Left | PdfArtifactAttachment.Right;
        if ((attached & ~validAttachments) != 0)
            throw new ArgumentOutOfRangeException(nameof(attached));
        if (end && (type is not null || subtype is not null || boundingBox is not null || attached != PdfArtifactAttachment.None))
            throw new ArgumentException("Artifact properties can only be set when beginning a sequence.");
        if (type is { } artifactType && !Enum.IsDefined(artifactType))
            throw new ArgumentOutOfRangeException(nameof(type));
        if (subtype is { } artifactSubtype && !Enum.IsDefined(artifactSubtype))
            throw new ArgumentOutOfRangeException(nameof(subtype));
        if (subtype is not null && type is not PdfArtifactType.Pagination)
            throw new ArgumentException("Artifact subtypes require Pagination type.", nameof(subtype));
        if (attached != PdfArtifactAttachment.None
            && type is not PdfArtifactType.Pagination and not PdfArtifactType.Background)
            throw new ArgumentException("Artifact attachments require Pagination or Background type.", nameof(attached));
        if (boundingBox is not null && type is null)
            throw new ArgumentException("Artifact bounding boxes require a type.", nameof(boundingBox));
        if (type == PdfArtifactType.Background && boundingBox is null)
            throw new ArgumentException("Background artifacts require a bounding box.", nameof(boundingBox));
        decimal left = 0, bottom = 0, right = 0, top = 0;
        if (boundingBox is { } box)
        {
            left = Coordinate(box.Left, nameof(boundingBox));
            bottom = Coordinate(box.Bottom, nameof(boundingBox));
            right = Coordinate(box.Right, nameof(boundingBox));
            top = Coordinate(box.Top, nameof(boundingBox));
            if (left > right || bottom > top)
                throw new ArgumentOutOfRangeException(nameof(boundingBox), "Artifact bounds must be ordered lower-left to upper-right.");
        }
        var surface = ResolveDrawingSurface(identity);
        if (surface is not Page and not GroupRecording)
            throw new InvalidOperationException("Artifacts are supported on pages and transparency-group streams.");
        var current = surface.Content;
        if (current?.HasPath == true)
            throw new InvalidOperationException("Artifact boundaries require a terminated path.");
        if (end ? current?.ArtifactDepth != 1 : current?.ArtifactDepth > 0)
            throw new InvalidOperationException(end
                ? "There is no artifact sequence open in this content stream."
                : "Nested artifact sequences are unsupported.");
        if (end && openArtifactCount <= 0)
            throw new InvalidOperationException("The retained artifact sequence count is inconsistent.");
        if (surface is Page page && page.HasFrame && (patternCount != 0 || copiedPatternCount != 0))
            throw StructureBoundary(operation.Name, "I46-structure-stream-relocation");
        RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(surface) + 1,
            "MaxContentCommandsPerPage", operation.Name);

        var needsChunk = current?.Last is null || current.Last.Count == 32;
        var objectCount = 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount
            + (current is null ? 1 : 0) + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount;
        if (objectCount > options.MaxIndirectObjects)
            throw ContentLimit("MaxIndirectObjects", operation.Name);

        operation.Reserve(checked(1024L + (current is null ? 512 : 0) + (needsChunk ? 8192 : 0)));
        var content = current ?? new PageContent();
        var chunk = needsChunk ? new CommandChunk() : content.Last!;
        var command = new VectorCommand(end ? VectorOperator.ArtifactEnd : VectorOperator.ArtifactBegin,
            left, bottom, default, right, top, 0, 0, ArtifactType: type is null ? -1 : (int)type.Value,
            ArtifactSubtype: subtype is null ? -1 : (int)subtype.Value, ArtifactHasBounds: boundingBox is not null,
            ArtifactAttached: attached);
        AdmitAuthoredPatternAppend(surface, command, operation.Charge, operation.Name);
        using var revisions = StageStructureContentRevision(surface, operation.Charge, operation.Check, operation.Name);
        var nextOpenCount = checked(openArtifactCount + (end ? -1 : 1));
        operation.Charge((boundingBox is null ? 2 : 8) + System.Numerics.BitOperations.PopCount((uint)attached));
        operation.Check();
        operation.Commit();

        if (chunk != content.Last)
        {
            if (content.Last is null) content.First = chunk;
            else content.Last.Next = chunk;
            content.Last = chunk;
        }
        chunk.Commands[chunk.Count++] = command;
        content.Count++;
        content.ArtifactDepth = end ? 0 : 1;
        if (current is null && surface is Page) contentPageCount++;
        surface.Content = content;
        openArtifactCount = nextOpenCount;
        revisions?.Apply();

        decimal Coordinate(double value, string name)
        {
            operation.Check();
            operation.Charge(1);
            if (!double.IsFinite(value) || value < -1_000_000d || value > 1_000_000d || Math.Round(value, 6) != value)
                throw new ArgumentOutOfRangeException(name);
            return (decimal)value;
        }
    }

    private void RequireClosedArtifactContent(string operation)
    {
        if (openArtifactCount != 0)
            throw new InvalidOperationException($"{operation} cannot write {openArtifactCount} unclosed artifact sequence(s).");
    }
}
