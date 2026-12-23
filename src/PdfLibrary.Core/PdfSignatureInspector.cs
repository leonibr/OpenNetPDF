namespace PdfLibrary;

/// <summary>Read-only referenced-signature inventory and original physical byte coverage. Does not verify CMS.</summary>
public static class PdfSignatureInspector
{
    public static PdfSignatureInventory Inspect(Stream source, PdfOpenOptions? sourceOptions = null,
        PdfSignatureInspectionOptions? options = null, CancellationToken cancellationToken = default)
    {
        var pending = PdfRevisionWriter.InspectSignatureInventory(source, sourceOptions, options, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous signature inspection suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public static async Task<PdfSignatureInventory> InspectAsync(Stream source, PdfOpenOptions? sourceOptions = null,
        PdfSignatureInspectionOptions? options = null, CancellationToken cancellationToken = default)
        => await PdfRevisionWriter.InspectSignatureInventory(source, sourceOptions, options, true, cancellationToken).ConfigureAwait(false);
}
