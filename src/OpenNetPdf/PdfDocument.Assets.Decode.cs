namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    /// <summary>Writes intrinsic Gray/RGB samples, without rendering or applying occurrence appearance.</summary>
    public PdfDecodedImageInfo DecodeAssetImageTo(PdfAsset asset, Stream destination,
        PdfImageDecodeOptions? options = null, CancellationToken cancellationToken = default)
    { Enter(); return DecodeAssetCore(asset, destination, options, false, cancellationToken).GetAwaiter().GetResult(); }

    /// <summary>Awaits original source and destination I/O while decoding intrinsic image samples.</summary>
    public Task<PdfDecodedImageInfo> DecodeAssetImageToAsync(PdfAsset asset, Stream destination,
        PdfImageDecodeOptions? options = null, CancellationToken cancellationToken = default)
    { Enter(); return DecodeAssetCore(asset, destination, options, true, cancellationToken).AsTask(); }

    private async ValueTask<PdfDecodedImageInfo> DecodeAssetCore(PdfAsset asset, Stream destination,
        PdfImageDecodeOptions? options, bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? nameof(DecodeAssetImageToAsync) : nameof(DecodeAssetImageTo);
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; Exception? primary = null;
        bool acquired = false, leave = true;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(asset); ArgumentNullException.ThrowIfNull(destination);
            if (!ReferenceEquals(asset.Binding.Owner, this) || asset.Kind != PdfAssetKind.Image || asset.EncodedByteLength is null)
                throw new ArgumentException("Asset must be an image stream belonging to this document.", nameof(asset));
            leave = options?.LeaveOpen ?? true;
            var maximum = options?.MaxOutputBytes ?? 67_108_864;
            if (maximum <= 0) throw new ArgumentOutOfRangeException(nameof(options));
            options = null;
            if (ReferenceEquals(destination, source) || ReferenceEquals(destination, budget.Source) || !destination.CanWrite)
                throw new ArgumentException("Destination must be writable and distinct from the reader source.", nameof(destination));
            acquired = true;
            budget.Begin(token, operation);
            budget.Storage(24_576);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true);
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            return await parser.DecodeAssetSamples(asset.Binding, destination, maximum, asynchronous).ConfigureAwait(false);
        }
        catch (PdfException error)
        { primary = ReferenceEquals(parser?.AssetDestinationFailure, error) ? error : AssetFailure(error, operation); throw primary; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                    catch (Exception error) { primary = error; throw; }
            }
            finally
            {
                parser = null; asset = null!;
                try { budget.RestoreStorage(retained); }
                catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                catch (Exception error) { primary = error; throw; }
                finally
                {
                    try
                    {
                        if (acquired && !leave)
                            try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                            catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        if (primary is null) budget.Check();
                    }
                    finally { destination = null!; Exit(); }
                }
            }
        }
    }
}
