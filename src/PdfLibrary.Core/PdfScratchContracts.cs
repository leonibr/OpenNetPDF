namespace PdfLibrary;

public sealed record PdfScratchRequest(long MaximumBytes);

public interface IPdfScratchFactory
{
    IPdfScratchLease Create(PdfScratchRequest request, CancellationToken cancellationToken);
}

public interface IPdfAsyncScratchFactory
{
    ValueTask<IPdfScratchLease> CreateAsync(PdfScratchRequest request, CancellationToken cancellationToken);
}

public interface IPdfScratchLease : IDisposable, IAsyncDisposable
{
    Stream Stream { get; }
    long MaximumBytes { get; }
}
