namespace PdfLibrary;

/// <summary>Checks selected detached CMS integrity; certificate trust and permitted changes are not evaluated.</summary>
public static class PdfSignatureVerifier
{
    public static PdfSignatureVerificationReport Verify(Stream source, PdfOpenOptions? sourceOptions = null,
        PdfSignatureVerificationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var pending = Execute(source, sourceOptions, options, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous signature verification suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public static async Task<PdfSignatureVerificationReport> VerifyAsync(Stream source, PdfOpenOptions? sourceOptions = null,
        PdfSignatureVerificationOptions? options = null, CancellationToken cancellationToken = default)
        => await Execute(source, sourceOptions, options, true, cancellationToken).ConfigureAwait(false);

    private static async ValueTask<PdfSignatureVerificationReport> Execute(Stream source, PdfOpenOptions? sourceOptions,
        PdfSignatureVerificationOptions? options, bool asynchronous, CancellationToken token)
    {
        var settings = SignatureVerificationSettings.Snapshot(options);
        var consumer = new SignatureIntegrityConsumer(settings);
        var inventory = await PdfSignatureIntegrityBridge.Inspect(source, sourceOptions, settings.Inspection,
            consumer, asynchronous, token).ConfigureAwait(false);
        // Acquisition owns and retires source/scratch before a detached result is published.
        return new(inventory, consumer.Results!, consumer.EmbeddedReport);
    }
}
