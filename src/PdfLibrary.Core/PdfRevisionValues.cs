namespace PdfLibrary;

public sealed record PdfPageRotationUpdate(int PageIndex, int Degrees);

public sealed class PdfRevisionChanges
{
    public IReadOnlyList<PdfPageRotationUpdate> PageRotations { get; init; } = [];
    public IReadOnlyList<int> RemovePages { get; init; } = [];
    public bool ReplaceDocumentInfo { get; init; }
    public PdfDocumentInfo? DocumentInfo { get; init; }
}

public sealed class PdfRevisionSaveOptions
{
    public long MaxOutputBytes { get; init; } = 536_870_912;
    public int MaxChangedObjects { get; init; } = 250_000;
    public int MaxRevisions { get; init; } = 64;
    public long MaxAccountedStorageBytes { get; init; } = 134_217_728;
    public long MaxWorkPerOperation { get; init; } = 10_000_000;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
    public bool LeaveOpen { get; init; } = true;
    public ReadOnlyMemory<byte> UpdatedFileIdentifier { get; init; }
}

public enum PdfRevisionSignatureImpact { NoSignatureDetected, PolicyRequired, Indeterminate }

public sealed record PdfRevisionSignatureImpactReport(PdfRevisionSignatureImpact Impact, int DetectedSignatureCount);

public sealed record PdfRevisionSaveReport(long OriginalBytes, long AppendedBytes,
    long LatestCrossReferenceOffset, int ReplacedObjects, int AddedObjects, int FreedObjects,
    int PageCount, PdfRevisionSignatureImpact SignatureImpact, bool CleanupFailed);
