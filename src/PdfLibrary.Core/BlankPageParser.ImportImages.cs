namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Validate with the ordinary I15 image reader before copying its typed
    // dictionary/encoded stream. No caller source or decoded pixel alias escapes.
    private void ValidateImportImage(Reference reference)
    {
        ContentLease? lease = null;
        Exception? primary = null;
        try
        {
            try { lease = new ContentLease(this, reference, form: true); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-030")
            {
                // Only the constructor's XObject classification is translated.
                // Once image admission starts, preserve image/codec diagnostics.
                var unsupported = new PdfException("UnsupportedFeature", metadataOperation,
                    featureId: "PDF-020", sourceOffset: error.SourceOffset);
                if (error.Data["PdfLibrary.CleanupFailed"] is true)
                    unsupported.Data["PdfLibrary.CleanupFailed"] = true;
                throw unsupported;
            }
            if (!lease.IsImage)
                throw new PdfException("UnsupportedFeature", metadataOperation,
                    featureId: "PDF-020", sourceOffset: index[reference.Object].Offset);
            lease.ContinueImage();
            // PNG closes the base before validating its mask; JPEG still needs
            // terminal framing here. Close is idempotent in either case.
            lease.Close(null, seal: true);
            budget.AdmitImage(reference.Object, reference.Generation, index[reference.Object].Offset);
        }
        catch (Exception error) { primary = error; throw; }
        finally { lease?.Close(primary, seal: false); }
    }

    private async ValueTask ValidateImportImageAsync(Reference reference)
    {
        budget.Storage(512);
        AsyncRawVectorLease? lease = null; Exception? primary = null;
        try
        {
            try { lease = await ReadAsyncXObjectHeader(reference).ConfigureAwait(false); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-030")
            {
                var unsupported = new PdfException("UnsupportedFeature", metadataOperation,
                    featureId: "PDF-020", sourceOffset: error.SourceOffset);
                if (error.Data["PdfLibrary.CleanupFailed"] is true)
                    unsupported.Data["PdfLibrary.CleanupFailed"] = true;
                throw unsupported;
            }
            if (!lease.IsImage)
                throw new PdfException("UnsupportedFeature", metadataOperation,
                    featureId: "PDF-020", sourceOffset: lease.HeaderOrigin);
            await ReadAsyncImage(lease, reference).ConfigureAwait(false);
            lease = null; // The ordinary image reader seals and releases its lease.
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (lease is not null && !lease.IsClosed) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally { lease = null; budget.ReleaseStorage(512); }
        }
    }
}
