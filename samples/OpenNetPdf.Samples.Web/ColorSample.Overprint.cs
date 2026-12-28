namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static PdfRenderingIntent OverprintIntent(string preset) => preset switch
    {
        "mode1-absolute" => PdfRenderingIntent.AbsoluteColorimetric,
        "mode1-perceptual" => PdfRenderingIntent.Perceptual,
        "mode1-saturation" => PdfRenderingIntent.Saturation,
        _ => PdfRenderingIntent.RelativeColorimetric
    };

    private static (PdfColorSpace Space, decimal[] Components) OverprintSpace(
        PdfDocumentBuilder builder, string preset, CancellationToken token)
        => preset == "spot-mode1" ? InkSpace(builder, "spot", "custom", token)
            : (builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token), [0m, .7m, 0m, .2m]);

    private static void ApplyOverprint(PdfPageBuilder page, string preset, CancellationToken token)
    {
        // This earlier gs deliberately supplies alpha/blend. The following
        // overprint-only gs must preserve those independently scoped values.
        page.SetTransparency(new PdfTransparencyOptions
        {
            StrokingAlpha = .75m, NonstrokingAlpha = .6m, BlendMode = PdfBlendMode.Multiply
        }, token);
        page.SetRenderingIntent(OverprintIntent(preset), token);
        page.SetOverprint(new PdfOverprintOptions
        {
            Stroking = true, Nonstroking = true, Mode = preset == "mode0-relative" ? 0 : 1
        }, token);
    }
}
