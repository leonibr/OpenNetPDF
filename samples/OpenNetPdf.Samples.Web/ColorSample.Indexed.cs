namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static async Task<(PdfColorSpace Space, decimal[] Components)> IndexedSpace(PdfDocumentBuilder builder,
        string preset, bool asynchronous, CancellationToken token)
    {
        PdfColorSpace basis; byte[] lookup;
        if (preset == "rgb")
        {
            basis = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token);
            lookup = [0, 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255];
        }
        else if (preset == "cmyk")
        {
            basis = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token);
            lookup = [0, 0, 0, 255, 255, 0, 0, 0, 0, 255, 0, 0, 0, 0, 255, 0];
        }
        else if (preset == "lab")
        {
            basis = builder.AddLab(new() { WhitePoint = new decimal[] { .9642m, 1m, .8249m },
                Range = new decimal[] { -80, 80, -90, 90 } }, token);
            lookup = [0, 128, 128, 255, 128, 128, 170, 200, 140, 120, 100, 40];
        }
        else if (preset == "cal-gray")
        {
            basis = builder.AddCalGray(new() { WhitePoint = new decimal[] { .9642m, 1m, .8249m }, Gamma = 2.2m }, token);
            lookup = [0, 80, 160, 255];
        }
        else
        {
            using var input = typeof(ColorSample).Assembly.GetManifestResourceStream("sample-color/v4-rgb.icc")
                ?? throw new InvalidOperationException("The fixed original ICC descriptor is missing.");
            var options = new PdfIccProfileOptions { LeaveOpen = true };
            var profile = asynchronous ? await builder.RegisterIccProfileAsync(input, options, token).ConfigureAwait(false)
                : builder.RegisterIccProfile(input, options, token);
            basis = builder.AddIccBased(profile, cancellationToken: token);
            lookup = [0, 0, 0, 255, 64, 32, 32, 255, 64, 64, 32, 255];
        }
        return (builder.AddIndexed(basis, 3, lookup, token), [2m]);
    }
}
