namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    public static PdfDocumentPreview OpenPreview(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var limits = PreparePreview(source, options, cancellationToken);
        using var security = PdfSecurityOpening.CreateForSource(options ?? limits, limits, cancellationToken, "Open", source);
        using var index = OpenCore(source, limits, cancellationToken, securityOpening: security, preview: true);
        return new PdfDocumentPreview(source, limits, index.pages);
    }

    public static Task<PdfDocumentPreview> OpenPreviewAsync(Stream source, PdfOpenOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var limits = PreparePreview(source, options, cancellationToken);
        var security = PdfSecurityOpening.CreateForSource(options ?? limits, limits, cancellationToken, "OpenAsync", source);
        return ReadPreviewAsync(source, limits, security, cancellationToken);
    }

    private static PdfOpenOptions PreparePreview(Stream source, PdfOpenOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var limits = ReaderBudget.CopyOptions(options ?? new());
        cancellationToken.ThrowIfCancellationRequested();
        if (!limits.LeaveOpen) throw new ArgumentException("Preview requires a caller-owned stream.", nameof(options));
        return limits;
    }

    private static async Task<PdfDocumentPreview> ReadPreviewAsync(Stream source, PdfOpenOptions limits,
        PdfSecurityOpening security, CancellationToken cancellationToken)
    {
        using (security)
        {
            await using var index = await OpenClassicAsync(source, limits, cancellationToken,
                securityOpening: security, preview: true).ConfigureAwait(false);
            return new PdfDocumentPreview(source, limits, index.pages);
        }
    }

    internal static PdfDocument ValidatePreview(Stream source, PdfOpenOptions limits,
        ReadOnlyMemory<char>? password, CancellationToken cancellationToken)
    {
        using var security = PrepareValidation(source, limits, password, "Open", cancellationToken);
        return OpenCore(source, limits, cancellationToken, securityOpening: security);
    }

    internal static Task<PdfDocument> ValidatePreviewAsync(Stream source, PdfOpenOptions limits,
        ReadOnlyMemory<char>? password, CancellationToken cancellationToken)
    {
        var security = PrepareValidation(source, limits, password, "OpenAsync", cancellationToken);
        return OpenPreparedAsync(source, limits, cancellationToken, security);
    }

    private static PdfSecurityOpening PrepareValidation(Stream source, PdfOpenOptions limits,
        ReadOnlyMemory<char>? password, string operation, CancellationToken cancellationToken)
    {
        // As with a direct open, validate credentials before accessing the stream.
        var input = password.HasValue ? new PdfOpenOptions { Password = password } : limits;
        var security = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, operation, source);
        try
        {
            source.Position = 0;
            return security;
        }
        catch
        {
            security.Dispose();
            throw;
        }
    }
}
