namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfImage AddTiff(Stream source, int pageIndex, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        var pending = RegisterTiff(source, pageIndex, options?.LeaveOpen ?? true, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous TIFF registration suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfImage> AddTiffAsync(Stream source, int pageIndex, PdfAdvancedImageOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        return RegisterTiff(source, pageIndex, options?.LeaveOpen ?? true, cancellationToken, true).AsTask();
    }

    private async ValueTask<PdfImage> RegisterTiff(Stream source, int pageIndex, bool leaveOpen, CancellationToken token, bool asynchronous)
    {
        using var op = ImageOwnerOperation.Begin(this, asynchronous ? "AddTiffAsync" : "AddTiff", token, AuthorizationAccess.General);
        byte[] input = []; byte[]? color = null, alpha = null, row = null;
        TiffDecoder? decoder = null; PdfImage? image = null; PdfImage[]? candidate = null;
        Exception? primary = null; var acquired = false; var closed = false; var committed = false;
        try
        {
            if (!source.CanRead) throw new ArgumentException("Image source must be readable.", nameof(source));
            acquired = true;
            RequireCapacity(options.MaxImages, (long)images.Length + copiedImageCount + 1, "MaxImages", op.Name);
            if (images.Length == Array.MaxLength) throw op.Budget.Limit("MaxImages");
            var read = await op.Acquire(source, asynchronous).ConfigureAwait(false);
            input = read.Bytes; var length = read.Length; read = default;
            decoder = TiffDecoder.Open(input.AsMemory(0, length), pageIndex, op.Budget);
            var width = decoder.Width; var height = decoder.Height; var components = decoder.Components;
            var precision = decoder.Precision; var hasAlpha = decoder.HasAlpha; var sampleBytes = precision > 8 ? 2 : 1;
            var rowLength = checked((long)width * (components + (hasAlpha ? 1 : 0)) * sampleBytes);
            RequireCapacity(options.MaxImageRowBytes, rowLength, "MaxImageRowBytes", op.Name);
            RequireCapacity(options.MaxImageDecodedBytes / height, rowLength, "MaxImageDecodedBytes", op.Name);
            if (rowLength > Array.MaxLength) throw op.Budget.Limit("MaxImageRowBytes");
            var colorRow = checked(((long)width * components * precision + 7) / 8);
            var alphaRow = hasAlpha ? checked(((long)width * precision + 7) / 8) : 0;
            var colorLength = checked(colorRow * height); var alphaLength = checked(alphaRow * height);
            if (colorLength > Array.MaxLength || alphaLength > Array.MaxLength) throw op.Budget.Limit("MaxImageDecodedBytes");
            op.Reserve(ArrayStorage((int)colorLength)); op.Work(colorLength); color = new byte[(int)colorLength];
            if (hasAlpha) { op.Reserve(ArrayStorage((int)alphaLength)); op.Work(alphaLength); alpha = new byte[(int)alphaLength]; }
            var rowStorage = ArrayStorage((int)rowLength);
            op.Budget.Reserve(rowStorage); op.Work(rowLength); row = new byte[(int)rowLength];
            for (var y = 0; y < height; y++)
            {
                op.Check(); if (!decoder.ReadRow(row)) throw op.Budget.Malformed();
                StoreTiffRow(row, color, alpha, y, width, components, precision, (int)colorRow, (int)alphaRow, op);
            }
            decoder.Complete(); decoder.Dispose(); decoder = null;
            row = null; op.Budget.Release(rowStorage);
            var inputStorage = input.Length == 0 ? 0 : ArrayStorage(input.Length); input = []; op.Release(inputStorage);
            op.Reserve(ImageStorage); op.Work(1);
            image = new(this, width, height, components, color, alpha, precision, precision);
            var slots = ArrayStorage(images.Length + 1, IntPtr.Size); op.Reserve(slots); op.Work(images.Length + 1L);
            candidate = new PdfImage[images.Length + 1];
            for (var i = 0; i < images.Length; i++) { op.Work(1); candidate[i] = images[i]; }
            candidate[^1] = image;
            if (!leaveOpen) { closed = true; if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
            op.Commit(ImageStorage + ArrayStorage(color.Length) + (alpha is null ? 0 : ArrayStorage(alpha.Length)) + slots);
            var previous = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= previous; committed = true; return image;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (acquired && !leaveOpen && !closed)
                {
                    closed = true;
                    try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                try { decoder?.Dispose(); }
                catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                finally { decoder = null; row = null; input = []; color = null; alpha = null; candidate = null; if (!committed) image?.Release(); image = null; source = null!; }
            }
        }
    }

    private static void StoreTiffRow(byte[] row, byte[] color, byte[]? alpha, int y, int width,
        int components, int precision, int colorRow, int alphaRow, ImageOwnerOperation op)
    {
        var bytes = precision > 8 ? 2 : 1; var unit = (components + (alpha is null ? 0 : 1)) * bytes;
        for (var x = 0; x < width; x++)
        {
            op.Work(unit);
            for (var c = 0; c < components; c++)
            {
                var source = x * unit + c * bytes;
                if (precision < 8)
                {
                    var bit = (x * components + c) * precision;
                    color[y * colorRow + bit / 8] |= (byte)(row[source] << (8 - precision - bit % 8));
                }
                else for (var b = 0; b < bytes; b++) color[y * colorRow + (x * components + c) * bytes + b] = row[source + b];
            }
            if (alpha is not null)
                for (var b = 0; b < bytes; b++) alpha[y * alphaRow + x * bytes + b] = row[x * unit + components * bytes + b];
        }
    }
}
