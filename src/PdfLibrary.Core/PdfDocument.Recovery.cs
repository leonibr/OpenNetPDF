namespace PdfLibrary;

public sealed partial class PdfDocument
{
    /// <summary>Explicitly opens a document under one bounded recovery heuristic.</summary>
    /// <remarks>Strict admission is attempted first. Applied repairs permit inspection and
    /// extraction only, and do not establish authenticity or the original intended meaning.</remarks>
    public static PdfDocument OpenRecovered(Stream source, PdfRecoveryOptions recoveryOptions,
        PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var selected = PdfRecoveryOptions.Copy(recoveryOptions);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input, selected.Deadline);
        using var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "OpenRecovered", source);
        return OpenCore(source, limits, cancellationToken, selected, securityOpening);
    }

    /// <summary>Asynchronously opens an explicit bounded recovery interpretation.</summary>
    /// <remarks>A nonseekable source needs the existing explicit async scratch factory.
    /// Recovered lazy extraction retains the exact admitted physical repair descriptors.</remarks>
    public static Task<PdfDocument> OpenRecoveredAsync(Stream source, PdfRecoveryOptions recoveryOptions,
        PdfOpenOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var selected = PdfRecoveryOptions.Copy(recoveryOptions);
        var input = options ?? new();
        var limits = ReaderBudget.CopyOptions(input, selected.Deadline);
        var securityOpening = PdfSecurityOpening.CreateForSource(input, limits, cancellationToken, "OpenRecoveredAsync", source);
        return OpenPreparedAsync(source, limits, cancellationToken, securityOpening, selected);
    }
}
