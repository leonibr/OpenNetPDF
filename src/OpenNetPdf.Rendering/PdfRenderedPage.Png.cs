using System.Diagnostics;
using System.Runtime.ExceptionServices;

namespace OpenNetPdf;

public sealed partial class PdfRenderedPage
{
    /// <summary>Writes the owned straight-sRGB pixels as a noninterlaced RGBA8 or RGB8 PNG.</summary>
    /// <remarks>
    /// Uses bounded stored DEFLATE blocks; the output is uncompressed and can be
    /// larger than the original pixel buffer. Destination may retain a prefix
    /// on failure. RGB8 requires opaque pixels or an explicit opaque matte;
    /// matte conversion uses encoded sRGB bytes, not linear-light compositing.
    /// The page's cumulative pixel work limit also applies.
    /// </remarks>
    public PdfPngWriteReport WritePng(Stream destination, PdfPngWriteOptions? options = null,
        CancellationToken cancellationToken = default)
        => WritePngCoreAsync(destination, options, cancellationToken, asynchronous: false).GetAwaiter().GetResult();

    /// <summary>Awaits PNG destination writes and, when requested, asynchronous disposal.</summary>
    /// <remarks>Uses the same format, alpha policy, limits and ownership as WritePng.
    /// A failed write can leave a prefix in the destination. CPU encoding is
    /// bounded inline work; no synchronous destination I/O is used.</remarks>
    public Task<PdfPngWriteReport> WritePngAsync(Stream destination, PdfPngWriteOptions? options = null,
        CancellationToken cancellationToken = default)
        => WritePngCoreAsync(destination, options, cancellationToken, asynchronous: true).AsTask();

    private async ValueTask<PdfPngWriteReport> WritePngCoreAsync(Stream destination,
        PdfPngWriteOptions? options, CancellationToken cancellationToken, bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var started = Stopwatch.GetTimestamp(); Enter();
        try
        {
            var source = pixels ?? throw new ObjectDisposedException(nameof(PdfRenderedPage));
            var settings = PngWriteSettings.Snapshot(options);
            PngStoredEncoder? encoder = null; Exception? primary = null;
            try
            {
                settings.Validate();
                var operationName = asynchronous ? nameof(WritePngAsync) : nameof(WritePng);
                var budget = new PngWriteBudget(settings, started, cancellationToken, operationName);
                budget.Check();
                if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
                var plan = PngWritePlan.Create(Width, Height, Stride, source.Length, Dpi, settings, asynchronous, budget);
                // Admit all known limits before stream mutation, including the
                // retained rendered-page pixel budget, not its old deadline.
                Charge(source.LongLength, operationName);
                plan.PreflightAlpha(source, budget);
                encoder = new(destination, source, plan, budget);
                return await encoder.WriteAsync(asynchronous).ConfigureAwait(false);
            }
            catch (Exception error) { primary = error; throw; }
            finally
            {
                Exception? cleanupFailure = null;
                try { encoder?.Dispose(); }
                catch (Exception cleanup)
                { if (primary is not null) PngCleanupFailed(primary); else cleanupFailure = cleanup; }
                if (!settings.LeaveOpen)
                    try
                    {
                        if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false);
                        else destination.Dispose();
                    }
                    catch (Exception cleanup)
                    {
                        if (primary is not null) PngCleanupFailed(primary);
                        else if (cleanupFailure is not null) PngCleanupFailed(cleanupFailure);
                        else cleanupFailure = cleanup;
                    }
                if (primary is null && cleanupFailure is not null) ExceptionDispatchInfo.Capture(cleanupFailure).Throw();
            }
        }
        finally { Exit(); }
    }

    private static void PngCleanupFailed(Exception primary)
    { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }
}

internal readonly record struct PngWriteSettings(bool LeaveOpen, long MaxOutputBytes,
    long MaxAccountedStorageBytes, long MaxWork, TimeSpan Deadline, PdfPngPixelMode PixelMode, PdfRgba32? Matte)
{
    internal static PngWriteSettings Snapshot(PdfPngWriteOptions? options)
    {
        options ??= new();
        return new(options.LeaveOpen, options.MaxOutputBytes, options.MaxAccountedStorageBytes,
            options.MaxWork, options.Deadline, options.PixelMode, options.Matte);
    }
    internal void Validate()
    {
        if (MaxOutputBytes <= 0 || MaxAccountedStorageBytes <= 0 || MaxWork <= 0
            || Deadline <= TimeSpan.Zero || Deadline == Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException("options", "Positive finite PNG limits are required.");
        if (PixelMode is not (PdfPngPixelMode.Rgba8 or PdfPngPixelMode.Rgb8))
            throw new ArgumentOutOfRangeException("options", "Unknown PNG pixel mode.");
        if (PixelMode == PdfPngPixelMode.Rgba8 && Matte is not null)
            throw new ArgumentException("RGBA8 PNG output does not accept a matte.", "options");
        if (Matte is { A: not 255 }) throw new ArgumentException("The RGB8 matte must be opaque.", "options");
    }
}

internal sealed class PngWriteBudget(PngWriteSettings settings, long started, CancellationToken token, string operation,IPdfRenderBudget? parent=null)
{
    private long work, storage, written;
    internal long BytesWritten => written;
    internal CancellationToken Token => token;
    internal void Check()
    {
        if(parent is not null){parent.Check();return;}
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= settings.Deadline) throw Limit("Deadline");
    }
    internal void Preflight(long bytes, long plannedWork, long plannedStorage)
    {
        Check();
        if (bytes > settings.MaxOutputBytes) throw Limit("MaxOutputBytes");
        if (plannedWork > settings.MaxWork) throw Limit("MaxWork");
        if (plannedStorage > settings.MaxAccountedStorageBytes) throw Limit("MaxAccountedStorageBytes");
    }
    internal void Work(long amount)
    {
        if(parent is not null){parent.Work(amount);return;}
        while (amount != 0)
        {
            Check(); var count = Math.Min(1024, amount);
            if (count > settings.MaxWork - work) throw Limit("MaxWork");
            work += count; amount -= count;
        }
    }
    internal void Reserve(long bytes)
    {
        if(parent is not null){parent.Reserve(bytes);storage=checked(storage+bytes);return;}
        Check(); if (bytes > settings.MaxAccountedStorageBytes - storage) throw Limit("MaxAccountedStorageBytes");
        storage += bytes;
    }
    internal void Release(long bytes)
    {
        if(parent is not null)
        {
            if(bytes<0||bytes>storage)throw new InvalidOperationException("Invalid borrowed PNG storage release.");
            parent.Release(bytes);
        }
        storage-=bytes;
    }
    internal void Output(int bytes)
    {
        Check(); if (bytes > settings.MaxOutputBytes - written) throw Limit("MaxOutputBytes");
    }
    internal void Written(int bytes) => written += bytes;
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", operation, limitName: name, featureId: "PDF-080");
    internal PdfException Unsupported(string reason)
    {
        var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-070");
        error.Data["PdfLibrary.PngReason"] = reason; return error;
    }
}

internal readonly record struct PngWritePlan(int Width, int Height, int Stride, int OutputStride,
    PdfPngPixelMode PixelMode, PdfRgba32? Matte, long RawBytes, long BlockCount, long OutputBytes,
    long PlannedWork, long RequiredStorage, uint PixelsPerMetre, bool DpiRounded)
{
    internal static PngWritePlan Create(int width, int height, int stride, int sourceBytes,
        double dpi, PngWriteSettings settings, bool asynchronous, PngWriteBudget budget)
    {
        if (width <= 0 || height <= 0 || (long)width * 4 != stride || (long)stride * height != sourceBytes)
            throw new ArgumentException("Rendered pixel dimensions are inconsistent.");
        if (!double.IsFinite(dpi) || dpi <= 0) throw new ArgumentException("Rendered DPI must be finite and positive.");
        var resolution = dpi / .0254; var rounded = Math.Floor(resolution + .5);
        if (!double.IsFinite(rounded) || rounded < 0 || rounded > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(dpi), "PNG resolution is outside its unsigned range.");
        var outputStride = checked(width * (settings.PixelMode == PdfPngPixelMode.Rgb8 ? 3 : 4));
        var raw = checked((outputStride + 1L) * height);
        var blocks = (raw + PngStoredEncoder.BlockBytes - 1) / PngStoredEncoder.BlockBytes;
        var output = checked(85L + raw + 17 * blocks);
        // Exact declared work charges: allocation initialization, metadata,
        // copied filtered bytes, Adler, bitwise CRC, writes and chunk headers.
        var crcBytes = checked(raw + 9 * blocks + 45);
        var pixelCount = (long)width * height;
        var alphaWork = settings.PixelMode == PdfPngPixelMode.Rgb8 && settings.Matte is null ? 2 * pixelCount : 0;
        var rgbWork = settings.PixelMode == PdfPngPixelMode.Rgb8 ? pixelCount * (settings.Matte is null ? 8 : 24) : 0;
        var work = checked(512L + PngStoredEncoder.DataCapacity + PngStoredEncoder.HeaderBytes + 16
            + 64 * (blocks + 4) + raw * 5 + crcBytes * 16 + output + alphaWork + rgbWork);
        var storage = PngStoredEncoder.StorageBytes + (asynchronous ? PngStoredEncoder.AsyncContextStorage : 0);
        budget.Preflight(output, work, storage);
        return new(width, height, stride, outputStride, settings.PixelMode, settings.Matte, raw, blocks,
            output, work, storage, (uint)rounded, resolution != rounded);
    }
    internal void PreflightAlpha(byte[] source, PngWriteBudget budget)
    {
        if (PixelMode != PdfPngPixelMode.Rgb8 || Matte is not null) return;
        for (var at = 3; at < source.Length; at += 4)
        {
            budget.Work(2);
            if (source[at] != 255) throw budget.Unsupported("RGB8RequiresOpaquePixels");
        }
    }
}
