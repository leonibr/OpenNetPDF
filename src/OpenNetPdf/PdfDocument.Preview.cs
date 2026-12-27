namespace OpenNetPdf;

public sealed partial class PdfDocument
{
    // Experimental, detached layout only. Never publish the parser's partial document.
    // Keep the caller's seekable source unchanged and open through validation.
    internal sealed class Preview
    {
        private Stream? source;
        private readonly PdfOpenOptions options;
        private readonly PdfPageGeometry[] geometry;

        private Preview(Stream source, PdfOpenOptions options, PdfDocument index)
            => (this.source, this.options, geometry) = (source, options, index.pages);

        internal int PageCount => geometry.Length;

        internal PdfPageBox GetMediaBox(int pageIndex)
        {
            if ((uint)pageIndex >= (uint)geometry.Length) throw new ArgumentOutOfRangeException(nameof(pageIndex));
            return geometry[pageIndex].MediaBox;
        }

        private static PdfOpenOptions Prepare(Stream source, PdfOpenOptions options, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(source);
            ArgumentNullException.ThrowIfNull(options);
            cancellationToken.ThrowIfCancellationRequested();
            if (!options.LeaveOpen) throw new ArgumentException("Preview requires a caller-owned stream.", nameof(options));
            if (!source.CanSeek) throw new ArgumentException("Preview requires a seekable stream.", nameof(source));
            return ReaderBudget.CopyOptions(options);
        }

        internal static Preview Open(Stream source, PdfOpenOptions options, CancellationToken cancellationToken = default)
        {
            var limits = Prepare(source, options, cancellationToken);
            using var security = PdfSecurityOpening.CreateForSource(options, limits, cancellationToken, "Open", source);
            using var index = OpenCore(source, limits, cancellationToken, securityOpening: security, preview: true);
            return new Preview(source, options, index);
        }

        internal static async Task<Preview> OpenAsync(Stream source, PdfOpenOptions options, CancellationToken cancellationToken = default)
        {
            var limits = Prepare(source, options, cancellationToken);
            using var security = PdfSecurityOpening.CreateForSource(options, limits, cancellationToken, "OpenAsync", source);
            await using var index = await OpenClassicAsync(source, limits, cancellationToken, securityOpening: security, preview: true).ConfigureAwait(false);
            return new Preview(source, options, index);
        }

        // A second validation could seek underneath the first document. Transfer access once.
        private Stream TakeSource(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = Interlocked.Exchange(ref source, null) ?? throw new InvalidOperationException("Validation already started.");
            input.Position = 0;
            return input;
        }

        internal PdfDocument Validate(CancellationToken cancellationToken = default)
            => PdfDocument.Open(TakeSource(cancellationToken), options, cancellationToken);

        internal Task<PdfDocument> ValidateAsync(CancellationToken cancellationToken = default)
            => PdfDocument.OpenAsync(TakeSource(cancellationToken), options, cancellationToken);
    }
}
