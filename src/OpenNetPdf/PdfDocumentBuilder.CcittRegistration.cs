namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfImage AddCcitt(Stream source, PdfCcittOptions options, CancellationToken cancellationToken = default)
    {
        var snapshot = SnapshotFax(source, options);
        var pending = RegisterCcitt(source, snapshot, cancellationToken, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous fax registration suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public Task<PdfImage> AddCcittAsync(Stream source, PdfCcittOptions options, CancellationToken cancellationToken = default)
        => RegisterCcitt(source, SnapshotFax(source, options), cancellationToken, true).AsTask();

    private readonly record struct FaxCall(int Columns, int Rows, PdfFaxEncoding Encoding, bool EndOfLine, bool EncodedByteAlign, bool EndOfBlock, bool BlackIs1, bool LeaveOpen);

    private static FaxCall SnapshotFax(Stream source, PdfCcittOptions options)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(options);
        var columns = options.Columns; var rows = options.Rows; var encoding = options.Encoding;
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        if (encoding is < PdfFaxEncoding.Group3OneDimensional or > PdfFaxEncoding.Group4) throw new ArgumentOutOfRangeException(nameof(options.Encoding));
        return new(columns, rows, encoding, options.EndOfLine, options.EncodedByteAlign,
            options.EndOfBlock, options.BlackIs1, options.LeaveOpen);
    }

    private async ValueTask<PdfImage> RegisterCcitt(Stream source, FaxCall snapshot,
        CancellationToken token, bool asynchronous)
    {
        using var op = ImageOwnerOperation.Begin(this, asynchronous ? "AddCcittAsync" : "AddCcitt", token, AuthorizationAccess.General);
        byte[] encoded = []; byte[]? row = null; PdfImage? image = null; PdfImage[]? candidate = null;
        CcittDecoder? decoder = null; Exception? primary = null;
        var acquired = false; var disposedSource = false; var committed = false;
        try
        {
            if (!source.CanRead) throw new ArgumentException("Image source must be readable.", nameof(source));
            acquired = true;
            RequireCapacity(options.MaxImages, (long)images.Length + copiedImageCount + 1, "MaxImages", op.Name);
            if (images.Length == Array.MaxLength) throw op.Budget.Limit("MaxImages");
            RequireCapacity(options.MaxImageDimension, Math.Max(snapshot.Columns, snapshot.Rows), "MaxImageDimension", op.Name);
            RequireCapacity(options.MaxImagePixels, (long)snapshot.Columns * snapshot.Rows, "MaxImagePixels", op.Name);
            RequireCapacity(options.MaxImageRowBytes, snapshot.Columns, "MaxImageRowBytes", op.Name);
            RequireCapacity(options.MaxImageDecodedBytes, (long)snapshot.Columns * snapshot.Rows, "MaxImageDecodedBytes", op.Name);
            op.Reserve(128); // Immutable fax parameter owner.
            var parameters = new CcittDecodeParameters(snapshot.Columns, snapshot.Rows,
                snapshot.Encoding == PdfFaxEncoding.Group4 ? -1 : snapshot.Encoding == PdfFaxEncoding.Group3Mixed ? 1 : 0,
                snapshot.EndOfLine, snapshot.EncodedByteAlign, snapshot.EndOfBlock, snapshot.BlackIs1);
            var input = await op.Acquire(source, asynchronous).ConfigureAwait(false); encoded = input.Bytes;
            decoder = CcittDecoder.Open(encoded.AsMemory(0, input.Length), parameters, op.Budget);
            if (decoder.Width != snapshot.Columns || decoder.Height != snapshot.Rows) throw op.Budget.Malformed();
            var rowStorage = ArrayStorage(decoder.Width);
            op.Budget.Reserve(rowStorage); op.Work(decoder.Width); row = new byte[decoder.Width];
            for (var y = 0; y < decoder.Height; y++)
            { op.Check(); if (!decoder.ReadRow(row)) throw op.Budget.Malformed(); }
            decoder.Complete(); decoder.Dispose(); decoder = null;
            row = null; op.Budget.Release(rowStorage);
            op.Reserve(ImageStorage); op.Work(1);
            image = new(this, encoded, input.Length, PdfImageKind.Ccitt,
                snapshot.Columns, snapshot.Rows, 1, 1, parameters);
            var slotStorage = ArrayStorage(images.Length + 1, IntPtr.Size);
            op.Reserve(slotStorage); op.Work(images.Length + 1L); candidate = new PdfImage[images.Length + 1];
            for (var i = 0; i < images.Length; i++) { op.Work(1); candidate[i] = images[i]; }
            candidate[^1] = image;
            if (!snapshot.LeaveOpen)
            { disposedSource = true; if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
            op.Commit(128 + ImageStorage + ArrayStorage(encoded.Length) + slotStorage);
            var oldSlots = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
            images = candidate; liveStorage -= oldSlots; committed = true; return image;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (acquired && !snapshot.LeaveOpen && !disposedSource)
                {
                    disposedSource = true;
                    try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                    catch (Exception error) { if (primary is null) { primary = error; throw; } MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                try { decoder?.Dispose(); }
                catch (Exception) when (primary is not null) { MarkAsyncCleanupFailure(primary); }
                finally { decoder = null; row = null; if (!committed) image?.Release(); image = null; candidate = null; encoded = []; source = null!; }
            }
        }
    }
}
