namespace OpenNetPdf;

public static class PdfSignatureSigner
{
    public static PdfSignatureSigningReport Sign(Stream source, Stream destination, PdfSignatureSigningOptions signingOptions,
        PdfSignHash signHash, PdfOpenOptions? openOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signHash);
        var pending = Execute(source, destination, signingOptions, signHash, null, openOptions, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous signing suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public static async Task<PdfSignatureSigningReport> SignAsync(Stream source, Stream destination, PdfSignatureSigningOptions signingOptions,
        PdfSignHashAsync signHashAsync, PdfOpenOptions? openOptions = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(signHashAsync);
        return await Execute(source, destination, signingOptions, null, signHashAsync, openOptions, true, cancellationToken).ConfigureAwait(false);
    }
    private static async ValueTask<PdfSignatureSigningReport> Execute(Stream source, Stream destination,
        PdfSignatureSigningOptions signingOptions, PdfSignHash? sync, PdfSignHashAsync? asyncProvider,
        PdfOpenOptions? openOptions, bool asynchronous, CancellationToken token)
    {
        var request = SignatureSigningConsumer.Validate(signingOptions, asynchronous);
        var consumer = new SignatureSigningConsumer(signingOptions, sync, asyncProvider, asynchronous);
        var io = await PdfSignatureSigningBridge.Sign(source, destination, openOptions, request, consumer, asynchronous, token).ConfigureAwait(false);
        return new(consumer.FieldName!, consumer.KeyBits, consumer.Facts!, signingOptions.ContentsReservationBytes,
            consumer.CmsLength, consumer.Verification!, io, io.CleanupFailed, signingOptions.ExistingSignatures, consumer.PriorFacts, consumer.Timestamp);
    }
}
