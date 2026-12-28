namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<(PdfColorSpace Space, decimal[] Components)> OutputIntentSpace(
        PdfDocumentBuilder builder, string preset, bool asynchronous, CancellationToken token)
    {
        using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/cmyk-lut16.icc")
            ?? throw new InvalidOperationException("The fixed original CMYK descriptor is missing.");
        var options = new PdfIccProfileOptions { LeaveOpen = true };
        var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, options, token).ConfigureAwait(false)
            : builder.RegisterIccProfile(input, options, token);
        PdfOutputIntentSubtype[] subtypes = preset == "ordered-list"
            ? [PdfOutputIntentSubtype.PdfX, PdfOutputIntentSubtype.PdfA1, PdfOutputIntentSubtype.PdfE1]
            : [preset == "pdfa1" ? PdfOutputIntentSubtype.PdfA1
                : preset == "pdfe1" ? PdfOutputIntentSubtype.PdfE1 : PdfOutputIntentSubtype.PdfX];
        foreach (var subtype in subtypes)
        {
            builder.AddOutputIntent(new PdfOutputIntentOptions
            {
                Subtype = subtype, Profile = profile,
                OutputConditionIdentifier = $"AM teaching {subtype}",
                OutputCondition = "Original synthetic CMYK condition; no measured device",
                Info = "Native declaration — no conformance or print-fidelity claim"
            }, token);
        }
        var alternate = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token);
        return (builder.AddIccBased(profile, alternate, cancellationToken: token), [.1m, .7m, .2m, .15m]);
    }
}
