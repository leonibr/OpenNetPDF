namespace OpenNetPdf;

// Private, operation-borrowed path observation. No COS/source handles or callbacks
// enter a public result, and the reader remains the sole PDF interpreter.
internal interface IPdfRedactionOperation
{
    string Operation { get; }
    CancellationToken Token { get; }
    TimeSpan Deadline { get; }
    int MaximumPages { get; }
    int MaximumObjects { get; }
    int MaximumDepth { get; }
    long MaximumDecodedBytes { get; }
    long MaximumRewrittenBytes { get; }
    long MaximumOutputBytes { get; }
    long MaximumInvocations { get; }
    long StorageAvailable { get; }
    void Check();
    void Work(long amount);
    void Reserve(long amount);
    void Release(long amount);
    void Decoded(long amount);
    void Edge(long amount);
    void ConstrainStorage(long maximum);
    void SetSourceWork(Action<long>? work);
    PdfException Limit(string name);
    PdfException Unsupported(string reason);
}

internal readonly record struct PdfRedactionOperator(int PageIndex, long SourceObject, int Generation,
    long SourceOffset, string Operator, double[] Numbers, int DashCount, string? Name, PdfRenderMatrix Matrix)
{
    internal PdfRedactionText? Text { get; init; }
    internal PdfRedactionImage? Image { get; init; }
    internal PdfRedactionImageFormInvocation? FormInvocation { get; init; }
    internal PdfRedactionSourceIdentity? PatternUseIdentity { get; init; }
    internal PdfRedactionSourceIdentity? PatternStrokeUseIdentity { get; init; }
    internal PdfRedactionSourceIdentity? PatternCellIdentity { get; init; }
    internal PdfRedactionSourceIdentity? AppearanceAnnotationIdentity { get; init; }
    internal bool PatternPathWasPending { get; init; }
}

internal readonly record struct PdfRedactionSourceIdentity(long Object, int Generation);
internal sealed record PdfRedactionAppearanceOwner(int PageIndex, int AnnotationIndex,
    PdfRedactionSourceIdentity Annotation, PdfPageBox Rectangle,
    PdfRedactionSourceIdentity Form, PdfRedactionSourceIdentity Image);
internal sealed class PdfRedactionImageFormInvocation(PdfRedactionSourceIdentity form,
    PdfRedactionSourceIdentity pageProgram, long pageOffset, PdfRedactionImageFormInvocation? parent)
{
    internal PdfRedactionSourceIdentity Form { get; } = form;
    internal PdfRedactionSourceIdentity PageProgram { get; } = pageProgram;
    internal long PageOffset { get; } = pageOffset;
    internal PdfRedactionImageFormInvocation? Parent { get; } = parent;
    internal bool IsTransparencyGroup { get; set; }
    internal double GroupWidth { get; set; }
    internal double GroupHeight { get; set; }
    internal PdfRedactionSourceIdentity? PatternCellIdentity { get; set; }
}
internal delegate void PdfRedactionTextFragment(ReadOnlySpan<char> fragment);
