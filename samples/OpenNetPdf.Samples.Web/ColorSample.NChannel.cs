namespace OpenNetPdf.Samples.Web;

internal static partial class ColorSample
{
    private static (PdfColorSpace Space, decimal[] Components) NChannelSpace(
        PdfDocumentBuilder builder, string preset, CancellationToken token)
    {
        var cmyk = builder.GetDeviceColorSpace(PdfDeviceColorSpace.Cmyk, token);
        var orangeTint = builder.AddExponentialFunction(new()
        {
            C0 = new decimal[] { 0, 0, 0, 0 }, C1 = new decimal[] { 0, .6m, 1, 0 },
            Range = new decimal[] { 0, 1, 0, 1, 0, 1, 0, 1 }, Exponent = 1
        }, token);
        var orange = builder.AddSeparation("AM Orange", cmyk, orangeTint, token);
        var unused = builder.AddSeparation("AM Gray", cmyk, orangeTint, token);
        var rgb = preset == "rgb-process";
        string[] names = rgb ? ["AM R", "AM G", "AM B", "AM Orange"]
            : ["Magenta", "Cyan", "AM Orange"];
        string[] processNames = rgb ? ["AM R", "AM G", "AM B"]
            : ["Cyan", "Magenta", "Yellow", "Black"];
        PdfColorantDefinition[] colorants = rgb
            ? [new("AM Orange", orange), new("AM Gray", unused),
                new("AM R", builder.AddSeparation("AM R", cmyk, orangeTint, token))]
            : [new("AM Orange", orange), new("AM Gray", unused)];
        var domain = new decimal[names.Length * 2]; var size = new int[names.Length];
        var components = new decimal[names.Length];
        for (var i = 0; i < names.Length; i++)
        { domain[2 * i + 1] = 1; size[i] = 2; components[i] = .5m; }
        // Native teaching fallback only: the first input varies fastest.
        var samples = new byte[(1 << names.Length) * 4];
        for (var point = 0; point < 1 << names.Length; point++)
        {
            token.ThrowIfCancellationRequested();
            samples[point * 4] = (byte)(((point >> 1) & 1) * 255);
            samples[point * 4 + 1] = (byte)((point & 1) * 255);
            samples[point * 4 + 2] = (byte)(((point >> (names.Length - 1)) & 1) * 255);
        }
        var tint = builder.AddSampledFunction(new()
        {
            Domain = domain, Size = size, BitsPerSample = 8,
            Range = new decimal[] { 0, 1, 0, 1, 0, 1, 0, 1 }
        }, samples, token);
        var dotGain = builder.AddExponentialFunction(new()
        {
            Domain = new decimal[] { 0, 1 }, Range = new decimal[] { 0, 1 },
            C0 = new decimal[] { 0 }, C1 = new decimal[] { 1 }, Exponent = 1.2m
        }, token);
        PdfColorantSolidity[] solidities = preset == "without-default"
            ? [new("AM Orange", .9m)] : [new("Default", .6m), new("AM Orange", .9m)];
        string[] printingOrder = rgb ? ["AM R", "AM G", "AM B", "AM Orange", "AM Gray"]
            : ["Magenta", "Cyan", "AM Orange", "AM Gray"];
        var attributes = new PdfDeviceNAttributes
        {
            Subtype = PdfDeviceNSubtype.NChannel, Colorants = colorants,
            Process = new PdfDeviceNProcess
            {
                ColorSpace = rgb ? builder.GetDeviceColorSpace(PdfDeviceColorSpace.Rgb, token) : cmyk,
                Components = processNames
            },
            MixingHints = new PdfDeviceNMixingHints
            {
                Solidities = solidities, PrintingOrder = printingOrder,
                DotGain = new PdfColorantDotGain[] { new("AM Orange", dotGain) }
            }
        };
        return (builder.AddDeviceN(names, cmyk, tint, attributes, token), components);
    }
}
