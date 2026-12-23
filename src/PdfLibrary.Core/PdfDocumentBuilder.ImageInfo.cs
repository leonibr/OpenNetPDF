using System.Diagnostics;

namespace PdfLibrary;

public sealed record PdfImageInfo(int PixelWidth, int PixelHeight);

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Returns detached dimensions without committing resource use.</summary>
    public PdfImageInfo GetImageInfo(PdfImage image, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to a different builder.", nameof(image));
        EnterOperation(nameof(GetImageInfo), AuthorizationAccess.Facts); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed(); CheckBoundary(cancellationToken, started, options.Deadline, "GetImageInfo");
            ChargeContentWork(1, ref work, "GetImageInfo");
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, 64, "MaxAccountedStorageBytes", "GetImageInfo");
            _ = image.Payload; // Also rejects a released resource; exposes no buffer.
            return new(image.PixelWidth, image.PixelHeight);
        }
        finally { ExitOperation(); }
    }
}
