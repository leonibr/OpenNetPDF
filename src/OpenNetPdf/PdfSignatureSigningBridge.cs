namespace OpenNetPdf;

internal sealed record PdfSignatureSigningRequest(long SourceBytes, long OutputBytes, long ScratchBytes,
    int RevisionObjects, long References, int Depth, long Storage, long Work, TimeSpan Deadline,
    bool LeaveOpen, IPdfScratchFactory? ScratchFactory, IPdfAsyncScratchFactory? AsyncScratchFactory,
    bool PreserveApprovalSignatures, int PriorSignatures);
internal sealed record PdfSignatureAppendFacts(long SourceLength, long FileLength, long GapStart, long GapEnd,
    bool LinearizationInvalidated);
internal sealed record PdfSignatureSigningIo(long ReadBytes, long WrittenBytes, long Seeks, bool CleanupFailed);
internal interface IPdfSignatureSigningConsumer
{
    void Snapshot(PdfSignatureSigningContext context);
    ValueTask SignAsync(PdfSignatureSigningContext context, CancellationToken token);
    void Retire();
}
internal static class PdfSignatureSigningBridge
{
    internal static ValueTask<PdfSignatureSigningIo> Sign(Stream source, Stream destination, PdfOpenOptions? options,
        PdfSignatureSigningRequest request, IPdfSignatureSigningConsumer consumer, bool asynchronous, CancellationToken token)
        => PdfRevisionWriter.SignExternal(source, destination, options, request, consumer, asynchronous, token);

    internal static PdfException Failure(string operation, string reason, bool permission = false)
    {
        var error = new PdfException(permission ? "PermissionDenied" : "UnsupportedFeature", operation, featureId: "PDF-051");
        error.Data["PdfLibrary.SignatureSigningReason"] = reason; return error;
    }
}
