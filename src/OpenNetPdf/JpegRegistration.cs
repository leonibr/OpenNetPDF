using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfImage[] images = [];
    // Conservative logical charges, not CLR heap measurements. Parser scratch is bounded stack data.
    private const long ImageStorage = 256, JpegOperationStorage = 4_096;

    public PdfImage AddJpeg(Stream source, PdfJpegOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        options ??= new PdfJpegOptions();
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxInputBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxDimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxMarkers);
        EnterOperation(access: AuthorizationAccess.General);
        var started = Stopwatch.GetTimestamp();
        long codecStorage = 0;
        long work = 0, payloadStorage = 0, slotStorage = 0, metadataStorage = 0, scratchStorage = 0;
        var acquired = false; var disposedSource = false; var committed = false;
        Exception? primary = null;
        byte[] encoded = [];
        PdfImage? image = null;
        PdfImage[]? nextImages = null;
        try
        {
            ThrowIfDisposed(); Check();
            var inputLimit = Math.Min(options.MaxInputBytes, this.options.MaxImageEncodedBytes);
            if (!source.CanRead) throw new ArgumentException("JPEG source must be readable.", nameof(source));
            acquired = true;
            Check();
            if (images.Length + copiedImageCount >= this.options.MaxImages || images.Length >= Array.MaxLength) throw JpegLimit("MaxImages");
            Reserve(JpegOperationStorage); scratchStorage = JpegOperationStorage;
            var length = 0;
            while (true)
            {
                Check();
                if (length == inputLimit)
                {
                    Span<byte> probe = stackalloc byte[1];
                    Charge(1); var extra = source.Read(probe); Check();
                    if (extra is < 0 or > 1) throw new IOException("Invalid JPEG source read count.");
                    if (extra != 0) throw JpegLimit("MaxInputBytes");
                    break;
                }
                if (length == encoded.Length)
                {
                    var capacity = (int)Math.Min(Math.Min(inputLimit, Array.MaxLength), Math.Max(1024L, 2L * encoded.Length));
                    if (capacity <= encoded.Length) throw JpegLimit("MaxInputBytes");
                    var nextStorage = ArrayStorage(capacity);
                    Reserve(nextStorage);
                    byte[]? next = null;
                    try
                    {
                        Charge(capacity); next = new byte[capacity];
                        for (var at = 0; at < length; at += 1024)
                        {
                            var count = Math.Min(1024, length - at);
                            Charge(count); encoded.AsSpan(at, count).CopyTo(next.AsSpan(at));
                        }
                        var previous = payloadStorage;
                        encoded = next; next = null;
                        payloadStorage = nextStorage;
                        liveStorage -= previous;
                    }
                    catch { next = null; liveStorage -= nextStorage; throw; }
                }
                var requested = (int)Math.Min(Math.Min(1024, encoded.Length - length), inputLimit - length);
                Charge(requested);
                var read = source.Read(encoded.AsSpan(length, requested)); Check();
                if (read < 0 || read > requested) throw new IOException("Invalid JPEG source read count.");
                if (read == 0) break;
                length += read;
            }
            var header = ReadOwnedJpeg(encoded.AsMemory(0, length), options, Charge, Check, CodecStorage, "AddJpeg");
            Reserve(ImageStorage); metadataStorage = ImageStorage;
            Charge(1); image = new PdfImage(this, encoded, length, header);
            var required = ArrayStorage(images.Length + 1, 8);
            Reserve(required); slotStorage = required;
            Charge(images.Length + 1L); nextImages = new PdfImage[images.Length + 1];
            for (var i = 0; i < images.Length; i++) { Charge(1); nextImages[i] = images[i]; }
            nextImages[^1] = image;
            if (!options.LeaveOpen) { disposedSource = true; source.Dispose(); }
            Check(); Charge(1);
            var oldSlots = images.Length == 0 ? 0 : ArrayStorage(images.Length, 8);
            images = nextImages;
            liveStorage -= oldSlots;
            payloadStorage = slotStorage = metadataStorage = 0;
            committed = true;
            return image;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            if (!committed) image?.Release();
            image = null; nextImages = null; encoded = [];
            liveStorage -= payloadStorage + slotStorage + metadataStorage + scratchStorage;
            try
            {
                if (acquired && !options.LeaveOpen && !disposedSource)
                {
                    try { source.Dispose(); }
                    catch (Exception) when (primary is not null)
                    { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
                }
            }
            finally { liveStorage -= codecStorage; codecStorage = 0; ExitOperation(); }
        }

        void CodecStorage(long delta)
        {
            if (delta >= 0) { Reserve(delta); codecStorage += delta; }
            else { liveStorage += delta; codecStorage += delta; }
        }
        void Check()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= this.options.Deadline) throw JpegLimit("Deadline");
        }
        void Charge(long amount)
        {
            Check();
            if (amount > this.options.MaxWorkPerOperation - work) throw JpegLimit("MaxWorkPerOperation");
            if (amount > this.options.MaxLifetimeWork - lifetimeWork) throw JpegLimit("MaxLifetimeWork");
            work = checked(work + amount); lifetimeWork = checked(lifetimeWork + amount);
        }
        void Reserve(long amount)
        {
            Check();
            if (amount > this.options.MaxAccountedStorageBytes - liveStorage) throw JpegLimit("MaxAccountedStorageBytes");
            liveStorage += amount;
        }
        PdfException JpegLimit(string name) => new("ResourceLimitExceeded", "AddJpeg", name, "PDF-080");
    }
}
