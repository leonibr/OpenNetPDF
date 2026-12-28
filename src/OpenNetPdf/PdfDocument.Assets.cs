namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    private PdfAssetBinding? assetBindings;
    private void ClearAssetBindings()
    {
        while (assetBindings is { } current)
        { assetBindings = current.Next; current.Owner = null; current.Next = null; }
    }

    /// <summary>Inventories ordinarily executed assets and their explicit dependencies.</summary>
    public PdfPageAssets GetPageAssets(int pageIndex, PdfAssetExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Enter(); return ReadAssetsCore(pageIndex, options, false, cancellationToken).GetAwaiter().GetResult();
    }
    /// <summary>Awaits source reads and returns a detached inventory with reader-bound payload handles.</summary>
    public Task<PdfPageAssets> GetPageAssetsAsync(int pageIndex, PdfAssetExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    { Enter(); return ReadAssetsCore(pageIndex, options, true, cancellationToken).AsTask(); }

    private async ValueTask<PdfPageAssets> ReadAssetsCore(int pageIndex, PdfAssetExtractionOptions? options,
        bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? nameof(GetPageAssetsAsync) : nameof(GetPageAssets);
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; PdfPageAssets? result = null;
        (PdfPageGeometry[] Pages, PdfDocumentInfo? Info, long InfoStorage) parsed = default;
        Exception? primary = null; bool attached = false;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (pageIndex < 0 || pageIndex >= pages.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            budget.Begin(token, operation);
            budget.Storage(2048);
            var limits = PdfAssetBudget.Snapshot(options); options = null;
            budget.SetRecoveryDeadline(limits.Deadline);
            var local = new PdfAssetBudget(budget, limits);
            budget.AttachOwnedBudget(local.Work, local.Storage, local.Decoded); attached = true;
            local.Storage(2048);
            budget.AssetEncoded = local.Encoded;
            budget.Storage(20_480); budget.Work(1);
            if (recovery is { Records.Length: > 0 })
                throw RecoveryInterpretation.Failure(budget, PdfRecoveryFailureReason.UnsupportedSourceVariant);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true);
            parser.SelectAssetPage(pageIndex, limits, this);
            parsed = asynchronous ? await parser.ParseAsync().ConfigureAwait(false) : parser.Parse();
            if (parsed.Pages.Length != pages.Length || !SamePageGeometry(parsed.Pages[pageIndex], pages[pageIndex]))
                throw budget.Malformed();
            parsed = default;
            var geometry = pages[pageIndex];
            var info = new PdfPageInfo(pageIndex, geometry.MediaBox)
            {
                CropBox = geometry.ExplicitCropBox, Rotation = geometry.Rotation,
                BleedBox = geometry.ExplicitBleedBox, TrimBox = geometry.ExplicitTrimBox,
                ArtBox = geometry.ExplicitArtBox, CompatibilityReport = geometry.CompatibilityReport
            };
            result = parser.FinishAssets(info);
            PdfAssetBinding? head = null, tail = null;
            foreach (var asset in result.Assets)
            {
                budget.Work(1); asset.Binding.Next = head; head = asset.Binding; tail ??= head;
            }
            // Cleanup and every fallible preflight precede publication of the
            // candidate binding chain. Failed candidates retain no owner cache.
            if (asynchronous) await parser.ClearAsyncParsingAsync(null).ConfigureAwait(false);
            parser = null; budget.Check();
            budget.KeepAssetStorage(96L * result.Assets.Count);
            if (tail is not null) { tail.Next = assetBindings; assetBindings = head; }
            return result;
        }
        catch (PdfException error)
        { primary = AssetFailure(error, operation); result = null; throw primary; }
        catch (Exception error) { primary = error; result = null; throw; }
        finally
        {
            try
            {
                if (asynchronous && parser is not null)
                    try { await parser.ClearAsyncParsingAsync(primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
            }
            finally
            {
                parsed = default; parser = null; result = null; budget.AssetEncoded = null;
                if (attached) budget.DetachOwnedBudget();
                try { budget.RestoreStorage(retained); }
                catch when (primary is not null) { MarkCleanupFailed(primary); }
                finally { Exit(); }
            }
        }
    }

    /// <summary>Copies exact PDF payload or transport-decoded bytes; failures may leave an output prefix.</summary>
    public long CopyAssetTo(PdfAsset asset, Stream destination, PdfAssetCopyOptions? options = null,
        CancellationToken cancellationToken = default)
    { Enter(); return CopyAssetCore(asset, destination, options, false, cancellationToken).GetAwaiter().GetResult(); }
    /// <summary>Awaits original source and caller destination I/O without rendering or compositing.</summary>
    public Task<long> CopyAssetToAsync(PdfAsset asset, Stream destination, PdfAssetCopyOptions? options = null,
        CancellationToken cancellationToken = default)
    { Enter(); return CopyAssetCore(asset, destination, options, true, cancellationToken).AsTask(); }

    private async ValueTask<long> CopyAssetCore(PdfAsset asset, Stream destination, PdfAssetCopyOptions? options,
        bool asynchronous, CancellationToken token)
    {
        var operation = asynchronous ? nameof(CopyAssetToAsync) : nameof(CopyAssetTo);
        var retained = budget.StorageCheckpoint;
        BlankPageParser? parser = null; Exception? primary = null;
        bool acquired = false, attached = false, leave = true;
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ArgumentNullException.ThrowIfNull(asset); ArgumentNullException.ThrowIfNull(destination);
            if (!ReferenceEquals(asset.Binding.Owner, this) || asset.EncodedByteLength is null)
                throw new ArgumentException("Asset must have a stream belonging to this document.", nameof(asset));
            var limits = PdfAssetBudget.Snapshot(options); options = null; leave = limits.LeaveOpen;
            if (ReferenceEquals(destination, source) || ReferenceEquals(destination, budget.Source) || !destination.CanWrite)
                throw new ArgumentException("Destination must be writable and distinct from the reader source.", nameof(destination));
            acquired = true;
            budget.Begin(token, operation, limits.Deadline);
            var local = new PdfAssetBudget(budget, limits.MaxDecodedBytes);
            budget.AttachOwnedBudget(local.Work, local.Storage, local.Decoded); attached = true;
            budget.AssetEncoded = local.Encoded;
            budget.Storage(20_480);
            parser = new BlankPageParser(budget, asynchronous, operation, fixedHeadersReserved: true);
            if (asynchronous) await parser.ParseAsync(revisionEnvelope: true).ConfigureAwait(false);
            else parser.Parse(revisionEnvelope: true);
            return await parser.CopyAssetPayload(asset.Binding, destination, limits, asynchronous).ConfigureAwait(false);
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
                parser = null; asset = null!; budget.AssetEncoded = null;
                if (attached) budget.DetachOwnedBudget();
                try
                {
                    try { budget.RestoreStorage(retained); }
                    catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                }
                finally
                {
                    try
                    {
                        if (acquired && !leave)
                        {
                            try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                            catch (Exception) when (primary is not null) { MarkCleanupFailed(primary); }
                        }
                        if (primary is null) budget.Check();
                    }
                    finally { destination = null!; Exit(); }
                }
            }
        }
    }

    private static PdfException AssetFailure(PdfException error, string operation)
    {
        if (error.FeatureId is "PDF-005" or "PDF-006" or "PDF-050" || error.Code is not ("MalformedInput" or "UnsupportedFeature"))
            return error.Operation == operation ? error : error.InRecoveryOperation(operation);
        var mapped = new PdfException(error.Code, operation, error.LimitName, "PDF-032", error.SourceOffset);
        try { if (error.Data.Contains("PdfLibrary.CleanupFailed")) mapped.Data["PdfLibrary.CleanupFailed"] = true; }
        catch (Exception) { }
        return mapped;
    }
}
