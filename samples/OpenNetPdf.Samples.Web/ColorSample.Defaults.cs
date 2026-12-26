namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static PdfDeviceColorSpace DefaultDevice(string preset) => preset switch
    {
        "cal-gray" or "separation-gray" => PdfDeviceColorSpace.Gray,
        "icc-cmyk" => PdfDeviceColorSpace.Cmyk,
        _ => PdfDeviceColorSpace.Rgb
    };

    private static async Task<(PdfDefaultColorSpaceOptions First, PdfDefaultColorSpaceOptions Second)> DefaultSpaces(
        PdfDocumentBuilder builder, string preset, bool asynchronous, CancellationToken token)
    {
        var device = DefaultDevice(preset);
        var identity = builder.GetDeviceColorSpace(device, token);
        PdfColorSpace replacement;
        if (preset == "identity-rgb") replacement = identity;
        else if (preset is "icc-rgb" or "icc-cmyk")
        {
            var pair = await Space(builder, preset == "icc-rgb" ? "icc-v4" : "icc-lut",
                preset == "icc-rgb" ? "rgb" : "cmyk-lut16", asynchronous, token).ConfigureAwait(false);
            replacement = pair.Space;
        }
        else if (preset == "separation-gray")
        {
            var tint = builder.AddExponentialFunction(new()
            {
                C0 = new decimal[] { 0 }, C1 = new decimal[] { 1 },
                Domain = new decimal[] { 0, 1 }, Range = new decimal[] { 0, 1 }, Exponent = 1
            }, token);
            replacement = builder.AddSeparation("AM Gray", identity, tint, token);
        }
        else if (preset == "devicen-rgb")
        {
            var samples = new byte[24];
            for (var point = 0; point < 8; point++)
            for (var axis = 0; axis < 3; axis++) samples[point * 3 + axis] = (byte)(((point >> axis) & 1) * 255);
            var tint = builder.AddSampledFunction(new()
            {
                Domain = new decimal[] { 0, 1, 0, 1, 0, 1 }, Size = new int[] { 2, 2, 2 },
                Range = new decimal[] { 0, 1, 0, 1, 0, 1 }, BitsPerSample = 8
            }, samples, token);
            replacement = builder.AddDeviceN(new string[] { "AM R", "AM G", "AM B" }, identity, tint,
                cancellationToken: token);
        }
        else
        {
            var pair = await Space(builder, "calibrated", device == PdfDeviceColorSpace.Gray ? "gray" : "rgb",
                asynchronous, token).ConfigureAwait(false);
            replacement = pair.Space;
        }
        var first = DefaultMapping(device, replacement);
        if (preset != "lexical-rgb") return (first, first);
        var second = await Space(builder, "icc-v4", "rgb", asynchronous, token).ConfigureAwait(false);
        return (first, DefaultMapping(device, second.Space));
    }

    private static PdfDefaultColorSpaceOptions DefaultMapping(PdfDeviceColorSpace device, PdfColorSpace space)
        => device switch
        {
            PdfDeviceColorSpace.Gray => new() { Gray = space },
            PdfDeviceColorSpace.Cmyk => new() { Cmyk = space },
            _ => new() { Rgb = space }
        };
}
