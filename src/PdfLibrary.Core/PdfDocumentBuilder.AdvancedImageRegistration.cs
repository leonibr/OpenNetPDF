namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfImage AddJbig2(Stream source, Stream? globals = null, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        AdvancedImageArguments(source, globals);
        var pending = RegisterAdvancedImage(source, globals, options?.LeaveOpen ?? true, PdfImageKind.Jbig2, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous image registration suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public Task<PdfImage> AddJbig2Async(Stream source, Stream? globals = null, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        AdvancedImageArguments(source, globals);
        return RegisterAdvancedImage(source, globals, options?.LeaveOpen ?? true, PdfImageKind.Jbig2, cancellationToken, true).AsTask();
    }
    public PdfImage AddJpeg2000(Stream source, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        AdvancedImageArguments(source, null);
        var pending = RegisterAdvancedImage(source, null, options?.LeaveOpen ?? true, PdfImageKind.Jpeg2000, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous image registration suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public Task<PdfImage> AddJpeg2000Async(Stream source, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        AdvancedImageArguments(source, null);
        return RegisterAdvancedImage(source, null, options?.LeaveOpen ?? true, PdfImageKind.Jpeg2000, cancellationToken, true).AsTask();
    }
    private static void AdvancedImageArguments(Stream source, Stream? globals)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, globals)) throw new ArgumentException("Page and globals streams must be distinct.", nameof(globals));
    }

    private async ValueTask<PdfImage> RegisterAdvancedImage(Stream source, Stream? globals, bool leaveOpen,
        PdfImageKind kind, CancellationToken token, bool asynchronous)
    {
        var name = kind == PdfImageKind.Jbig2 ? asynchronous ? "AddJbig2Async" : "AddJbig2" : asynchronous ? "AddJpeg2000Async" : "AddJpeg2000";
        using var op = ImageOwnerOperation.Begin(this, name, token, AuthorizationAccess.General);
        byte[] input = [], globalInput = []; byte[]? row = null;
        IImageRowDecoder? decoder = null; PdfImage? image = null; PdfImage[]? candidate = null;
        Exception? primary = null; var sourceAcquired = false; var globalsAcquired = false;
        var sourceClosed = false; var globalsClosed = false; var committed = false;
        try
        {
            if (!source.CanRead) throw new ArgumentException("Image source must be readable.", nameof(source));
            sourceAcquired = true;
            if (globals is not null)
            {
                if (!globals.CanRead) throw new ArgumentException("Globals source must be readable.", nameof(globals));
                globalsAcquired = true;
            }
            RequireCapacity(options.MaxImages, (long)images.Length + copiedImageCount + 1, "MaxImages", op.Name);
            if (images.Length == Array.MaxLength) throw op.Budget.Limit("MaxImages");
            var read = await op.Acquire(source, asynchronous).ConfigureAwait(false);
            input = read.Bytes; var length = read.Length; read = default;
            var globalLength = 0;
            if (globals is not null)
            {
                read = await op.Acquire(globals, asynchronous, options.MaxImageEncodedBytes - length).ConfigureAwait(false);
                globalInput = read.Bytes; globalLength = read.Length; read = default;
            }
            decoder = kind == PdfImageKind.Jbig2
                ? Jbig2Decoder.Open(input.AsMemory(0, length), globalInput.AsMemory(0, globalLength), op.Budget)
                : Jpeg2000Decoder.Open(input.AsMemory(0, length), op.Budget);
            var width = decoder.Width; var height = decoder.Height; var components = decoder.Components;
            var precision = decoder.Precision; var alpha = decoder.HasAlpha;
            var rowLength = checked((long)width * (components + (alpha ? 1 : 0)) * (precision > 8 ? 2 : 1));
            RequireCapacity(options.MaxImageDimension, Math.Max(width, height), "MaxImageDimension", op.Name);
            RequireCapacity(options.MaxImagePixels, checked((long)width * height), "MaxImagePixels", op.Name);
            RequireCapacity(options.MaxImageRowBytes, rowLength, "MaxImageRowBytes", op.Name);
            RequireCapacity(options.MaxImageDecodedBytes / height, rowLength, "MaxImageDecodedBytes", op.Name);
            if (rowLength > Array.MaxLength) throw op.Budget.Limit("MaxImageRowBytes");
            var rowStorage = ArrayStorage((int)rowLength); op.Budget.Reserve(rowStorage); op.Work(rowLength); row = new byte[(int)rowLength];
            for (var y = 0; y < height; y++) { op.Check(); if (!decoder.ReadRow(row)) throw op.Budget.Malformed(); }
            decoder.Complete(); decoder.Dispose(); decoder = null;
            row = null; op.Budget.Release(rowStorage);
            op.Reserve(ImageStorage); op.Work(1);
            image = new(this, input, length, kind, width, height, components, precision,
                globals: globals is null ? null : globalInput, globalsLength: globalLength, embeddedAlpha: alpha);
            var slots = ArrayStorage(images.Length + 1, IntPtr.Size); op.Reserve(slots); op.Work(images.Length + 1L);
            candidate = new PdfImage[images.Length + 1];
            for (var i = 0; i < images.Length; i++) { op.Work(1); candidate[i] = images[i]; }
            candidate[^1] = image;
            if (!leaveOpen)
            {
                sourceClosed = true; if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose();
                if (globals is not null) { globalsClosed = true; if (asynchronous) await globals.DisposeAsync().ConfigureAwait(false); else globals.Dispose(); }
            }
            op.Commit(ImageStorage + ArrayStorage(input.Length) + (globalInput.Length == 0 ? 0 : ArrayStorage(globalInput.Length)) + slots);
            var previous = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= previous; committed = true; return image;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (!leaveOpen && sourceAcquired && !sourceClosed)
                {
                    sourceClosed = true;
                    try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                    catch (Exception error) { if (primary is null) { primary = error; throw; } MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                try
                {
                    if (!leaveOpen && globalsAcquired && !globalsClosed)
                    {
                        globalsClosed = true;
                        try { if (asynchronous) await globals!.DisposeAsync().ConfigureAwait(false); else globals!.Dispose(); }
                        catch (Exception error) { if (primary is null) { primary = error; throw; } MarkAsyncCleanupFailure(primary); }
                    }
                }
                finally
                {
                    try { decoder?.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                    finally { decoder = null; row = null; input = []; globalInput = []; candidate = null; if (!committed) image?.Release(); image = null; source = null!; globals = null; }
                }
            }
        }
    }
}
